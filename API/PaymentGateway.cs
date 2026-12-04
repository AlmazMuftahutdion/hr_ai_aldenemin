using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

record PaymentRecord(
    Guid Key,
    string? ProviderIdentifier,
    string Status,
    string? ConfirmationUrl,
    DateTimeOffset CreatedAt
);

sealed class PaymentGateway(HttpClient httpClient, IConfiguration configuration)
{
    string Shop => configuration["HR_YOOKASSA_SHOP_ID"] ?? "";
    string Secret => configuration["HR_YOOKASSA_SECRET"] ?? "";
    bool Test =>
        string.Equals(
            configuration["HR_YOOKASSA_TEST"],
            "true",
            StringComparison.OrdinalIgnoreCase
        );
    bool Configured => !string.IsNullOrWhiteSpace(Shop) && !string.IsNullOrWhiteSpace(Secret);

    public object Status(MySqlStorage store) =>
        new { enabled = Configured && Test == store.IsTestDatabase, test = Test };

    void CheckMode(MySqlStorage store)
    {
        if (Test != store.IsTestDatabase)
            throw new AccessException(
                "Тестовые платежи требуют отдельной базы с суффиксом _test; боевые — обычной базы.",
                503
            );
    }

    async Task<JsonElement> Request(
        HttpMethod method,
        string path,
        object? body = null,
        Guid? key = null
    )
    {
        if (string.IsNullOrWhiteSpace(Shop) || string.IsNullOrWhiteSpace(Secret))
            throw new AccessException(
                "Оплата пока не подключена: настройте ЮKassa на сервере.",
                503
            );
        using var request = new HttpRequestMessage(
            method,
            "https://api.yookassa.ru/v3/payments" + path
        );
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Basic",
            Convert.ToBase64String(Encoding.UTF8.GetBytes(Shop + ":" + Secret))
        );
        if (key.HasValue)
            request.Headers.Add("Idempotence-Key", key.Value.ToString());
        if (body is not null)
            request.Content = JsonContent.Create(body);
        try
        {
            using var response = await httpClient.SendAsync(request);
            if (!response.IsSuccessStatusCode)
                throw new AccessException(
                    "Платёжный сервис не подтвердил запрос. Повторите проверку позже.",
                    503
                );
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            return document.RootElement.Clone();
        }
        catch (Exception exception)
            when (exception is HttpRequestException or TaskCanceledException or JsonException)
        {
            throw new AccessException(
                "Платёжный сервис недоступен. Повторите проверку позже.",
                503
            );
        }
    }

    string Validate(JsonElement data, PaymentRecord payment)
    {
        var provider = data.GetProperty("id").GetString() ?? "";
        var amount = data.GetProperty("amount");
        if (
            !Guid.TryParse(provider, out _)
            || (payment.ProviderIdentifier is not null && payment.ProviderIdentifier != provider)
            || amount.GetProperty("value").GetString() != "99.00"
            || amount.GetProperty("currency").GetString() != "RUB"
            || data.GetProperty("metadata").GetProperty("payment_key").GetString()
                != payment.Key.ToString()
            || data.GetProperty("test").GetBoolean() != Test
        )
            throw new AccessException("Данные платежа не совпадают.", 409);
        return provider;
    }

    async Task<PaymentRecord> Refresh(MySqlStorage store, PaymentRecord payment)
    {
        if (payment.ProviderIdentifier is null || payment.Status != "pending")
            return payment;
        var data = await Request(
            HttpMethod.Get,
            "/" + Uri.EscapeDataString(payment.ProviderIdentifier)
        );
        var provider = Validate(data, payment);
        var status = data.GetProperty("status").GetString() ?? "pending";
        if (status == "succeeded" && !data.GetProperty("paid").GetBoolean())
            throw new AccessException("Платёж не подтверждён.", 409);
        store.CompletePayment(payment.Key, provider, status);
        return store.Payments().First(record => record.Key == payment.Key);
    }

    public async Task<PaymentRecord> Create(MySqlStorage store)
    {
        CheckMode(store);
        if (string.IsNullOrWhiteSpace(Shop) || string.IsNullOrWhiteSpace(Secret))
            throw new AccessException(
                "Оплата пока не подключена: настройте ЮKassa на сервере.",
                503
            );
        var origin = configuration["HR_PUBLIC_ORIGIN"] ?? "http://localhost:5080";
        if (!Test && !origin.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            throw new AccessException("Для боевой оплаты требуется публичный HTTPS-адрес.", 503);
        var payment = store.PendingPayment();
        if (payment.ProviderIdentifier is not null)
            return await Refresh(store, payment);
        if (DateTimeOffset.UtcNow - payment.CreatedAt > TimeSpan.FromHours(23))
            throw new AccessException("Нужно сверить старый незавершённый платёж с ЮKassa.", 409);
        var data = await Request(
            HttpMethod.Post,
            "",
            new
            {
                amount = new { value = "99.00", currency = "RUB" },
                capture = true,
                confirmation = new
                {
                    type = "redirect",
                    return_url = origin.TrimEnd('/') + "/account.html",
                },
                description = "HR AI Full — 1 месяц",
                metadata = new { payment_key = payment.Key.ToString() },
            },
            payment.Key
        );
        var provider = Validate(data, payment);
        string? url = null;
        if (
            data.TryGetProperty("confirmation", out var confirmation)
            && confirmation.TryGetProperty("confirmation_url", out var value)
        )
            url = value.GetString();
        if (
            url is not null
            && (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != "https")
        )
            throw new AccessException("Некорректная ссылка оплаты.", 503);
        store.AttachPayment(payment.Key, provider, url);
        return await Refresh(store, store.Payments().First(record => record.Key == payment.Key));
    }

    public async Task<PaymentRecord> Verify(MySqlStorage store, Guid key)
    {
        CheckMode(store);
        var payment = store.Payments().FirstOrDefault(record => record.Key == key)
            ?? throw new AccessException("Платёж не найден.", 404);
        return await Refresh(store, payment);
    }
}
