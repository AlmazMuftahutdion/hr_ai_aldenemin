using System.Text.Json;
using MySqlConnector;

sealed partial class MySqlStorage
{
    record ReportFields(
        string[]? Skills,
        string[]? Requirements,
        string[]? Responsibilities,
        string[]? Conditions,
        string[]? Other,
        string[]? Preferred
    );

    public List<VacancyReport> ReadVacancies()
    {
        using var connection = Open();
        using var command = Command(
            connection,
            null,
            """
            SELECT v.external_identifier,v.title,v.company,v.salary_text,v.experience,v.location,v.source_url,v.description,
                   v.created_at,v.status,v.source_skill_data,r.model_name,r.report_data,n.content
            FROM vacancies v
            LEFT JOIN reports r ON r.identifier=(SELECT MAX(rr.identifier) FROM reports rr WHERE rr.vacancy_identifier=v.identifier)
            LEFT JOIN notes n ON n.identifier=(SELECT MAX(nn.identifier) FROM notes nn WHERE nn.vacancy_identifier=v.identifier AND nn.user_identifier=v.user_identifier)
            WHERE v.user_identifier=@owner AND v.external_identifier IS NOT NULL
            """,
            ("@owner", _ownerIdentifier)
        );
        using var reader = command.ExecuteReader();
        var result = new List<VacancyReport>();
        while (reader.Read())
        {
            var fields = Decode<ReportFields>(Text(reader, 12));
            result.Add(
                new VacancyReport(
                    Guid.Parse(reader.GetString(0)),
                    reader.GetString(1),
                    Text(reader, 2),
                    Text(reader, 3),
                    Text(reader, 4),
                    Text(reader, 5),
                    Text(reader, 6) ?? "",
                    reader.GetString(7),
                    fields?.Skills ?? [],
                    fields?.Requirements ?? [],
                    fields?.Responsibilities ?? [],
                    fields?.Conditions ?? [],
                    fields?.Other ?? [],
                    Date(reader, 8),
                    Text(reader, 11) ?? "source-extract",
                    fields?.Preferred,
                    Decode<string[]>(Text(reader, 10)),
                    UiStatus(reader.GetString(9)),
                    Text(reader, 13)
                )
            );
        }
        return result;
    }

    public void SaveVacancy(VacancyReport vacancy, bool create = false, bool full = false)
    {
        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        var plan = LockPlan(connection, transaction);
        var existing = FindVacancyId(connection, transaction, vacancy.Id);
        if (full && !plan)
            throw new AccessException("HR AI Full доступна только по подписке.", 403);
        if (existing is null)
        {
            if (!create)
                throw new AccessException("Вакансия не найдена.", 404);
            var count = Convert.ToInt32(
                Scalar(
                    connection,
                    transaction,
                    "SELECT COUNT(*) FROM vacancies WHERE user_identifier=@owner",
                    ("@owner", _ownerIdentifier)
                )
            );
            if (count >= (plan ? 200 : 5))
                throw new AccessException(
                    "Лимит вакансий исчерпан. Удалите вакансию или продлите подписку.",
                    409
                );
            if (
                !string.IsNullOrEmpty(vacancy.Url)
                && Convert.ToInt32(
                    Scalar(
                        connection,
                        transaction,
                        "SELECT COUNT(*) FROM vacancies WHERE user_identifier=@owner AND source_url=@url",
                        ("@owner", _ownerIdentifier),
                        ("@url", vacancy.Url)
                    )
                ) > 0
            )
                throw new AccessException("Вакансия уже сохранена. Обновите страницу.", 409);
        }
        SaveVacancy(connection, transaction, vacancy);
        transaction.Commit();
    }

    bool LockPlan(MySqlConnection connection, MySqlTransaction transaction)
    {
        var plan = Scalar(
            connection,
            transaction,
            "SELECT COALESCE(subscription_expires_at > UTC_TIMESTAMP(),0) FROM users WHERE identifier=@owner AND is_active=1 FOR UPDATE",
            ("@owner", _ownerIdentifier)
        );
        if (plan is null || plan is DBNull)
            throw new AccessException("Аккаунт недоступен.", 401);
        return Convert.ToBoolean(plan);
    }

