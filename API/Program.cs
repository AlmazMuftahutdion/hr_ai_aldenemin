using Microsoft.AspNetCore.RateLimiting;
using System.Threading.RateLimiting;
using MySqlConnector;
using System.Text.Json;
using System.Text.RegularExpressions;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.ConfigureKestrel(options=>options.Limits.MaxRequestBodySize=1_000_000);

builder.Services.AddHttpClient<VacancyAi>(client => client.Timeout = TimeSpan.FromMinutes(3))
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddHttpClient("ml-health", c => c.Timeout = TimeSpan.FromSeconds(2));
builder.Services.AddHttpContextAccessor();
var json = new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true };
var rootStore = new MySqlStorage(builder.Configuration, json);
builder.Services.AddScoped<MySqlStorage>(services => {
    var context = services.GetRequiredService<IHttpContextAccessor>().HttpContext!;
    return rootStore.ForUser((int)context.Items["owner"]!);
});
builder.Services.AddHttpClient<PaymentGateway>(c => c.Timeout = TimeSpan.FromSeconds(25))
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddRateLimiter(options => {
    options.RejectionStatusCode = 429;
    options.AddPolicy("login", ctx => RateLimitPartition.GetFixedWindowLimiter(ctx.Connection.RemoteIpAddress?.ToString() ?? "local", _=>new FixedWindowRateLimiterOptions {PermitLimit=20,Window=TimeSpan.FromMinutes(1)}));
    options.AddPolicy("payment", ctx => RateLimitPartition.GetFixedWindowLimiter(ctx.Items["owner"]?.ToString() ?? "anonymous", _=>new FixedWindowRateLimiterOptions {PermitLimit=30,Window=TimeSpan.FromMinutes(1)}));
    options.AddPolicy("analysis", ctx => RateLimitPartition.GetConcurrencyLimiter(ctx.Items["owner"]?.ToString() ?? "anonymous", _=>new ConcurrencyLimiterOptions {PermitLimit=2,QueueLimit=0}));
});
var app = builder.Build();

app.Use(async (context, next) => {
    try { await next(); }
    catch (AccessException ex) when (!context.Response.HasStarted) {
        context.Response.StatusCode=ex.Status;
        await context.Response.WriteAsJsonAsync(new {error=ex.Message});
    }
    catch (MySqlException ex) when (!context.Response.HasStarted) {
        app.Logger.LogError("MySQL error {Number}", ex.Number);
        context.Response.StatusCode = 503;
        await context.Response.WriteAsJsonAsync(new { error = "Ошибка MySQL. Изменения не подтверждены. Проверьте подключение и схему БД." });
    }
});

