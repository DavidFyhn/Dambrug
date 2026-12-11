using Npgsql;

namespace DataAccess;

public interface IFoderRepository
{
    Task<List<Foder>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<bool> ExistsAsync(int id, CancellationToken cancellationToken = default);
}

public class FoderRepository(NpgsqlDataSource database) : IFoderRepository
{
    public async Task<List<Foder>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        await using var command = database.CreateCommand(
            "SELECT id, fodertype, foderkoefficient, pille_storrelse_mm FROM foder ORDER BY fodertype, id");

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var foder = new List<Foder>();
        while (await reader.ReadAsync(cancellationToken))
        {
            foder.Add(new Foder(
                reader.GetInt32(0),
                reader.GetString(1),
                reader.IsDBNull(2) ? null : reader.GetDecimal(2),
                reader.IsDBNull(3) ? null : reader.GetDecimal(3)));
        }

        return foder;
    }

    public async Task<bool> ExistsAsync(int id, CancellationToken cancellationToken = default)
    {
        await using var command = database.CreateCommand("SELECT EXISTS (SELECT 1 FROM foder WHERE id = $1)");
        command.Parameters.AddWithValue(id);
        return (bool)(await command.ExecuteScalarAsync(cancellationToken))!;
    }
}