    void SaveVacancy(
        MySqlConnection connection,
        MySqlTransaction transaction,
        VacancyReport vacancy
    )
    {
        var guid = vacancy.Id.ToString();
        var identifier = FindVacancyId(connection, transaction, vacancy.Id);
        if (identifier is null)
        {
            Exec(
                connection,
                transaction,
                """
                INSERT INTO vacancies (external_identifier,user_identifier,title,company,location,salary_text,experience,description,source_url,status,created_at,source_skill_data)
                VALUES (@guid,@owner,@title,@company,@location,@salary,@experience,@description,@url,@status,@created,@source)
                """,
                ("@guid", guid),
                ("@owner", _ownerIdentifier),
                ("@title", vacancy.Title),
                ("@company", vacancy.Company),
                ("@location", vacancy.Location),
                ("@salary", vacancy.Salary),
                ("@experience", vacancy.Experience),
                ("@description", vacancy.Description),
                ("@url", vacancy.Url),
                ("@status", DbStatus(vacancy.Status)),
                ("@created", vacancy.CreatedAt.UtcDateTime),
                ("@source", Encode(vacancy.SourceSkills ?? vacancy.Skills ?? []))
            );
            identifier = FindVacancyId(connection, transaction, vacancy.Id)
                ?? throw new InvalidOperationException("Vacancy insert failed.");
        }
        else
            Exec(
                connection,
                transaction,
                """
                UPDATE vacancies SET title=@title,company=@company,location=@location,salary_text=@salary,experience=@experience,description=@description,source_url=@url,status=@status,source_skill_data=@source
                WHERE identifier=@identifier AND user_identifier=@owner
                """,
                ("@identifier", identifier),
                ("@owner", _ownerIdentifier),
                ("@title", vacancy.Title),
                ("@company", vacancy.Company),
                ("@location", vacancy.Location),
                ("@salary", vacancy.Salary),
                ("@experience", vacancy.Experience),
                ("@description", vacancy.Description),
                ("@url", vacancy.Url),
                ("@status", DbStatus(vacancy.Status)),
                ("@source", Encode(vacancy.SourceSkills ?? vacancy.Skills ?? []))
            );
        var data = Encode(
            new ReportFields(
                vacancy.Skills,
                vacancy.Requirements,
                vacancy.Responsibilities,
                vacancy.Conditions,
                vacancy.Other,
                vacancy.Preferred
            )
        );
        // Store latest report, including initial deterministic report; keep a single current version per vacancy.
        Exec(
            connection,
            transaction,
            "DELETE FROM reports WHERE vacancy_identifier=@identifier",
            ("@identifier", identifier)
        );
        Exec(
            connection,
            transaction,
            "INSERT INTO reports(vacancy_identifier,model_name,report_data) VALUES(@identifier,@model,@data)",
            ("@identifier", identifier),
            ("@model", vacancy.AnalysisMode),
            ("@data", data)
        );
        Exec(
            connection,
            transaction,
            "DELETE FROM notes WHERE vacancy_identifier=@identifier AND user_identifier=@owner",
            ("@identifier", identifier),
            ("@owner", _ownerIdentifier)
        );
        if (vacancy.Notes is not null)
            Exec(
                connection,
                transaction,
                "INSERT INTO notes(user_identifier,vacancy_identifier,content) VALUES(@owner,@identifier,@note)",
                ("@owner", _ownerIdentifier),
                ("@identifier", identifier),
                ("@note", vacancy.Notes)
            );
        Exec(
            connection,
            transaction,
            "DELETE FROM vacancy_skills WHERE vacancy_identifier=@identifier",
            ("@identifier", identifier)
        );
        foreach (
            var skill in (vacancy.Skills ?? [])
                .Where(skill => !string.IsNullOrWhiteSpace(skill) && skill.Length <= 150)
                .Distinct(StringComparer.OrdinalIgnoreCase)
        )
        {
            Exec(
                connection,
                transaction,
                "INSERT IGNORE INTO skills(name) VALUES(@skill)",
                ("@skill", skill)
            );
            Exec(
                connection,
                transaction,
                "INSERT IGNORE INTO vacancy_skills(vacancy_identifier,skill_identifier) SELECT @identifier,identifier FROM skills WHERE name=@skill",
                ("@identifier", identifier),
                ("@skill", skill)
            );
        }
    }

    public void DeleteVacancy(Guid guid)
    {
        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        LockPlan(connection, transaction);
        var identifier = FindVacancyId(connection, transaction, guid);
        if (identifier is null)
            return;
        Exec(
            connection,
            transaction,
            "DELETE FROM notes WHERE vacancy_identifier=@identifier AND user_identifier=@owner",
            ("@identifier", identifier),
            ("@owner", _ownerIdentifier)
        );
        Exec(
            connection,
            transaction,
            "DELETE FROM vacancies WHERE identifier=@identifier AND user_identifier=@owner",
            ("@identifier", identifier),
            ("@owner", _ownerIdentifier)
        );
        transaction.Commit();
    }
}
