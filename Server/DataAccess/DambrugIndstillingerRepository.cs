using Npgsql;

namespace DataAccess;

/// <summary>Settings stored on the dambrug itself.</summary>
public interface IDambrugIndstillingerRepository
{
    /// <summary>How often a new feeding sheet is made, in days. Null if the dambrug does not exist.</summary>
    Task<int?> GetFodringsarkDageAsync(int dambrugId, CancellationToken cancellationToken = default);

    /// <summary>Saves how often a new feeding sheet is made. Returns false if the dambrug does not exist.</summary>
    Task<bool> SetFodringsarkDageAsync(int dambrugId, int dage, CancellationToken cancellationToken = default);
}

public class DambrugIndstillingerRepository(NpgsqlDataSource database) : IDambrugIndstillingerRepository
{
    public async Task<int?> GetFodringsarkDageAsync(int dambrugId, CancellationToken cancellationToken = default)
    {
        await using var command = database.CreateCommand("SELECT fodringsark_dage FROM dambrug WHERE id = $1");
        command.Parameters.AddWithValue(dambrugId);
        return await command.ExecuteScalarAsync(cancellationToken) is short dage ? dage : null;
    }

    public async Task<bool> SetFodringsarkDageAsync(int dambrugId, int dage, CancellationToken cancellationToken = default)
    {
        await using var command = database.CreateCommand("UPDATE dambrug SET fodringsark_dage = $2 WHERE id = $1");
        command.Parameters.AddWithValue(dambrugId);
        command.Parameters.AddWithValue((short)dage);
        return await command.ExecuteNonQueryAsync(cancellationToken) == 1;
    }
}
