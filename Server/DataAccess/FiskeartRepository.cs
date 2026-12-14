using Npgsql;

namespace DataAccess;

public record Fiskeart(int Id, string Navn);

public interface IFiskeartRepository
{
    Task<List<Fiskeart>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<Fiskeart?> GetByIdAsync(int id, CancellationToken cancellationToken = default);
}

public class FiskeartRepository(NpgsqlDataSource database) : IFiskeartRepository
{
    public async Task<List<Fiskeart>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        await using var command = database.CreateCommand("SELECT id, navn FROM fiskeart ORDER BY navn");
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var arter = new List<Fiskeart>();
        while (await reader.ReadAsync(cancellationToken))
        {
            arter.Add(new Fiskeart(reader.GetInt32(0), reader.GetString(1)));
        }

        return arter;
    }

    public async Task<Fiskeart?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        await using var command = database.CreateCommand("SELECT id, navn FROM fiskeart WHERE id = $1");
        command.Parameters.AddWithValue(id);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? new Fiskeart(reader.GetInt32(0), reader.GetString(1)) : null;
    }
}
