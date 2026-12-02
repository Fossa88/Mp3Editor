// author: Jay, Josh
// I would like to acknowledge that we partially had the help of ai usage for this section of code.

using Microsoft.AspNetCore.Identity;
using MySqlConnector;
using System.Globalization;

namespace Mp3Editor.Services;

public sealed class MySqlAccountStore : IAccountStore
{
    private readonly IConfiguration _configuration;
    private readonly IPasswordHasher<string> _passwordHasher;

    public MySqlAccountStore(
        IConfiguration configuration,
        IPasswordHasher<string> passwordHasher)
    {
        _configuration = configuration;
        _passwordHasher = passwordHasher;
    }

    public async Task<bool> RegisterAsync(
        string username,
        string password,
        CancellationToken cancellationToken)
    {
        var passwordHash = _passwordHasher.HashPassword(username, password);
        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);

        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO `users` (`username`, `password_hash`)
            VALUES (@username, @passwordHash)
            """;
        command.Parameters.Add("@username", MySqlDbType.VarChar, 100).Value = username;
        command.Parameters.Add("@passwordHash", MySqlDbType.VarChar, 255).Value = passwordHash;

        try
        {
            await command.ExecuteNonQueryAsync(cancellationToken);
            return true;
        }
        catch (MySqlException exception) when (exception.Number == 1062)
        {
            return false;
        }
    }

    public async Task<bool> AuthenticateAsync(
        string username,
        string password,
        CancellationToken cancellationToken)
    {
        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);

        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT `password_hash`
            FROM `users`
            WHERE `username` = @username
            LIMIT 1
            """;
        command.Parameters.Add("@username", MySqlDbType.VarChar, 100).Value = username;

        var result = await command.ExecuteScalarAsync(cancellationToken);
        if (result is not string passwordHash)
            return false;

        return _passwordHasher.VerifyHashedPassword(username, passwordHash, password)
            != PasswordVerificationResult.Failed;
    }

    private MySqlConnection CreateConnection()
    {
        var host = _configuration["MYSQL_HOST"];
        var portValue = _configuration["MYSQL_PORT"];
        var username = _configuration["MYSQL_USER"];
        var password = _configuration["MYSQL_PASSWORD"];
        var database = _configuration["MYSQL_DATABASE"];

        var missingVariables = new List<string>();
        if (string.IsNullOrWhiteSpace(host))
            missingVariables.Add("MYSQL_HOST");
        if (string.IsNullOrWhiteSpace(portValue))
            missingVariables.Add("MYSQL_PORT");
        if (string.IsNullOrWhiteSpace(username))
            missingVariables.Add("MYSQL_USER");
        if (password is null)
            missingVariables.Add("MYSQL_PASSWORD");
        if (string.IsNullOrWhiteSpace(database))
            missingVariables.Add("MYSQL_DATABASE");

        if (missingVariables.Count > 0)
        {
            throw new InvalidOperationException(
                $"Required MySQL environment variables are not configured: {string.Join(", ", missingVariables)}.");
        }

        if (!uint.TryParse(portValue, NumberStyles.None, CultureInfo.InvariantCulture, out var port)
            || port == 0
            || port > 65535)
        {
            throw new InvalidOperationException("MYSQL_PORT must be a valid TCP port.");
        }

        var connectionString = new MySqlConnectionStringBuilder
        {
            Server = host,
            Port = port,
            UserID = username,
            Password = password,
            Database = database
        };

        return new MySqlConnection(connectionString.ConnectionString);
    }
}
