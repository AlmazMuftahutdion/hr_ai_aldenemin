using System.Text.RegularExpressions;

sealed class AccessException(string message, int status) : Exception(message)
{
    public int Status { get; } = status;
}

record Credentials(
    string? Login,
    string? Password,
    string? FullName = null,
    bool Extension = false
);

record AccountInfo(
    string Login,
    string FullName,
    bool IsSubscribed,
    DateTimeOffset? SubscriptionExpiresAt,
    int VacancyCount,
    int VacancyLimit,
    int MonthlyPrice = 99
);

static class AccountEndpoints
{
    public static IResult Login(
        MySqlStorage store,
        Credentials input,
        HttpContext context,
        bool register
    )
    {
        var login = input.Login?.Trim().ToLowerInvariant() ?? "";
        if (
            !Regex.IsMatch(login, @"^[a-z0-9._-]{3,60}$")
            || input.Password is null
            || input.Password.Length is < 10 or > 128
        )
            return Results.BadRequest(
                new
                {
                    error = "Логин: 3–60 латинских букв, цифр, точек, дефисов или подчёркиваний. Пароль: 10–128 символов.",
                }
            );
        var name = input.FullName?.Trim();
        if (register && (string.IsNullOrEmpty(name) || name.Length > 150))
            return Results.BadRequest(new { error = "Укажите имя (до 150 символов)." });
        var identifier = register
            ? store.Register(login, name!, input.Password)
            : store.CheckCredentials(login, input.Password);
        if (identifier is null)
            return Results.Json(new { error = "Неверный логин или пароль." }, statusCode: 401);
        var token = store.ForUser(identifier.Value).NewSession();
        context.Response.Headers.CacheControl = "no-store";
        if (input.Extension)
            return Results.Ok(new { token, account = store.ForUser(identifier.Value).Account() });
        var publicOrigin = context.RequestServices.GetRequiredService<IConfiguration>()[
            "HR_PUBLIC_ORIGIN"
        ];
        context.Response.Cookies.Append(
            "hr_session",
            token,
            new CookieOptions
            {
                HttpOnly = true,
                SameSite = SameSiteMode.Lax,
                Secure =
                    context.Request.IsHttps
                    || (
                        publicOrigin?.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                        ?? false
                    ),
                MaxAge = TimeSpan.FromDays(7),
                Path = "/",
            }
        );
        return Results.Ok(store.ForUser(identifier.Value).Account());
    }
}
