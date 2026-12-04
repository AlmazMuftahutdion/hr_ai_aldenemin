using System.Text.Json;

static class VacancyEndpoints
{
    public static void MapVacancyEndpoints(this WebApplication app)
    {
        app.MapGet("/api/vacancies", (MySqlStorage store) =>
        {
            lock (store.Gate)
                return Results.Ok(
                    store.ReadVacancies().OrderByDescending(vacancy => vacancy.CreatedAt).ToArray()
                );
        });
        app.MapGet("/api/vacancies/{identifier:guid}", (Guid identifier, MySqlStorage store) =>
        {
            lock (store.Gate)
            {
                var vacancies = store.ReadVacancies();
                var vacancy = vacancies.FirstOrDefault(vacancy => vacancy.Id == identifier);
                return vacancy is null ? Results.NotFound() : Results.Ok(vacancy);
            }
        });
        app.MapGet(
            "/api/vacancies/{identifier:guid}/report.docx",
            (Guid identifier, MySqlStorage store) =>
            {
                lock (store.Gate)
                {
                    var vacancy = store
                        .ReadVacancies()
                        .FirstOrDefault(item => item.Id == identifier);
                    if (vacancy is null)
                        return Results.NotFound();
                    return Results.File(
                        VacancyDocument.Create(vacancy),
                        "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
                        ReportFileName.FromTitle(vacancy.Title)
                    );
                }
            }
        );
        app.MapPost("/api/vacancies", (VacancyInput input, MySqlStorage store) =>
        {
            if (
                string.IsNullOrWhiteSpace(input.Title)
                || string.IsNullOrWhiteSpace(input.Description)
            )
                return Results.BadRequest(
                    new { error = "Не удалось получить название или описание вакансии." }
                );
            if (
                input.Title.Length > 300
                || input.Description.Length > 60000
                || (input.Skills?.Length ?? 0) > 1000
                || (input.Skills?.Any(skill => skill is null || skill.Length > 500) ?? false)
            )
                return Results.BadRequest(new { error = "Слишком большой объём данных." });
            if (
                !string.IsNullOrWhiteSpace(input.Url)
                && (
                    input.Url.Length > 4096
                    || !Uri.TryCreate(input.Url, UriKind.Absolute, out var uri)
                    || (uri.Scheme != "https" && uri.Scheme != "http")
                    || string.IsNullOrEmpty(uri.Host)
                    || !string.IsNullOrEmpty(uri.UserInfo)
                )
            )
                return Results.BadRequest(
                    new { error = "Укажите корректный HTTP(S)-адрес вакансии." }
                );
            var report = VacancyTextAnalyzer.Analyze(input);
            lock (store.Gate)
            {
                var vacancies = store.ReadVacancies();
                var old = string.IsNullOrEmpty(report.Url)
                    ? null
                    : vacancies.FirstOrDefault(vacancy => vacancy.Url == report.Url);
                if (old is not null)
                    report = report with
                    {
                        Id = old.Id,
                        CreatedAt = old.CreatedAt,
                        Status = old.Status,
                        Notes = old.Notes,
                    };
                store.SaveVacancy(report, create: true);
            }
            return Results.Created($"/api/vacancies/{report.Id}", report);
        });

        // Импорт работает сразу; анализ запускается на сайте, а не в короткоживущем popup.
        app.MapPost(
                "/api/vacancies/{identifier:guid}/analyze",
                async (
                    Guid identifier,
                    AiRequest request,
                    VacancyAi analysisService,
                    MySqlStorage store
                ) =>
                {
                    VacancyReport? vacancy;
                    lock (store.Gate)
                        vacancy = store
                            .ReadVacancies()
                            .FirstOrDefault(vacancy => vacancy.Id == identifier);
                    if (vacancy is null)
                        return Results.NotFound();
                    var model = request.Model ?? "lite";
                    if (model is not ("lite" or "full"))
                        return Results.BadRequest(new { error = "Неизвестная модель." });
                    if (model == "full" && !store.Account().IsSubscribed)
                        return Results.Json(
                            new { error = "HR AI Full доступна только по подписке." },
                            statusCode: 403
                        );
                    VacancyReport report;
                    try
                    {
                        report = await analysisService.AnalyzeAsync(vacancy, model);
                    }
                    catch (Exception exception)
                        when (exception
                                is HttpRequestException
                                    or TaskCanceledException
                                    or JsonException
                                    or InvalidOperationException
                        )
                    {
                        app.Logger.LogWarning(
                            "AI analysis failed: {Type}",
                            exception.GetType().Name
                        );
                        var message =
                            exception is InvalidOperationException ? exception.Message
                            : exception is TaskCanceledException
                                ? "Превышено время ожидания локальной модели."
                            : exception is JsonException
                                ? "Модель вернула некорректный JSON. Повторите анализ."
                            : "Сервис анализа временно недоступен. Повторите попытку позже.";
                        return Results.Json(
                            new { error = message + " Предыдущий отчёт сохранён." },
                            statusCode: 503
                        );
                    }
                    lock (store.Gate)
                    {
                        var vacancies = store.ReadVacancies();
                        if (!vacancies.Any(vacancy => vacancy.Id == identifier))
                            return Results.NotFound();
                        var latest = vacancies.First(vacancy => vacancy.Id == identifier);
                        if (
                            latest.Title != vacancy.Title
                            || latest.Description != vacancy.Description
                            || latest.Company != vacancy.Company
                            || latest.Salary != vacancy.Salary
                            || latest.Location != vacancy.Location
                            || latest.Experience != vacancy.Experience
                            || !latest.Skills.SequenceEqual(vacancy.Skills)
                        )
                            return Results.Conflict(
                                new
                                {
                                    error = "Вакансия изменилась во время анализа. Повторите анализ.",
                                }
                            );
                        report = report with { Status = latest.Status, Notes = latest.Notes };
                        store.SaveVacancy(report, full: model == "full");
                    }
                    return Results.Ok(report);
                }
            )
            .RequireRateLimiting("analysis");
        app.MapDelete("/api/vacancies/{identifier:guid}", (Guid identifier, MySqlStorage store) =>
        {
            lock (store.Gate)
            {
                var vacancies = store.ReadVacancies();
                if (!vacancies.Any(vacancy => vacancy.Id == identifier))
                    return Results.NotFound();
                store.DeleteVacancy(identifier);
                return Results.NoContent();
            }
        });
        app.MapPut(
            "/api/vacancies/{identifier:guid}/notes",
            (Guid identifier, VacancyNotes input, MySqlStorage store) =>
            {
                if (
                    input.Status is not ("open" or "closed" or "paused")
                    || (input.Notes?.Length ?? 0) > 10000
                )
                    return Results.BadRequest(
                        new { error = "Некорректный статус или слишком длинные заметки." }
                    );
                lock (store.Gate)
                {
                    var vacancies = store.ReadVacancies();
                    var old = vacancies.FirstOrDefault(vacancy => vacancy.Id == identifier);
                    if (old is null)
                        return Results.NotFound();
                    var updated = old with { Status = input.Status!, Notes = input.Notes?.Trim() };
                    store.SaveVacancy(updated);
                    return Results.Ok(updated);
                }
            }
        );
    }
}
