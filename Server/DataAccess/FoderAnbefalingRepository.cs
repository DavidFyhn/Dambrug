using Npgsql;

namespace DataAccess;

/// <summary>
/// One row of a feeding table: recommended feed per day in % of biomass for a feed product,
/// a fish size range [FiskMinGr, FiskMaxGr) and a water temperature.
/// </summary>
public record FoderAnbefaling(
    int FoderId,
    decimal FiskMinGr,
    decimal FiskMaxGr,
    decimal PilleStorrelseMm,
    decimal TemperaturC,
    decimal AnbefalingPct);

public interface IFoderAnbefalingRepository
{
    Task<List<FoderAnbefaling>> GetForFoderAsync(IReadOnlyCollection<int> foderIds, CancellationToken cancellationToken = default);
}

public class FoderAnbefalingRepository(NpgsqlDataSource database) : IFoderAnbefalingRepository
{
    public async Task<List<FoderAnbefaling>> GetForFoderAsync(IReadOnlyCollection<int> foderIds, CancellationToken cancellationToken = default)
    {
        if (foderIds.Count == 0)
        {
            return [];
        }

        await using var command = database.CreateCommand("""
            SELECT foder_id, fisk_min_gr, fisk_max_gr, pille_storrelse_mm, temperatur_c, anbefaling_pct
            FROM foder_anbefaling
            WHERE foder_id = ANY($1)
            ORDER BY foder_id, fisk_min_gr, temperatur_c
            """);
        command.Parameters.AddWithValue(foderIds.ToArray());

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var rows = new List<FoderAnbefaling>();
        while (await reader.ReadAsync(cancellationToken))
        {
            rows.Add(new FoderAnbefaling(
                reader.GetInt32(0),
                reader.GetDecimal(1),
                reader.GetDecimal(2),
                reader.GetDecimal(3),
                reader.GetDecimal(4),
                reader.GetDecimal(5)));
        }

        return rows;
    }
}
