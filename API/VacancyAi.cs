using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

// Локальная обученная модель. Интернет и API-ключ не нужны.
sealed class VacancyAi(HttpClient http, IConfiguration config)
{
    public async Task<VacancyReport> AnalyzeAsync(VacancyReport vacancy, string model)
    {
        // Python HTTPServer читает тело по Content-Length, а не chunked.
        var sourceSkills = vacancy.SourceSkills ?? vacancy.Skills;
        var bytes = JsonSerializer.SerializeToUtf8Bytes(
            new
            {
                description = vacancy.Description,
                skills = sourceSkills,
                model,
            }
        );
        using var content = new ByteArrayContent(bytes);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json")
        {
            CharSet = "utf-8",
        };
        content.Headers.ContentLength = bytes.Length;
        var mlUrl = (config["HR_ML_URL"] ?? "http://127.0.0.1:5090").TrimEnd('/');
        using var response = await http.PostAsync($"{mlUrl}/analyze", content);
        if (!response.IsSuccessStatusCode)
        {
            var detail = "";
            try
            {
                using var error = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                if (
                    error.RootElement.ValueKind == JsonValueKind.Object
                    && error.RootElement.TryGetProperty("error", out var value)
                    && value.ValueKind == JsonValueKind.String
                )
                    detail = value.GetString() ?? "";
            }
            catch (JsonException) { }
            if (detail.Length > 300)
                detail = detail[..300];
            throw new InvalidOperationException(
                $"Локальная модель вернула HTTP {(int)response.StatusCode}. {detail}".Trim()
            );
        }
        var result = await response.Content.ReadFromJsonAsync<Dictionary<string, string[]>>()
            ?? throw new InvalidOperationException("Пустой ответ модели.");
        var source = vacancy.Description + "\n" + string.Join("\n", sourceSkills);
        string[] Read(string key) =>
            result.TryGetValue(key, out var values) && values is not null
                ? values
                    .Where(value =>
                        !string.IsNullOrWhiteSpace(value)
                        && source.Contains(value, StringComparison.Ordinal)
                    )
                    .Distinct()
                    .ToArray()
                : Array.Empty<string>();
        var experience = Read("experience_evidence");
        var salary = Read("salary_evidence");
        bool Missing(string? text) =>
            string.IsNullOrWhiteSpace(text)
            || text.Trim().Equals("Не указано", StringComparison.OrdinalIgnoreCase);
        return vacancy with
        {
            Experience =
                Missing(vacancy.Experience) && experience.Length == 1
                    ? experience[0]
                    : vacancy.Experience,
            Salary = Missing(vacancy.Salary) && salary.Length == 1 ? salary[0] : vacancy.Salary,
            Skills = Read("skills"),
            Requirements = Read("requirements"),
            Responsibilities = Read("responsibilities"),
            Conditions = Read("conditions"),
            Other = Read("other"),
            Preferred = Read("preferred"),
            SourceSkills = sourceSkills,
            AnalysisMode = model == "full" ? "hr-ai-full" : "hr-ai-lite",
        };
    }
}