// Запросы с посторонних сайтов не должны менять локальные данные.
app.Use(async (context, next) => {
    var origin = context.Request.Headers["Origin"].ToString();
    var publicOrigin = builder.Configuration["HR_PUBLIC_ORIGIN"];
    if (origin.Length > 0 && origin != "http://localhost:5080" && origin != "http://127.0.0.1:5080" &&
        origin != publicOrigin && !origin.StartsWith("chrome-extension://", StringComparison.Ordinal)) {
        context.Response.StatusCode = 403; return;
    }
    await next();
});
app.UseRouting();
app.Use(async (context,next) => {
    var path=context.Request.Path.Value ?? "";
    if (path.StartsWith("/api/",StringComparison.OrdinalIgnoreCase) &&
        !new[]{"/api/health","/api/auth/login","/api/auth/register"}.Contains(path,StringComparer.OrdinalIgnoreCase)) {
        var header=context.Request.Headers.Authorization.ToString();
        var bearer=header.StartsWith("Bearer ",StringComparison.OrdinalIgnoreCase);
        var token=bearer ? header[7..] : context.Request.Cookies["hr_session"];
        if (!bearer && context.Request.Headers["Origin"].ToString().StartsWith("chrome-extension://",StringComparison.Ordinal)) token=null;
        var owner=rootStore.Authenticate(token);
        if (owner is null) { context.Response.StatusCode=401; await context.Response.WriteAsJsonAsync(new {error="Войдите в аккаунт."}); return; }
        context.Items["owner"]=owner.Value; context.Items["token"]=token;
        context.Response.Headers.CacheControl="no-store";
    }
    await next();
});
app.UseRateLimiter();
app.MapPost("/api/auth/register", (Credentials input, HttpContext ctx) => AccountEndpoints.Login(rootStore,input,ctx,true)).RequireRateLimiting("login");
app.MapPost("/api/auth/login", (Credentials input, HttpContext ctx) => AccountEndpoints.Login(rootStore,input,ctx,false)).RequireRateLimiting("login");
app.MapPost("/api/auth/logout", (HttpContext ctx) => { rootStore.Revoke((string)ctx.Items["token"]!); ctx.Response.Cookies.Delete("hr_session",new CookieOptions {Path="/"}); return Results.NoContent(); });
app.MapGet("/api/account", (MySqlStorage store) => Results.Ok(store.Account()));
app.MapGet("/api/billing/config", (MySqlStorage store,PaymentGateway gateway) => Results.Ok(gateway.Status(store)));
app.MapGet("/api/payments", (MySqlStorage store) => Results.Ok(store.Payments()));
app.MapPost("/api/payments", async (MySqlStorage store,PaymentGateway gateway) => Results.Ok(await gateway.Create(store))).RequireRateLimiting("payment");
app.MapPost("/api/payments/{key:guid}/verify", async (Guid key,MySqlStorage store,PaymentGateway gateway) => Results.Ok(await gateway.Verify(store,key))).RequireRateLimiting("payment");
app.UseDefaultFiles();
app.UseStaticFiles();
app.MapGet("/api/health", async (IHttpClientFactory factory) => {
    var ready = false;
    try { using var response = await factory.CreateClient("ml-health").GetAsync($"{(builder.Configuration["HR_ML_URL"] ?? "http://127.0.0.1:5090").TrimEnd('/')}/health"); ready = response.IsSuccessStatusCode; }
    catch (HttpRequestException) { } catch (TaskCanceledException) { }
    var dbReady = rootStore.IsReady();
    return Results.Json(new { status = dbReady ? "ok" : "error", analysis = "lite/full", mlReady = ready, dbReady, storage = "mysql", version = "3.0-commercial" }, statusCode: dbReady ? 200 : 503);
});
app.MapGet("/api/vacancies", (MySqlStorage store) => { lock (store.Gate) return Results.Ok(store.ReadVacancies().OrderByDescending(v => v.CreatedAt).ToArray()); });
app.MapGet("/api/vacancies/{id:guid}", (Guid id, MySqlStorage store) => {
    lock (store.Gate) {
        var vacancies = store.ReadVacancies();
        var vacancy = vacancies.FirstOrDefault(v => v.Id == id);
        return vacancy is null ? Results.NotFound() : Results.Ok(vacancy);
    }
});
app.MapPost("/api/vacancies", (VacancyInput input, MySqlStorage store) => {
    if (string.IsNullOrWhiteSpace(input.Title) || string.IsNullOrWhiteSpace(input.Description))
        return Results.BadRequest(new { error = "Не удалось получить название или описание вакансии." });
    if (input.Title.Length > 300 || input.Description.Length > 60000 || (input.Skills?.Length ?? 0) > 1000 || (input.Skills?.Any(s => s is null || s.Length > 500) ?? false))
        return Results.BadRequest(new { error = "Слишком большой объём данных." });
    if (!string.IsNullOrWhiteSpace(input.Url) && (input.Url.Length > 4096 ||
        !Uri.TryCreate(input.Url, UriKind.Absolute, out var uri) ||
        (uri.Scheme != "https" && uri.Scheme != "http") ||
        string.IsNullOrEmpty(uri.Host) || !string.IsNullOrEmpty(uri.UserInfo)))
        return Results.BadRequest(new { error = "Укажите корректный HTTP(S)-адрес вакансии." });
    var report = Analyze(input);
    lock (store.Gate) {
        var vacancies = store.ReadVacancies();
        var old = string.IsNullOrEmpty(report.Url) ? null : vacancies.FirstOrDefault(v => v.Url == report.Url);
        if (old is not null) report = report with { Id = old.Id, CreatedAt = old.CreatedAt, Status = old.Status, Notes = old.Notes };
        store.SaveVacancy(report, create: true);
    }
    return Results.Created($"/api/vacancies/{report.Id}", report);
});
// Импорт работает сразу; анализ запускается на сайте, а не в короткоживущем popup.
app.MapPost("/api/vacancies/{id:guid}/analyze", async (Guid id, AiRequest request, VacancyAi ai, MySqlStorage store) => {
    VacancyReport? vacancy;
    lock (store.Gate) vacancy = store.ReadVacancies().FirstOrDefault(v => v.Id == id);
    if (vacancy is null) return Results.NotFound();
    var model = request.Model ?? "lite";
    if (model is not ("lite" or "full")) return Results.BadRequest(new {error="Неизвестная модель."});
    if (model == "full" && !store.Account().IsSubscribed) return Results.Json(new {error="HR AI Full доступна только по подписке."},statusCode:403);
    VacancyReport report;
    try { report = await ai.AnalyzeAsync(vacancy, model); }
    catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException) {
        app.Logger.LogWarning("AI analysis failed: {Type}", ex.GetType().Name);
        var message = ex is InvalidOperationException ? ex.Message : ex is TaskCanceledException
            ? "Превышено время ожидания локальной модели."
            : ex is JsonException ? "Модель вернула некорректный JSON. Повторите анализ."
            : "Локальная модель недоступна. Запустите START_ML.cmd.";
        return Results.Json(new { error = message + " Предыдущий отчёт сохранён." }, statusCode: 503);
    }
    lock (store.Gate) {
        var vacancies = store.ReadVacancies();
        if (!vacancies.Any(v => v.Id == id)) return Results.NotFound();
        var latest = vacancies.First(v => v.Id == id);
        if (latest.Title != vacancy.Title || latest.Description != vacancy.Description || latest.Company != vacancy.Company || latest.Salary != vacancy.Salary || latest.Location != vacancy.Location || latest.Experience != vacancy.Experience || !latest.Skills.SequenceEqual(vacancy.Skills))
            return Results.Conflict(new { error = "Вакансия изменилась во время анализа. Повторите анализ." });
        report = report with { Status = latest.Status, Notes = latest.Notes };
        store.SaveVacancy(report, full: model == "full");
    }
    return Results.Ok(report);
}).RequireRateLimiting("analysis");
app.MapDelete("/api/vacancies/{id:guid}", (Guid id, MySqlStorage store) => {
    lock (store.Gate) {
        var vacancies = store.ReadVacancies();
        var candidates = store.ReadCandidates();
        if (!vacancies.Any(v => v.Id == id)) return Results.NotFound();
        if (candidates.Any(c => c.VacancyId == id)) return Results.Conflict(new { error = "Сначала отвяжите резюме от вакансии." });
        store.DeleteVacancy(id);
        return Results.NoContent();
    }
});
app.MapPut("/api/vacancies/{id:guid}/notes", (Guid id, VacancyNotes input, MySqlStorage store) => {
    if (input.Status is not ("open" or "closed" or "paused") || (input.Notes?.Length ?? 0) > 10000)
        return Results.BadRequest(new { error = "Некорректный статус или слишком длинные заметки." });
    lock (store.Gate) {
        var vacancies = store.ReadVacancies();
        var old = vacancies.FirstOrDefault(v => v.Id == id);
        if (old is null) return Results.NotFound();
        var updated = old with { Status = input.Status!, Notes = input.Notes?.Trim() };
        store.SaveVacancy(updated);
        return Results.Ok(updated);
    }
});
app.MapGet("/api/candidates", (MySqlStorage store) => { lock (store.Gate) return Results.Ok(store.ReadCandidates().OrderByDescending(c => c.UpdatedAt).ToArray()); });
app.MapPost("/api/candidates", (CandidateInput input, MySqlStorage store) => {
    if (!ValidCandidate(input)) return Results.BadRequest(new { error = "Укажите название карточки и текст резюме (до 60 000 символов)." });
    lock (store.Gate) {
        var vacancies = store.ReadVacancies();
        var candidates = store.ReadCandidates();
        if (input.VacancyId is Guid vid && !vacancies.Any(v => v.Id == vid)) return Results.BadRequest(new { error = "Вакансия не найдена." });
        if (!string.IsNullOrWhiteSpace(input.Source) && input.Source.StartsWith("https://", StringComparison.OrdinalIgnoreCase) && candidates.Any(c => c.Source == input.Source.Trim()))
            return Results.Conflict(new { error = "Резюме из этого источника уже есть. Откройте сохранённую карточку для редактирования." });
        var record = MakeCandidate(Guid.NewGuid(), input); store.SaveCandidate(record,create:true);
        return Results.Created($"/api/candidates/{record.Id}", record);
    }
});
app.MapPut("/api/candidates/{id:guid}", (Guid id, CandidateInput input, MySqlStorage store) => {
    if (!ValidCandidate(input)) return Results.BadRequest(new { error = "Проверьте размер полей и наличие текста резюме." });
    lock (store.Gate) {
        var vacancies = store.ReadVacancies();
        var candidates = store.ReadCandidates();
        if (!candidates.Any(c => c.Id == id)) return Results.NotFound();
        if (input.VacancyId is Guid vid && !vacancies.Any(v => v.Id == vid)) return Results.BadRequest(new { error = "Вакансия не найдена." });
        var record = MakeCandidate(id, input); store.SaveCandidate(record);
        return Results.Ok(record);
    }
});
app.MapDelete("/api/candidates/{id:guid}", (Guid id, MySqlStorage store) => {
    lock (store.Gate) {
        var candidates = store.ReadCandidates();
        if (!candidates.Any(c => c.Id == id)) return Results.NotFound(); store.DeleteCandidate(id);
        return Results.NoContent();
    }
});
app.MapGet("/api/backup", (MySqlStorage store) => { lock (store.Gate) return Results.File(store.Export(), "application/zip", "hr-ai-data.zip"); });
app.Run();

static bool ValidCandidate(CandidateInput i) => !string.IsNullOrWhiteSpace(i.Name) && i.Name.Length <= 300 &&
    !string.IsNullOrWhiteSpace(i.Text) && i.Text.Length <= 60000 && (i.Notes?.Length ?? 0) <= 10000 &&
    (i.Facts?.Length ?? 0) <= 10000 && (i.Source?.Length ?? 0) <= 1000 && (i.Draft?.Length ?? 0) <= 20000;
static Candidate MakeCandidate(Guid id, CandidateInput i) => new(id, i.Name!.Trim(), i.Text!.Trim(), i.Source?.Trim(), i.VacancyId,
    i.Facts?.Trim(), i.Notes?.Trim(), i.Draft?.Trim(), DateTimeOffset.UtcNow);

// Детерминированный анализ: сохраняем только фрагменты исходного текста.
static VacancyReport Analyze(VacancyInput input) {
    var sections = new Dictionary<string, List<string>> {
        ["requirements"] = new(), ["responsibilities"] = new(), ["conditions"] = new(), ["other"] = new()
    };
    string current = "other";
    foreach (var raw in input.Description!.Split('\n')) {
        var line = raw.Trim().TrimStart('•', '–', '—', '-', ' ').Trim();
        if (line.Length == 0) continue;
        var match = Regex.Match(line, @"^(?<head>требования|ожидания|что мы ожидаем|что нужно|мы ожидаем|обязанности|задачи|чем предстоит заниматься|что предстоит делать|условия|мы предлагаем|что мы предлагаем|requirements|responsibilities|benefits|conditions)\s*(?::\s*(?<rest>.*))?$", RegexOptions.IgnoreCase);
        if (match.Success) {
            var head = match.Groups["head"].Value.ToLowerInvariant();
            current = Regex.IsMatch(head, "требования|ожида|ожидания|что нужно|requirements") ? "requirements" :
                Regex.IsMatch(head, "обязанности|задачи|предстоит|responsibilities") ? "responsibilities" : "conditions";
            line = match.Groups["rest"].Value.Trim();
            if (line.Length == 0) continue;
        }
        if (!sections[current].Contains(line)) sections[current].Add(line);
    }
    var url = string.IsNullOrWhiteSpace(input.Url) ? "" : new Uri(input.Url).GetLeftPart(UriPartial.Query);
    if (!string.IsNullOrEmpty(url) && Uri.TryCreate(url, UriKind.Absolute, out var sourceUri) &&
        (sourceUri.Host == "hh.ru" || sourceUri.Host.EndsWith(".hh.ru", StringComparison.OrdinalIgnoreCase) || sourceUri.Host == "avito.ru" || sourceUri.Host.EndsWith(".avito.ru", StringComparison.OrdinalIgnoreCase)))
        url = sourceUri.GetLeftPart(UriPartial.Path).TrimEnd('/');
    return new VacancyReport(Guid.NewGuid(), input.Title!.Trim(), input.Company?.Trim(), input.Salary?.Trim(),
        input.Experience?.Trim(), input.Location?.Trim(), url, input.Description,
        (input.Skills ?? Array.Empty<string>()).Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s.Trim()).Distinct().Take(100).ToArray(),
        sections["requirements"].ToArray(), sections["responsibilities"].ToArray(), sections["conditions"].ToArray(),
        sections["other"].ToArray(), DateTimeOffset.UtcNow, "local-demo", SourceSkills: (input.Skills ?? Array.Empty<string>()).Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s.Trim()).Distinct().Take(100).ToArray());
}
record VacancyInput(string? Title, string? Company, string? Salary, string? Experience, string? Location, string? Url, string? Description, string[]? Skills);
record VacancyReport(Guid Id, string Title, string? Company, string? Salary, string? Experience, string? Location, string Url,
    string Description, string[] Skills, string[] Requirements, string[] Responsibilities, string[] Conditions, string[] Other,
    DateTimeOffset CreatedAt, string AnalysisMode, string[]? Preferred = null, string[]? SourceSkills = null, string Status = "open", string? Notes = null);

record AiRequest(string? Model, bool CloudConsent = false);

record VacancyNotes(string? Status, string? Notes);
record CandidateInput(string? Name, string? Text, string? Source, Guid? VacancyId, string? Facts, string? Notes, string? Draft);
record Candidate(Guid Id, string Name, string Text, string? Source, Guid? VacancyId, string? Facts, string? Notes, string? Draft, DateTimeOffset UpdatedAt);
