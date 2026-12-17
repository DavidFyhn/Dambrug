using Npgsql;

namespace DataAccess;

public interface IHaendelseRepository
{
    /// <summary>The pond's history, newest first. Empty if the pond does not belong to the dambrug.</summary>
    Task<List<Haendelse>> GetForDamAsync(int dambrugId, int damId, CancellationToken cancellationToken = default);

    /// <summary>Dead fish registered from fra to til (both included), summed per pond and day, for all the dambrug's ponds.</summary>
    Task<List<DoedeDag>> GetDoedeAsync(int dambrugId, DateOnly fra, DateOnly til, CancellationToken cancellationToken = default);
}

public record DoedeDag(int DamId, DateOnly Dato, int AntalStk, decimal BiomasseKg);

public class HaendelseRepository(NpgsqlDataSource database) : IHaendelseRepository
{
    public async Task<List<DoedeDag>> GetDoedeAsync(int dambrugId, DateOnly fra, DateOnly til, CancellationToken cancellationToken = default)
    {
        await using var command = database.CreateCommand("""
            SELECT h.dam_id, h.dato, sum(h.antal_stk)::int, sum(h.biomasse_kg)
            FROM haendelse h
            JOIN damme d ON d.id = h.dam_id
            WHERE d.dambrug_id = $1 AND h.type = 'doed' AND h.dato BETWEEN $2 AND $3
            GROUP BY h.dam_id, h.dato
            ORDER BY h.dato, h.dam_id
            """);
        command.Parameters.AddWithValue(dambrugId);
        command.Parameters.AddWithValue(fra);
        command.Parameters.AddWithValue(til);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var rows = new List<DoedeDag>();
        while (await reader.ReadAsync(cancellationToken))
        {
            rows.Add(new DoedeDag(reader.GetInt32(0), reader.GetFieldValue<DateOnly>(1), reader.GetInt32(2), reader.GetDecimal(3)));
        }
        return rows;
    }

    public async Task<List<Haendelse>> GetForDamAsync(int dambrugId, int damId, CancellationToken cancellationToken = default)
    {
        await using var command = database.CreateCommand("""
            SELECT h.id, h.dam_id, h.type, h.dato, h.fiskeart_id, a.navn, h.antal_stk, h.biomasse_kg,
                   h.gns_vaegt_gr, h.note, h.oprettet, h.modpart_dam_id, m.tank,
                   h.fra_antal_stk, h.fra_biomasse_kg
            FROM haendelse h
            JOIN damme d ON d.id = h.dam_id
            LEFT JOIN fiskeart a ON a.id = h.fiskeart_id
            LEFT JOIN damme m ON m.id = h.modpart_dam_id
            WHERE h.dam_id = $1 AND d.dambrug_id = $2
            ORDER BY h.dato DESC, h.id DESC
            """);
        command.Parameters.AddWithValue(damId);
        command.Parameters.AddWithValue(dambrugId);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var rows = new List<Haendelse>();
        while (await reader.ReadAsync(cancellationToken))
        {
            rows.Add(new Haendelse(
                reader.GetInt32(0),
                reader.GetInt32(1),
                reader.GetString(2),
                reader.GetFieldValue<DateOnly>(3),
                reader.IsDBNull(4) ? null : reader.GetInt32(4),
                reader.IsDBNull(5) ? null : reader.GetString(5),
                reader.GetInt32(6),
                reader.GetDecimal(7),
                reader.IsDBNull(8) ? null : reader.GetDecimal(8),
                reader.IsDBNull(9) ? null : reader.GetString(9),
                reader.GetFieldValue<DateTimeOffset>(10),
                reader.IsDBNull(11) ? null : reader.GetInt32(11),
                reader.IsDBNull(12) ? null : reader.GetString(12),
                reader.IsDBNull(13) ? null : reader.GetInt32(13),
                reader.IsDBNull(14) ? null : reader.GetDecimal(14)));
        }

        return rows;
    }
}
