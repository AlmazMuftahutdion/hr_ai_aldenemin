record VacancyInput(
    string? Title,
    string? Company,
    string? Salary,
    string? Experience,
    string? Location,
    string? Url,
    string? Description,
    string[]? Skills
);

record VacancyReport(
    Guid Id,
    string Title,
    string? Company,
    string? Salary,
    string? Experience,
    string? Location,
    string Url,
    string Description,
    string[] Skills,
    string[] Requirements,
    string[] Responsibilities,
    string[] Conditions,
    string[] Other,
    DateTimeOffset CreatedAt,
    string AnalysisMode,
    string[]? Preferred = null,
    string[]? SourceSkills = null,
    string Status = "open",
    string? Notes = null
);

record AiRequest(string? Model);

record VacancyNotes(string? Status, string? Notes);
