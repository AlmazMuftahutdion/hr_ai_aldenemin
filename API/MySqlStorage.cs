using System.Text.Json;
using MySqlConnector;

sealed partial class MySqlStorage
{
    readonly string _connectionString;
    readonly JsonSerializerOptions _jsonOptions;
    readonly int _ownerIdentifier;
    static readonly object[] s_userGates = Enumerable
        .Range(0, 128)
        .Select(_ => new object())
        .ToArray();
    public object Gate => s_userGates[_ownerIdentifier % s_userGates.Length];
    public bool IsTestDatabase =>
        new MySqlConnectionStringBuilder(_connectionString).Database.EndsWith(
            "_test",
            StringComparison.Ordinal
        );

    public MySqlStorage(IConfiguration configuration, JsonSerializerOptions options)
    {
        _jsonOptions = options;
        var configured = configuration.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(configured))
        {
            var password = configuration["HR_MYSQL_PASSWORD"];
            if (string.IsNullOrEmpty(password))
                throw new InvalidOperationException(
                    "Set HR_MYSQL_PASSWORD before launching the API."
                );
            configured = new MySqlConnectionStringBuilder
            {
                Server = configuration["MySql:Host"] ?? "localhost",
                Port = uint.Parse(configuration["MySql:Port"] ?? "3306"),
                Database = configuration["MySql:Database"] ?? "hr_ai_commercial",
                UserID = configuration["MySql:User"] ?? "hr_app",
                Password = password,
                ConnectionTimeout = 5,
                DefaultCommandTimeout = 20,
            }.ConnectionString;
        }
        _connectionString = new MySqlConnectionStringBuilder(configured)
        {
            GuidFormat = MySqlGuidFormat.None,
        }.ConnectionString;
        _ownerIdentifier = 0;
    }

    MySqlStorage(string connectionString, JsonSerializerOptions jsonOptions, int ownerIdentifier)
    {
        _connectionString = connectionString;
        _jsonOptions = jsonOptions;
        _ownerIdentifier = ownerIdentifier;
    }

    public MySqlStorage ForUser(int userIdentifier) =>
        new(_connectionString, _jsonOptions, userIdentifier);

    MySqlConnection Open()
    {
        var connection = new MySqlConnection(_connectionString);
        try
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "SET time_zone = '+00:00'";
            command.ExecuteNonQuery();
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    static MySqlCommand Command(
        MySqlConnection connection,
        MySqlTransaction? transaction,
        string sql,
        params (string Name, object? Value)[] parameters
    )
    {
        var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
            command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return command;
    }

    static object? Scalar(
        MySqlConnection connection,
        MySqlTransaction? transaction,
        string sql,
        params (string, object?)[] parameters
    )
    {
        using var command = Command(connection, transaction, sql, parameters);
        return command.ExecuteScalar();
    }

    static int Exec(
        MySqlConnection connection,
        MySqlTransaction? transaction,
        string sql,
        params (string, object?)[] parameters
    )
    {
        using var command = Command(connection, transaction, sql, parameters);
        return command.ExecuteNonQuery();
    }

    static string? Text(MySqlDataReader reader, int index) =>
        reader.IsDBNull(index) ? null : reader.GetString(index);

    static DateTimeOffset Date(MySqlDataReader reader, int index) =>
        new(DateTime.SpecifyKind(reader.GetDateTime(index), DateTimeKind.Utc));

    string Encode<T>(T value) => JsonSerializer.Serialize(value, _jsonOptions);

    T? Decode<T>(string? value) =>
        value is null ? default : JsonSerializer.Deserialize<T>(value, _jsonOptions);

    static string DbStatus(string status) =>
        status switch
        {
            "closed" => "closed",
            "paused" => "draft",
            _ => "active",
        };

    static string UiStatus(string status) =>
        status switch
        {
            "closed" or "archived" => "closed",
            "draft" => "paused",
            _ => "open",
        };

    int? FindVacancyId(
        MySqlConnection connection,
        MySqlTransaction? transaction,
        Guid identifier
    )
    {
        var value = Scalar(
            connection,
            transaction,
            "SELECT identifier FROM vacancies WHERE external_identifier=@guid AND user_identifier=@owner",
            ("@guid", identifier.ToString()),
            ("@owner", _ownerIdentifier)
        );
        return value is null || value is DBNull ? null : Convert.ToInt32(value);
    }

    public bool IsReady()
    {
        try
        {
            using var connection = Open();
            return Convert.ToInt32(
                    Scalar(connection, null, "SELECT COUNT(*) FROM roles WHERE name='user'")
                ) == 1
                && Convert.ToInt32(
                    Scalar(
                        connection,
                        null,
                        "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema=DATABASE() AND table_type='BASE TABLE'"
                    )
                ) >= 10;
        }
        catch (MySqlException)
        {
            return false;
        }
    }
}
