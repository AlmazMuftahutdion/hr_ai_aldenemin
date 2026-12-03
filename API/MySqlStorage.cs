using MySqlConnector;
using System.IO.Compression;
using System.Text.Json;

// Local, single-workspace repository. Every write is committed before the API updates its cache.
sealed partial class MySqlStorage
{
    readonly string connectionString;
    readonly JsonSerializerOptions json;
    readonly int owner;
    static readonly object[] UserGates = Enumerable.Range(0,128).Select(_=>new object()).ToArray();
    public object Gate => UserGates[owner % UserGates.Length];
    public bool IsTestDatabase => new MySqlConnectionStringBuilder(connectionString).Database.EndsWith("_test",StringComparison.Ordinal);

    public MySqlStorage(IConfiguration config, JsonSerializerOptions options)
    {
        json = options;
        var configured = config.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(configured))
        {
            var password = config["HR_MYSQL_PASSWORD"];
            if (string.IsNullOrEmpty(password))
                throw new InvalidOperationException("Set HR_MYSQL_PASSWORD before launching the API.");
            configured = new MySqlConnectionStringBuilder {
                Server = config["MySql:Host"] ?? "localhost",
                Port = uint.Parse(config["MySql:Port"] ?? "3306"),
                Database = config["MySql:Database"] ?? "hr_ai_commercial",
                UserID = config["MySql:User"] ?? "hr_app", Password = password,
                ConnectionTimeout = 5, DefaultCommandTimeout = 20
            }.ConnectionString;
        }
        connectionString = new MySqlConnectionStringBuilder(configured) { GuidFormat = MySqlGuidFormat.None }.ConnectionString;
        owner = 0;
    }
    MySqlStorage(string connectionString, JsonSerializerOptions json, int owner)
    { this.connectionString = connectionString; this.json = json; this.owner = owner; }
    public MySqlStorage ForUser(int userIdentifier) => new(connectionString, json, userIdentifier);

    MySqlConnection Open()
    {
        var c = new MySqlConnection(connectionString);
        try { c.Open(); using var cmd=c.CreateCommand(); cmd.CommandText="SET time_zone = '+00:00'"; cmd.ExecuteNonQuery(); return c; } catch { c.Dispose(); throw; }
    }
    static MySqlCommand Command(MySqlConnection c, MySqlTransaction? t, string sql, params (string Name, object? Value)[] parameters)
    {
        var cmd = c.CreateCommand(); cmd.Transaction = t; cmd.CommandText = sql;
        foreach (var (name, value) in parameters) cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return cmd;
    }
    static object? Scalar(MySqlConnection c, MySqlTransaction? t, string sql, params (string, object?)[] p)
    { using var cmd = Command(c, t, sql, p); return cmd.ExecuteScalar(); }
    static int Exec(MySqlConnection c, MySqlTransaction? t, string sql, params (string, object?)[] p)
    { using var cmd = Command(c, t, sql, p); return cmd.ExecuteNonQuery(); }
    static string? Text(MySqlDataReader r, int i) => r.IsDBNull(i) ? null : r.GetString(i);
    static DateTimeOffset Date(MySqlDataReader r, int i) => new(DateTime.SpecifyKind(r.GetDateTime(i), DateTimeKind.Utc));
    string Encode<T>(T value) => JsonSerializer.Serialize(value, json);
    T? Decode<T>(string? value) => value is null ? default : JsonSerializer.Deserialize<T>(value, json);
    static string DbStatus(string s) => s switch { "closed" => "closed", "paused" => "draft", _ => "active" };
    static string UiStatus(string s) => s switch { "closed" or "archived" => "closed", "draft" => "paused", _ => "open" };
    int? FindId(MySqlConnection c, MySqlTransaction? t, bool vacancy, Guid identifier)
    {
        var value = Scalar(c, t, vacancy ? "SELECT identifier FROM vacancies WHERE external_identifier=@guid AND user_identifier=@owner" : "SELECT identifier FROM candidates WHERE external_identifier=@guid AND user_identifier=@owner", ("@guid", identifier.ToString()), ("@owner", owner));
        return value is null || value is DBNull ? null : Convert.ToInt32(value);
    }
    public bool IsReady()
    {
        try { using var c = Open(); return Convert.ToInt32(Scalar(c, null, "SELECT COUNT(*) FROM roles WHERE name='user'")) == 1 && Convert.ToInt32(Scalar(c,null,"SELECT COUNT(*) FROM information_schema.tables WHERE table_schema=DATABASE() AND table_type='BASE TABLE'")) >= 16; }
        catch (MySqlException) { return false; }
    }

    record ReportFields(string[]? Skills, string[]? Requirements, string[]? Responsibilities, string[]? Conditions, string[]? Other, string[]? Preferred);

    public List<VacancyReport> ReadVacancies()
    {
        using var c = Open();
        using var cmd = Command(c, null, """
            SELECT v.external_identifier,v.title,v.company,v.salary_text,v.experience,v.location,v.source_url,v.description,
                   v.created_at,v.status,v.source_skill_data,r.model_name,r.report_data,n.content
            FROM vacancies v
            LEFT JOIN reports r ON r.identifier=(SELECT MAX(rr.identifier) FROM reports rr WHERE rr.vacancy_identifier=v.identifier)
            LEFT JOIN notes n ON n.identifier=(SELECT MAX(nn.identifier) FROM notes nn WHERE nn.vacancy_identifier=v.identifier AND nn.user_identifier=v.user_identifier)
            WHERE v.user_identifier=@owner AND v.external_identifier IS NOT NULL
            """, ("@owner", owner));
        using var r = cmd.ExecuteReader(); var result = new List<VacancyReport>();
        while (r.Read())
        {
            var fields = Decode<ReportFields>(Text(r,12));
            result.Add(new VacancyReport(Guid.Parse(r.GetString(0)),r.GetString(1),Text(r,2),Text(r,3),Text(r,4),Text(r,5),Text(r,6) ?? "",r.GetString(7),
                fields?.Skills ?? [],fields?.Requirements ?? [],fields?.Responsibilities ?? [],fields?.Conditions ?? [],fields?.Other ?? [],Date(r,8),Text(r,11) ?? "local-demo",fields?.Preferred,
                Decode<string[]>(Text(r,10)),UiStatus(r.GetString(9)),Text(r,13)));
        }
        return result;
    }

    public List<Candidate> ReadCandidates()
    {
        using var c = Open();
        using var cmd = Command(c,null,"""
            SELECT c.external_identifier,c.full_name,r.resume_text,r.source_url,v.external_identifier,r.facts,c.recruiter_note,l.content,c.updated_at
            FROM candidates c
            JOIN resumes r ON r.identifier=(SELECT MAX(rr.identifier) FROM resumes rr WHERE rr.candidate_identifier=c.identifier)
            LEFT JOIN applications a ON a.identifier=(SELECT MAX(aa.identifier) FROM applications aa WHERE aa.candidate_identifier=c.identifier)
            LEFT JOIN vacancies v ON v.identifier=a.vacancy_identifier AND v.user_identifier=c.user_identifier
            LEFT JOIN letters l ON l.identifier=(SELECT MAX(ll.identifier) FROM letters ll WHERE ll.candidate_identifier=c.identifier AND ll.user_identifier=c.user_identifier AND ll.status='draft')
            WHERE c.user_identifier=@owner AND c.external_identifier IS NOT NULL
            """,("@owner",owner));
        using var r = cmd.ExecuteReader(); var result = new List<Candidate>();
        while(r.Read()) result.Add(new Candidate(Guid.Parse(r.GetString(0)),Text(r,1) ?? "",r.GetString(2),Text(r,3),
            r.IsDBNull(4) ? null : Guid.Parse(r.GetString(4)),Text(r,5),Text(r,6),Text(r,7),Date(r,8)));
        return result;
    }

    public void SaveVacancy(VacancyReport v, bool create = false, bool full = false)
    {
        using var c=Open(); using var t=c.BeginTransaction();
        var plan = LockPlan(c,t);
        var existing = FindId(c,t,true,v.Id);
        if (full && !plan) throw new AccessException("HR AI Full доступна только по подписке.",403);
        if (existing is null) {
            if (!create) throw new AccessException("Вакансия не найдена.",404);
            var count = Convert.ToInt32(Scalar(c,t,"SELECT COUNT(*) FROM vacancies WHERE user_identifier=@owner",("@owner",owner)));
            if (count >= (plan ? 200 : 5)) throw new AccessException("Лимит вакансий исчерпан. Удалите вакансию или продлите подписку.",409);
            if (!string.IsNullOrEmpty(v.Url) && Convert.ToInt32(Scalar(c,t,"SELECT COUNT(*) FROM vacancies WHERE user_identifier=@owner AND source_url=@url",("@owner",owner),("@url",v.Url))) > 0)
                throw new AccessException("Вакансия уже сохранена. Обновите страницу.",409);
        }
        SaveVacancy(c,t,v); t.Commit();
    }
    bool LockPlan(MySqlConnection c, MySqlTransaction t) {
        var plan=Scalar(c,t,"SELECT COALESCE(subscription_expires_at > UTC_TIMESTAMP(),0) FROM users WHERE identifier=@owner AND is_active=1 FOR UPDATE",("@owner",owner));
        if(plan is null || plan is DBNull) throw new AccessException("Аккаунт недоступен.",401);
        return Convert.ToBoolean(plan);
    }
    void SaveVacancy(MySqlConnection c, MySqlTransaction t, VacancyReport v)
    {
        var guid = v.Id.ToString();
        var identifier = FindId(c,t,true,v.Id);
        if (identifier is null)
        {
            Exec(c,t,"""
                INSERT INTO vacancies (external_identifier,user_identifier,title,company,location,salary_text,experience,description,source_url,status,created_at,source_skill_data)
                VALUES (@guid,@owner,@title,@company,@location,@salary,@experience,@description,@url,@status,@created,@source)
                """, ("@guid",guid),("@owner",owner),("@title",v.Title),("@company",v.Company),("@location",v.Location),("@salary",v.Salary),
                ("@experience",v.Experience),("@description",v.Description),("@url",v.Url),("@status",DbStatus(v.Status)),("@created",v.CreatedAt.UtcDateTime),("@source",Encode(v.SourceSkills ?? v.Skills ?? [])));
            identifier = FindId(c,t,true,v.Id) ?? throw new InvalidOperationException("Vacancy insert failed.");
        }
        else Exec(c,t,"""
            UPDATE vacancies SET title=@title,company=@company,location=@location,salary_text=@salary,experience=@experience,description=@description,source_url=@url,status=@status,source_skill_data=@source
            WHERE identifier=@identifier AND user_identifier=@owner
            """,("@identifier",identifier),("@owner",owner),("@title",v.Title),("@company",v.Company),("@location",v.Location),("@salary",v.Salary),
            ("@experience",v.Experience),("@description",v.Description),("@url",v.Url),("@status",DbStatus(v.Status)),("@source",Encode(v.SourceSkills ?? v.Skills ?? [])));
        var data=Encode(new ReportFields(v.Skills,v.Requirements,v.Responsibilities,v.Conditions,v.Other,v.Preferred));
        // Store latest report, including initial deterministic report; keep a single current version per vacancy.
        Exec(c,t,"DELETE FROM reports WHERE vacancy_identifier=@identifier",("@identifier",identifier));
        Exec(c,t,"INSERT INTO reports(vacancy_identifier,model_name,report_data) VALUES(@identifier,@model,@data)",("@identifier",identifier),("@model",v.AnalysisMode),("@data",data));
        Exec(c,t,"DELETE FROM notes WHERE vacancy_identifier=@identifier AND user_identifier=@owner",("@identifier",identifier),("@owner",owner));
        if(v.Notes is not null) Exec(c,t,"INSERT INTO notes(user_identifier,vacancy_identifier,content) VALUES(@owner,@identifier,@note)",("@owner",owner),("@identifier",identifier),("@note",v.Notes));
        Exec(c,t,"DELETE FROM vacancy_skills WHERE vacancy_identifier=@identifier",("@identifier",identifier));
        foreach(var skill in (v.Skills ?? []).Where(x=>!string.IsNullOrWhiteSpace(x) && x.Length<=150).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            Exec(c,t,"INSERT IGNORE INTO skills(name) VALUES(@skill)",("@skill",skill));
            Exec(c,t,"INSERT IGNORE INTO vacancy_skills(vacancy_identifier,skill_identifier) SELECT @identifier,identifier FROM skills WHERE name=@skill",("@identifier",identifier),("@skill",skill));
        }
    }
    public void DeleteVacancy(Guid guid)
    {
        using var c=Open(); using var t=c.BeginTransaction(); LockPlan(c,t);
        var identifier=FindId(c,t,true,guid); if(identifier is null) return;
        if(Convert.ToInt32(Scalar(c,t,"SELECT COUNT(*) FROM applications WHERE vacancy_identifier=@identifier",("@identifier",identifier)))>0) throw new AccessException("Сначала отвяжите резюме от вакансии.",409);
        Exec(c,t,"DELETE FROM notes WHERE vacancy_identifier=@identifier AND user_identifier=@owner",("@identifier",identifier),("@owner",owner));
        Exec(c,t,"DELETE FROM vacancies WHERE identifier=@identifier AND user_identifier=@owner",("@identifier",identifier),("@owner",owner)); t.Commit();
    }
    public void SaveCandidate(Candidate v, bool create=false)
    { using var c=Open(); using var t=c.BeginTransaction(); LockPlan(c,t); if(!create && FindId(c,t,false,v.Id) is null) throw new AccessException("Резюме не найдено.",404); SaveCandidate(c,t,v); t.Commit(); }
    void SaveCandidate(MySqlConnection c,MySqlTransaction t,Candidate v)
    {
        var identifier=FindId(c,t,false,v.Id);
        if(identifier is null)
        {
            Exec(c,t,"INSERT INTO candidates(external_identifier,user_identifier,full_name,recruiter_note,updated_at) VALUES(@guid,@owner,@name,@note,@date)",
                ("@guid",v.Id.ToString()),("@owner",owner),("@name",v.Name),("@note",v.Notes),("@date",v.UpdatedAt.UtcDateTime));
            identifier=FindId(c,t,false,v.Id) ?? throw new InvalidOperationException("Candidate insert failed.");
        }
        else Exec(c,t,"UPDATE candidates SET full_name=@name,recruiter_note=@note,updated_at=@date WHERE identifier=@identifier AND user_identifier=@owner",("@identifier",identifier),("@owner",owner),("@name",v.Name),("@note",v.Notes),("@date",v.UpdatedAt.UtcDateTime));
        Exec(c,t,"DELETE FROM resumes WHERE candidate_identifier=@identifier",("@identifier",identifier));
        Exec(c,t,"INSERT INTO resumes(candidate_identifier,resume_text,source_url,facts) VALUES(@identifier,@text,@source,@facts)",("@identifier",identifier),("@text",v.Text),("@source",v.Source),("@facts",v.Facts));
        Exec(c,t,"DELETE FROM letters WHERE candidate_identifier=@identifier AND user_identifier=@owner AND status='draft'",("@identifier",identifier),("@owner",owner));
        // Existing UI supports one optional vacancy per candidate.
        var target=v.VacancyId is Guid vid ? FindId(c,t,true,vid) ?? throw new InvalidOperationException("Linked vacancy not found.") : (int?)null;
        Exec(c,t,"DELETE FROM applications WHERE candidate_identifier=@identifier AND (@target IS NULL OR vacancy_identifier<>@target)",("@identifier",identifier),("@target",target));
        int? application=null;
        if(target is not null)
        {
            Exec(c,t,"INSERT IGNORE INTO applications(vacancy_identifier,candidate_identifier) VALUES(@target,@identifier)",("@target",target),("@identifier",identifier));
            application=Convert.ToInt32(Scalar(c,t,"SELECT identifier FROM applications WHERE vacancy_identifier=@target AND candidate_identifier=@identifier",("@target",target),("@identifier",identifier)));
        }
        if(v.Draft is not null) Exec(c,t,"INSERT INTO letters(candidate_identifier,application_identifier,user_identifier,content,status) VALUES(@identifier,@application,@owner,@draft,'draft')",("@identifier",identifier),("@application",application),("@owner",owner),("@draft",v.Draft));
    }
    public void DeleteCandidate(Guid guid)
    {
        using var c=Open(); using var t=c.BeginTransaction(); LockPlan(c,t); var identifier=FindId(c,t,false,guid); if(identifier is null)return;
        Exec(c,t,"DELETE FROM notes WHERE application_identifier IN (SELECT identifier FROM applications WHERE candidate_identifier=@identifier)",("@identifier",identifier));
        Exec(c,t,"DELETE FROM candidates WHERE identifier=@identifier AND user_identifier=@owner",("@identifier",identifier),("@owner",owner)); t.Commit();
    }
    public byte[] Export()
    {
        using var buffer=new MemoryStream();
        using(var zip=new ZipArchive(buffer,ZipArchiveMode.Create,true))
        {
            void Write<T>(string name,T records) { using var entry=zip.CreateEntry(name).Open(); JsonSerializer.Serialize(entry,records,json); }
            Write("vacancies.json",ReadVacancies()); Write("candidates.json",ReadCandidates());
        }
        return buffer.ToArray();
    }
}
