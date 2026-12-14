using Npgsql;

namespace DataAccess;

public sealed record DambrugAccount(int Id, string Name, string Email, string PasswordHash);

public interface IDambrugAccounts
{
    Task<DambrugAccount?> FindByEmailAsync(string email, CancellationToken cancellationToken);
    Task<bool> SetPasswordHashAsync(int id, string hash, CancellationToken cancellationToken);
}

public sealed class DambrugAccounts(NpgsqlDataSource database) : IDambrugAccounts
{
    public async Task<DambrugAccount?> FindByEmailAsync(string email, CancellationToken cancellationToken)
    {
        await using var command = database.CreateCommand("""
            SELECT id, navn, email, password_hash
            FROM dambrug
            WHERE lower(email) = lower($1)
            LIMIT 2
            """);
        command.Parameters.AddWithValue(email);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken)) return null;

        var account = new DambrugAccount(reader.GetInt32(0), reader.GetString(1),
            reader.GetString(2), reader.GetString(3));
        return await reader.ReadAsync(cancellationToken) ? null : account;
    }

    public async Task<bool> SetPasswordHashAsync(int id, string hash, CancellationToken cancellationToken)
    {
        await using var command = database.CreateCommand("UPDATE dambrug SET password_hash = $2 WHERE id = $1");
        command.Parameters.AddWithValue(id);
        command.Parameters.AddWithValue(hash);
        return await command.ExecuteNonQueryAsync(cancellationToken) == 1;
    }
}
