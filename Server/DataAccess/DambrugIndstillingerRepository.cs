using Npgsql;

namespace DataAccess;

/// <summary>
/// Settings stored on the dambrug: how many days a feeding sheet covers, the last day whose feeding
/// has been registered (null: none yet), and how many times a day the ponds are fed.
/// </summary>
public record DambrugIndstillinger(int FodringsarkDage, DateOnly? FodretTil, int FodringerPrDag = 1);

/// <summary>Settings stored on the dambrug itself.</summary>
public interface IDambrugIndstillingerRepository
{
    /// <summary>The dambrug's settings. Null if the dambrug does not exist.</summary>
    Task<DambrugIndstillinger?> GetAsync(int dambrugId, CancellationToken cancellationToken = default);

    /// <summary>Saves how often a new feeding sheet is made. Returns false if the dambrug does not exist.</summary>
    Task<bool> SetFodringsarkDageAsync(int dambrugId, int dage, CancellationToken cancellationToken = default);

    /// <summary>Saves how many times a day the ponds are fed. Returns false if the dambrug does not exist.</summary>
    Task<bool> SetFodringerPrDagAsync(int dambrugId, int fodringer, CancellationToken cancellationToken = default);
}

public class DambrugIndstillingerRepository(NpgsqlDataSource database) : IDambrugIndstillingerRepository
{
    public async Task<DambrugIndstillinger?> GetAsync(int dambrugId, CancellationToken cancellationToken = default)
    {
        await using var command = database.CreateCommand("SELECT fodringsark_dage, fodret_til, fodringer_pr_dag FROM dambrug WHERE id = $1");
        command.Parameters.AddWithValue(dambrugId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken)) return null;
        return new DambrugIndstillinger(reader.GetInt16(0), reader.IsDBNull(1) ? null : reader.GetFieldValue<DateOnly>(1),
            reader.GetInt16(2));
    }

    public async Task<bool> SetFodringsarkDageAsync(int dambrugId, int dage, CancellationToken cancellationToken = default)
    {
        await using var command = database.CreateCommand("UPDATE dambrug SET fodringsark_dage = $2 WHERE id = $1");
        command.Parameters.AddWithValue(dambrugId);
        command.Parameters.AddWithValue((short)dage);
        return await command.ExecuteNonQueryAsync(cancellationToken) == 1;
    }

    public async Task<bool> SetFodringerPrDagAsync(int dambrugId, int fodringer, CancellationToken cancellationToken = default)
    {
        await using var command = database.CreateCommand("UPDATE dambrug SET fodringer_pr_dag = $2 WHERE id = $1");
        command.Parameters.AddWithValue(dambrugId);
        command.Parameters.AddWithValue((short)fodringer);
        return await command.ExecuteNonQueryAsync(cancellationToken) == 1;
    }
}
