using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using MySqlConnector;

sealed class AccessException(string message,int status) : Exception(message) { public int Status {get;}=status; }
record Credentials(string? Login, string? Password, string? FullName = null, bool Extension = false);
record AccountInfo(string Login,string FullName,bool IsSubscribed,DateTimeOffset? SubscriptionExpiresAt,int VacancyCount,int VacancyLimit,int MonthlyPrice = 99);
static class AccountEndpoints
{
    public static IResult Login(MySqlStorage store,Credentials input,HttpContext ctx,bool register)
    {
        var login=input.Login?.Trim().ToLowerInvariant() ?? "";
        if(!Regex.IsMatch(login,@"^[a-z0-9._-]{3,60}$") || input.Password is null || input.Password.Length is < 10 or > 128)
            return Results.BadRequest(new {error="Логин: 3–60 латинских букв, цифр, точек, дефисов или подчёркиваний. Пароль: 10–128 символов."});
        var name=input.FullName?.Trim();
        if(register && (string.IsNullOrEmpty(name)||name.Length>150)) return Results.BadRequest(new {error="Укажите имя (до 150 символов)."});
        var identifier=register ? store.Register(login,name!,input.Password) : store.CheckCredentials(login,input.Password);
        if(identifier is null) return Results.Json(new {error="Неверный логин или пароль."},statusCode:401);
        var token=store.ForUser(identifier.Value).NewSession();
        ctx.Response.Headers.CacheControl="no-store";
        if(input.Extension) return Results.Ok(new {token,account=store.ForUser(identifier.Value).Account()});
        var publicOrigin=ctx.RequestServices.GetRequiredService<IConfiguration>()["HR_PUBLIC_ORIGIN"];
        ctx.Response.Cookies.Append("hr_session",token,new CookieOptions {HttpOnly=true,SameSite=SameSiteMode.Lax,Secure=ctx.Request.IsHttps || (publicOrigin?.StartsWith("https://",StringComparison.OrdinalIgnoreCase)??false),MaxAge=TimeSpan.FromDays(7),Path="/"});
        return Results.Ok(store.ForUser(identifier.Value).Account());
    }
}
sealed partial class MySqlStorage
{
    const int PasswordIterations=600000;
    static string HashPassword(string password)
    {
        var salt=RandomNumberGenerator.GetBytes(16);
        var hash=Rfc2898DeriveBytes.Pbkdf2(password,salt,PasswordIterations,HashAlgorithmName.SHA256,32);
        return $"pbkdf2-sha256${PasswordIterations}${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}";
    }
    static bool CheckPassword(string password,string stored)
    {
        try {
            var parts=stored.Split('$');
            if(parts.Length!=4||parts[0]!="pbkdf2-sha256"||parts[1]!=PasswordIterations.ToString()) return false;
            var expected=Convert.FromBase64String(parts[3]);
            var actual=Rfc2898DeriveBytes.Pbkdf2(password,Convert.FromBase64String(parts[2]),PasswordIterations,HashAlgorithmName.SHA256,32);
            return CryptographicOperations.FixedTimeEquals(expected,actual);
        } catch(FormatException) { return false; }
    }
    public int? Register(string login,string name,string password)
    {
        var hash=HashPassword(password);
        using var c=Open();
        try {
            Exec(c,null,"INSERT INTO users(role_identifier,full_name,login,password_hash) SELECT identifier,@name,@login,@hash FROM roles WHERE name='user'",("@name",name),("@login",login),("@hash",hash));
        } catch(MySqlException ex) when(ex.Number==1062) {throw new AccessException("Логин уже занят.",409);}
        var identifier=Scalar(c,null,"SELECT identifier FROM users WHERE login=@login",("@login",login));
        return identifier is null ? throw new AccessException("Не найдена роль user. Импортируйте SQL.",503) : Convert.ToInt32(identifier);
    }
    public int? CheckCredentials(string login,string password)
    {
        using var c=Open(); using var cmd=Command(c,null,"SELECT identifier,password_hash FROM users WHERE login=@login AND is_active=1",("@login",login));
        using var reader=cmd.ExecuteReader();
        if(!reader.Read()) { HashPassword(password); return null; }
        return CheckPassword(password,reader.GetString(1)) ? reader.GetInt32(0) : null;
    }
    static string TokenHash(string token)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    public string NewSession()
    {
        var token=Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        using var c=Open();
        Exec(c,null,"DELETE FROM sessions WHERE user_identifier=@owner AND expires_at<=UTC_TIMESTAMP()",("@owner",owner));
        Exec(c,null,"INSERT INTO sessions(token_hash,user_identifier,expires_at) VALUES(@hash,@owner,DATE_ADD(UTC_TIMESTAMP(),INTERVAL 7 DAY))",("@hash",TokenHash(token)),("@owner",owner));
        return token;
    }
    public int? Authenticate(string? token)
    {
        if(token is null||token.Length!=64||!token.All(Uri.IsHexDigit)) return null;
        using var c=Open();
        var result=Scalar(c,null,"SELECT s.user_identifier FROM sessions s JOIN users u ON u.identifier=s.user_identifier WHERE s.token_hash=@hash AND s.expires_at>UTC_TIMESTAMP() AND u.is_active=1",("@hash",TokenHash(token)));
        return result is null||result is DBNull ? null : Convert.ToInt32(result);
    }
    public void Revoke(string token) { using var c=Open(); Exec(c,null,"DELETE FROM sessions WHERE token_hash=@hash",("@hash",TokenHash(token))); }
    public AccountInfo Account()
    {
        using var c=Open(); using var cmd=Command(c,null,"SELECT login,full_name,subscription_expires_at,COALESCE(subscription_expires_at>UTC_TIMESTAMP(),0),(SELECT COUNT(*) FROM vacancies WHERE user_identifier=@owner) FROM users WHERE identifier=@owner AND is_active=1",("@owner",owner));
        using var r=cmd.ExecuteReader(); if(!r.Read()) throw new AccessException("Аккаунт недоступен.",401);
        var active=Convert.ToBoolean(r.GetValue(3));
        return new(r.GetString(0),r.GetString(1),active,r.IsDBNull(2)?null:Date(r,2),Convert.ToInt32(r.GetValue(4)),active?200:5);
    }
}
