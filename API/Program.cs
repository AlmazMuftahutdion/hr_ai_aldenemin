using System.Text.Json;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using MySqlConnector;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 1_000_000);

builder
    .Services.AddHttpClient<VacancyAi>(client => client.Timeout = TimeSpan.FromMinutes(3))
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddHttpClient("ml-health", client => client.Timeout = TimeSpan.FromSeconds(2));
builder.Services.AddHttpContextAccessor();
var jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true };
var rootStore = new MySqlStorage(builder.Configuration, jsonOptions);
builder.Services.AddScoped<MySqlStorage>(services =>
{
    var context = services.GetRequiredService<IHttpContextAccessor>().HttpContext!;
    return rootStore.ForUser((int)context.Items["owner"]!);
});
builder
    .Services.AddHttpClient<PaymentGateway>(client => client.Timeout = TimeSpan.FromSeconds(25))
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = 429;
    options.AddPolicy("login", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "local",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 20,
                Window = TimeSpan.FromMinutes(1),
            }
        )
    );
    options.AddPolicy("payment", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Items["owner"]?.ToString() ?? "anonymous",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 30,
                Window = TimeSpan.FromMinutes(1),
            }
        )
    );
    options.AddPolicy("analysis", context =>
        RateLimitPartition.GetConcurrencyLimiter(
            context.Items["owner"]?.ToString() ?? "anonymous",
            _ => new ConcurrencyLimiterOptions { PermitLimit = 2, QueueLimit = 0 }
        )
    );
});
var app = builder.Build();

app.Use(
    async (context, next) =>
    {
        try
        {
            await next();
        }
        catch (AccessException exception) when (!context.Response.HasStarted)
        {
            context.Response.StatusCode = exception.Status;
            await context.Response.WriteAsJsonAsync(new { error = exception.Message });
        }
        catch (MySqlException exception) when (!context.Response.HasStarted)
        {
            app.Logger.LogError("MySQL error {Number}", exception.Number);
            context.Response.StatusCode = 503;
            await context.Response.WriteAsJsonAsync(
                new
                {
                    error = "Ошибка MySQL. Изменения не подтверждены. Проверьте подключение и схему БД.",
                }
            );
        }
    }
);

// Запросы с посторонних сайтов не должны менять локальные данные.
app.Use(
    async (context, next) =>
    {
        var origin = context.Request.Headers["Origin"].ToString();
        var publicOrigin = builder.Configuration["HR_PUBLIC_ORIGIN"];
        if (
            origin.Length > 0
            && origin != "http://localhost:5080"
            && origin != "http://127.0.0.1:5080"
            && origin != publicOrigin
            && !origin.StartsWith("chrome-extension://", StringComparison.Ordinal)
        )
        {
            context.Response.StatusCode = 403;
            return;
        }
        await next();
    }
);
app.UseRouting();
app.Use(
    async (context, next) =>
    {
        var path = context.Request.Path.Value ?? "";
        if (
            path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase)
            && !new[] { "/api/health", "/api/auth/login", "/api/auth/register" }.Contains(
                path,
                StringComparer.OrdinalIgnoreCase
            )
        )
        {
            var header = context.Request.Headers.Authorization.ToString();
            var bearer = header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase);
            var token = bearer ? header[7..] : context.Request.Cookies["hr_session"];
            if (
                !bearer
                && context
                    .Request.Headers["Origin"]
                    .ToString()
                    .StartsWith("chrome-extension://", StringComparison.Ordinal)
            )
                token = null;
            var owner = rootStore.Authenticate(token);
            if (owner is null)
            {
                context.Response.StatusCode = 401;
                await context.Response.WriteAsJsonAsync(new { error = "Войдите в аккаунт." });
                return;
            }
            context.Items["owner"] = owner.Value;
            context.Items["token"] = token;
            context.Response.Headers.CacheControl = "no-store";
        }
        await next();
    }
);
app.UseRateLimiter();
app.MapPost("/api/auth/register", (Credentials input, HttpContext context) =>
        AccountEndpoints.Login(rootStore, input, context, true)
    )
    .RequireRateLimiting("login");
app.MapPost("/api/auth/login", (Credentials input, HttpContext context) =>
        AccountEndpoints.Login(rootStore, input, context, false)
    )
    .RequireRateLimiting("login");
app.MapPost("/api/auth/logout", (HttpContext context) =>
{
    rootStore.Revoke((string)context.Items["token"]!);
    context.Response.Cookies.Delete("hr_session", new CookieOptions { Path = "/" });
    return Results.NoContent();
});
app.MapGet("/api/account", (MySqlStorage store) => Results.Ok(store.Account()));
app.MapGet("/api/billing/config", (MySqlStorage store, PaymentGateway gateway) =>
    Results.Ok(gateway.Status(store))
);
app.MapGet("/api/payments", (MySqlStorage store) => Results.Ok(store.Payments()));
app.MapPost("/api/payments", async (MySqlStorage store, PaymentGateway gateway) =>
        Results.Ok(await gateway.Create(store))
    )
    .RequireRateLimiting("payment");
app.MapPost(
        "/api/payments/{key:guid}/verify",
        async (Guid key, MySqlStorage store, PaymentGateway gateway) =>
            Results.Ok(await gateway.Verify(store, key))
    )
    .RequireRateLimiting("payment");
app.UseDefaultFiles();
app.UseStaticFiles();
app.MapGet("/api/health", async (IHttpClientFactory factory) =>
{
    var ready = false;
    try
    {
        using var response = await factory
            .CreateClient("ml-health")
            .GetAsync(
                $"{(builder.Configuration["HR_ML_URL"] ?? "http://127.0.0.1:5090").TrimEnd('/')}/health"
            );
        ready = response.IsSuccessStatusCode;
    }
    catch (HttpRequestException) { }
    catch (TaskCanceledException) { }
    var dbReady = rootStore.IsReady();
    return Results.Json(
        new
        {
            status = dbReady ? "ok" : "error",
            analysis = "lite/full",
            mlReady = ready,
            dbReady,
            storage = "mysql",
            version = "3.0-commercial",
        },
        statusCode: dbReady ? 200 : 503
    );
});
app.MapGet("/api/backup", (MySqlStorage store) =>
{
    lock (store.Gate)
        return Results.File(store.Export(), "application/zip", "hr-ai-data.zip");
});
app.MapVacancyEndpoints();
app.Run();
