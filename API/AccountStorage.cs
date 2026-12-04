using System.Security.Cryptography;
using System.Text;
using MySqlConnector;

sealed partial class MySqlStorage
{
    const int PasswordIterations = 600000;

    static string HashPassword(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2(
            password,
            salt,
            PasswordIterations,
            HashAlgorithmName.SHA256,
            32
        );
        return $"pbkdf2-sha256${PasswordIterations}${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}";
    }

    static bool CheckPassword(string password, string stored)
    {
        try
        {
            var parts = stored.Split('$');
            if (
                parts.Length != 4
                || parts[0] != "pbkdf2-sha256"
                || parts[1] != PasswordIterations.ToString()
            )
                return false;
            var expected = Convert.FromBase64String(parts[3]);
            var actual = Rfc2898DeriveBytes.Pbkdf2(
                password,
                Convert.FromBase64String(parts[2]),
                PasswordIterations,
                HashAlgorithmName.SHA256,
                32
            );
            return CryptographicOperations.FixedTimeEquals(expected, actual);
        }
        catch (FormatException)
        {
            return false;
        }
    }

    public int? Register(string login, string name, string password)
    {
        var hash = HashPassword(password);
        using var connection = Open();
        try
        {
            Exec(
                connection,
                null,
                "INSERT INTO users(role_identifier,full_name,login,password_hash) SELECT identifier,@name,@login,@hash FROM roles WHERE name='user'",
                ("@name", name),
                ("@login", login),
                ("@hash", hash)
            );
        }
        catch (MySqlException exception) when (exception.Number == 1062)
        {
            throw new AccessException("Логин уже занят.", 409);
        }
        var identifier = Scalar(
            connection,
            null,
            "SELECT identifier FROM users WHERE login=@login",
            ("@login", login)
        );
        return identifier is null
            ? throw new AccessException("Не найдена роль user. Импортируйте SQL.", 503)
            : Convert.ToInt32(identifier);
    }

    public int? CheckCredentials(string login, string password)
    {
        using var connection = Open();
        using var command = Command(
            connection,
            null,
            "SELECT identifier,password_hash FROM users WHERE login=@login AND is_active=1",
            ("@login", login)
        );
        using var reader = command.ExecuteReader();
        if (!reader.Read())
        {
            HashPassword(password);
            return null;
        }
        return CheckPassword(password, reader.GetString(1)) ? reader.GetInt32(0) : null;
    }

    static string TokenHash(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    public string NewSession()
    {
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        using var connection = Open();
        Exec(
            connection,
            null,
            "DELETE FROM sessions WHERE user_identifier=@owner AND expires_at<=UTC_TIMESTAMP()",
            ("@owner", _ownerIdentifier)
        );
        Exec(
            connection,
            null,
            "INSERT INTO sessions(token_hash,user_identifier,expires_at) VALUES(@hash,@owner,DATE_ADD(UTC_TIMESTAMP(),INTERVAL 7 DAY))",
            ("@hash", TokenHash(token)),
            ("@owner", _ownerIdentifier)
        );
        return token;
    }

    public int? Authenticate(string? token)
    {
        if (token is null || token.Length != 64 || !token.All(Uri.IsHexDigit))
            return null;
        using var connection = Open();
        var result = Scalar(
            connection,
            null,
            "SELECT s.user_identifier FROM sessions s JOIN users u ON u.identifier=s.user_identifier WHERE s.token_hash=@hash AND s.expires_at>UTC_TIMESTAMP() AND u.is_active=1",
            ("@hash", TokenHash(token))
        );
        return result is null || result is DBNull ? null : Convert.ToInt32(result);
    }

    public void Revoke(string token)
    {
        using var connection = Open();
        Exec(
            connection,
            null,
            "DELETE FROM sessions WHERE token_hash=@hash",
            ("@hash", TokenHash(token))
        );
    }

    public AccountInfo Account()
    {
        using var connection = Open();
        using var command = Command(
            connection,
            null,
            "SELECT login,full_name,subscription_expires_at,COALESCE(subscription_expires_at>UTC_TIMESTAMP(),0),(SELECT COUNT(*) FROM vacancies WHERE user_identifier=@owner) FROM users WHERE identifier=@owner AND is_active=1",
            ("@owner", _ownerIdentifier)
        );
        using var reader = command.ExecuteReader();
        if (!reader.Read())
            throw new AccessException("Аккаунт недоступен.", 401);
        var active = Convert.ToBoolean(reader.GetValue(3));
        return new(
            reader.GetString(0),
            reader.GetString(1),
            active,
            reader.IsDBNull(2) ? null : Date(reader, 2),
            Convert.ToInt32(reader.GetValue(4)),
            active ? 200 : 5
        );
    }
}
