using Npgsql;

namespace DataAccess;

/// <summary>One point on the FCR curve: feed conversion ratio at an average fish weight.</summary>
public record FcrPoint(decimal VaegtGr, decimal FcrOptimering, decimal FcrBestPractice);

public interface IFcrRepository
{
    Task<List<FcrPoint>> GetCurveAsync(CancellationToken cancellationToken = default);
}

public class FcrRepository(NpgsqlDataSource database) : IFcrRepository
{
    public async Task<List<FcrPoint>> GetCurveAsync(CancellationToken cancellationToken = default)
    {
        await using var command = database.CreateCommand(
            "SELECT vaegt_gr, fcr_optimering, fcr_best_practice FROM fcr_kurve ORDER BY vaegt_gr");

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var points = new List<FcrPoint>();
        while (await reader.ReadAsync(cancellationToken))
        {
            points.Add(new FcrPoint(reader.GetDecimal(0), reader.GetDecimal(1), reader.GetDecimal(2)));
        }

        return points;
    }
}
