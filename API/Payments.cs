using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using MySqlConnector;

record PaymentRecord(Guid Key,string? ProviderIdentifier,string Status,string? ConfirmationUrl,DateTimeOffset CreatedAt);
sealed partial class MySqlStorage
{
    public List<PaymentRecord> Payments()
    {
        using var c=Open(); using var cmd=Command(c,null,"SELECT payment_key,provider_payment_identifier,status,confirmation_url,created_at FROM payments WHERE user_identifier=@owner ORDER BY created_at DESC LIMIT 50",("@owner",owner));
        using var r=cmd.ExecuteReader(); var items=new List<PaymentRecord>();
        while(r.Read()) items.Add(new(Guid.Parse(r.GetString(0)),Text(r,1),r.GetString(2),Text(r,3),Date(r,4)));
        return items;
    }
    public PaymentRecord PendingPayment()
    {
        using var c=Open(); using var t=c.BeginTransaction(); LockPlan(c,t);
        using var cmd=Command(c,t,"SELECT payment_key,provider_payment_identifier,status,confirmation_url,created_at FROM payments WHERE user_identifier=@owner AND status='pending' ORDER BY created_at DESC LIMIT 1",("@owner",owner));
        PaymentRecord? result=null;
        using(var r=cmd.ExecuteReader()) if(r.Read()) result=new(Guid.Parse(r.GetString(0)),Text(r,1),r.GetString(2),Text(r,3),Date(r,4));
        if(result is null) {
            result=new(Guid.NewGuid(),null,"pending",null,DateTimeOffset.UtcNow);
            Exec(c,t,"INSERT INTO payments(payment_key,user_identifier,created_at) VALUES(@key,@owner,UTC_TIMESTAMP())",("@key",result.Key.ToString()),("@owner",owner));
        }
        t.Commit(); return result;
    }
    public void AttachPayment(Guid key,string provider,string? url)
    {
        using var c=Open();
        Exec(c,null,"UPDATE payments SET provider_payment_identifier=@provider,confirmation_url=@url WHERE payment_key=@key AND user_identifier=@owner AND status='pending' AND (provider_payment_identifier IS NULL OR provider_payment_identifier=@provider)",("@provider",provider),("@url",url),("@key",key.ToString()),("@owner",owner));
    }
    public void CompletePayment(Guid key,string provider,string status)
    {
        if(status is not ("succeeded" or "canceled")) return;
        using var c=Open(); using var t=c.BeginTransaction(); LockPlan(c,t);
        var changed=Exec(c,t,"UPDATE payments SET status=@status,paid_at=IF(@status='succeeded',UTC_TIMESTAMP(),NULL) WHERE payment_key=@key AND provider_payment_identifier=@provider AND user_identifier=@owner AND status='pending'",("@status",status),("@key",key.ToString()),("@provider",provider),("@owner",owner));
        if(changed==1 && status=="succeeded") Exec(c,t,"UPDATE users SET subscription_expires_at=DATE_ADD(GREATEST(COALESCE(subscription_expires_at,UTC_TIMESTAMP()),UTC_TIMESTAMP()),INTERVAL 1 MONTH) WHERE identifier=@owner",("@owner",owner));
        t.Commit();
    }
}
sealed class PaymentGateway(HttpClient http,IConfiguration config)
{
    string Shop => config["HR_YOOKASSA_SHOP_ID"] ?? "";
    string Secret => config["HR_YOOKASSA_SECRET"] ?? "";
    bool Test => string.Equals(config["HR_YOOKASSA_TEST"],"true",StringComparison.OrdinalIgnoreCase);
    bool Configured => !string.IsNullOrWhiteSpace(Shop) && !string.IsNullOrWhiteSpace(Secret);
    public object Status(MySqlStorage store) => new { enabled=Configured && Test==store.IsTestDatabase, test=Test };
    void CheckMode(MySqlStorage store) {
        if(Test!=store.IsTestDatabase) throw new AccessException("Тестовые платежи требуют отдельной базы с суффиксом _test; боевые — обычной базы.",503);
    }
    async Task<JsonElement> Request(HttpMethod method,string path,object? body=null,Guid? key=null)
    {
        if(string.IsNullOrWhiteSpace(Shop)||string.IsNullOrWhiteSpace(Secret)) throw new AccessException("Оплата пока не подключена: настройте ЮKassa на сервере.",503);
        using var request=new HttpRequestMessage(method,"https://api.yookassa.ru/v3/payments"+path);
        request.Headers.Authorization=new AuthenticationHeaderValue("Basic",Convert.ToBase64String(Encoding.UTF8.GetBytes(Shop+":"+Secret)));
        if(key.HasValue) request.Headers.Add("Idempotence-Key",key.Value.ToString());
        if(body is not null) request.Content=JsonContent.Create(body);
        try {
            using var response=await http.SendAsync(request);
            if(!response.IsSuccessStatusCode) throw new AccessException("Платёжный сервис не подтвердил запрос. Повторите проверку позже.",503);
            using var doc=JsonDocument.Parse(await response.Content.ReadAsStringAsync()); return doc.RootElement.Clone();
        } catch(Exception ex) when(ex is HttpRequestException or TaskCanceledException or JsonException) {throw new AccessException("Платёжный сервис недоступен. Повторите проверку позже.",503);}
    }
    string Validate(JsonElement data,PaymentRecord p)
    {
        var provider=data.GetProperty("id").GetString() ?? "";
        var amount=data.GetProperty("amount");
        if(!Guid.TryParse(provider,out _) || (p.ProviderIdentifier is not null && p.ProviderIdentifier!=provider) ||
            amount.GetProperty("value").GetString()!="99.00" || amount.GetProperty("currency").GetString()!="RUB" ||
            data.GetProperty("metadata").GetProperty("payment_key").GetString()!=p.Key.ToString() ||
            data.GetProperty("test").GetBoolean()!=Test) throw new AccessException("Данные платежа не совпадают.",409);
        return provider;
    }
    async Task<PaymentRecord> Refresh(MySqlStorage store,PaymentRecord p)
    {
        if(p.ProviderIdentifier is null || p.Status!="pending") return p;
        var data=await Request(HttpMethod.Get,"/"+Uri.EscapeDataString(p.ProviderIdentifier));
        var provider=Validate(data,p); var status=data.GetProperty("status").GetString() ?? "pending";
        if(status=="succeeded" && !data.GetProperty("paid").GetBoolean()) throw new AccessException("Платёж не подтверждён.",409);
        store.CompletePayment(p.Key,provider,status);
        return store.Payments().First(x=>x.Key==p.Key);
    }
    public async Task<PaymentRecord> Create(MySqlStorage store)
    {
        CheckMode(store);
        if(string.IsNullOrWhiteSpace(Shop)||string.IsNullOrWhiteSpace(Secret)) throw new AccessException("Оплата пока не подключена: настройте ЮKassa на сервере.",503);
        var origin=config["HR_PUBLIC_ORIGIN"] ?? "http://localhost:5080";
        if(!Test && !origin.StartsWith("https://",StringComparison.OrdinalIgnoreCase)) throw new AccessException("Для боевой оплаты требуется публичный HTTPS-адрес.",503);
        var p=store.PendingPayment();
        if(p.ProviderIdentifier is not null) return await Refresh(store,p);
        if(DateTimeOffset.UtcNow-p.CreatedAt>TimeSpan.FromHours(23)) throw new AccessException("Нужно сверить старый незавершённый платёж с ЮKassa.",409);
        var data=await Request(HttpMethod.Post,"",new {amount=new {value="99.00",currency="RUB"},capture=true,confirmation=new {type="redirect",return_url=origin.TrimEnd('/')+"/account.html"},description="HR AI Full — 1 месяц",metadata=new {payment_key=p.Key.ToString()}},p.Key);
        var provider=Validate(data,p); string? url=null;
        if(data.TryGetProperty("confirmation",out var confirmation)&&confirmation.TryGetProperty("confirmation_url",out var value)) url=value.GetString();
        if(url is not null && (!Uri.TryCreate(url,UriKind.Absolute,out var uri)||uri.Scheme!="https")) throw new AccessException("Некорректная ссылка оплаты.",503);
        store.AttachPayment(p.Key,provider,url);
        return await Refresh(store,store.Payments().First(x=>x.Key==p.Key));
    }
    public async Task<PaymentRecord> Verify(MySqlStorage store,Guid key)
    {
        CheckMode(store);
        var p=store.Payments().FirstOrDefault(x=>x.Key==key) ?? throw new AccessException("Платёж не найден.",404);
        return await Refresh(store,p);
    }
}
