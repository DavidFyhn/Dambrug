using Npgsql;
using NpgsqlTypes;

namespace DataAccess;

/// <summary>
/// One pond on one registered day: what it was fed, what the sheet suggested, the growth that adds,
/// and the dead fish taken out (0 if none). PilleMm is the pellet size the sheet gave for the day.
/// </summary>
public record DamFodring(
    int DamId,
    decimal FoderKg,
    decimal? ForeslaaetKg,
    decimal TilvaekstKg,
    int DoedeStk,
    decimal DoedeKg,
    string? Note,
    decimal? PilleMm = null);

/// <summary>
/// One pond on a registered day, as its feeding sheet was: the pond's numbers that morning (before the day's
/// deaths and growth), what the sheet said and what was fed.
/// </summary>
public record FodringSeddelRaekke(
    int DamId,
    string? Tank,
    string? Fodertype,
    decimal? TempC,
    int AntalStk,
    decimal BiomasseKg,
    decimal? PilleMm,
    decimal? ForeslaaetKg,
    decimal FoderKg,
    string? Note = null);

/// <summary>One pond's registered day, for its history.</summary>
public record FodringRaekke(
    DateOnly Dato,
    string? Fodertype,
    decimal FoderKg,
    decimal? ForeslaaetKg,
    decimal TilvaekstKg,
    int DoedeStk,
    decimal DoedeKg,
    string? Note = null);

public enum FortrydResultat
{
    Fortrudt,
    /// <summary>The dambrug does not exist.</summary>
    IkkeFundet,
    /// <summary>The day is not the last registered day.</summary>
    IkkeSidsteDag,
    /// <summary>Something else has happened to the ponds since, so taking the day back would give wrong numbers.</summary>
    AendretSiden,
}

public interface IFodringRepository
{
    /// <summary>
    /// Registers one day for the dambrug, in one transaction: each pond loses its dead fish and gains its growth,
    /// deaths are recorded in the history, the feeding is saved, and the dambrug's fodret_til becomes the day.
    /// Returns false, and changes nothing, if the dambrug does not exist, its fodret_til is no longer
    /// forventetFodretTil (someone registered meanwhile), or a pond no longer has the fish.
    /// </summary>
    Task<bool> RegistrerDagAsync(int dambrugId, DateOnly dato, DateOnly? forventetFodretTil, IReadOnlyList<DamFodring> damme,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Takes back the dambrug's last registered day, in one transaction: each pond gets its dead fish back and loses
    /// the growth and feed, the day's death records and feedings are deleted, and fodret_til goes back a day
    /// (or to null if it was the first). Refused if any history row has been made for the dambrug's ponds since.
    /// </summary>
    Task<FortrydResultat> FortrydDagAsync(int dambrugId, DateOnly dato, CancellationToken cancellationToken = default);

    /// <summary>The pond's registered days, newest first. Empty if the pond does not belong to the dambrug.</summary>
    Task<List<FodringRaekke>> GetForDamAsync(int dambrugId, int damId, CancellationToken cancellationToken = default);

    /// <summary>Every pond's registered row for the day, by tank. Empty if the day is not registered.</summary>
    Task<List<FodringSeddelRaekke>> GetDagAsync(int dambrugId, DateOnly dato, CancellationToken cancellationToken = default);

    /// <summary>The first registered day for the dambrug, or null if none.</summary>
    Task<DateOnly?> GetFoersteDagAsync(int dambrugId, CancellationToken cancellationToken = default);
}

public class FodringRepository(NpgsqlDataSource database) : IFodringRepository
{
    public async Task<bool> RegistrerDagAsync(int dambrugId, DateOnly dato, DateOnly? forventetFodretTil,
        IReadOnlyList<DamFodring> damme, CancellationToken cancellationToken = default)
    {
        await using var connection = await database.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        // Lock the dambrug so two people cannot register the same day.
        await using (var select = new NpgsqlCommand("SELECT fodret_til FROM dambrug WHERE id = $1 FOR UPDATE", connection, transaction))
        {
            select.Parameters.AddWithValue(dambrugId);
            await using var reader = await select.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken)) return false;
            DateOnly? fodretTil = reader.IsDBNull(0) ? null : reader.GetFieldValue<DateOnly>(0);
            if (fodretTil != forventetFodretTil) return false;
        }

        foreach (var dam in damme)
        {
            // If every fish died the biomass becomes 0; otherwise it must stay above 0.
            // The morning's numbers (before the update) are kept on the fodring row.
            int? foderId;
            int antalFoer;
            decimal biomasseFoer;
            decimal? tempC;
            await using (var update = new NpgsqlCommand("""
                UPDATE damme d
                SET fish_amount = d.fish_amount - $3,
                    biomass_kg = CASE WHEN d.fish_amount = $3 THEN 0 ELSE d.biomass_kg - $4 + $5 END,
                    feed_fed_kg = COALESCE(d.feed_fed_kg, 0) + $6
                FROM (SELECT id, fish_amount, biomass_kg FROM damme WHERE id = $1 FOR UPDATE) foer
                WHERE d.id = foer.id AND d.dambrug_id = $2 AND d.fish_amount >= $3
                  AND (d.fish_amount = $3 OR d.biomass_kg - $4 + $5 > 0)
                RETURNING d.foder_id, foer.fish_amount, foer.biomass_kg, d.temp_c
                """, connection, transaction))
            {
                update.Parameters.AddWithValue(dam.DamId);
                update.Parameters.AddWithValue(dambrugId);
                update.Parameters.AddWithValue(dam.DoedeStk);
                update.Parameters.AddWithValue(dam.DoedeKg);
                update.Parameters.AddWithValue(dam.TilvaekstKg);
                update.Parameters.AddWithValue(dam.FoderKg);
                await using var reader = await update.ExecuteReaderAsync(cancellationToken);
                if (!await reader.ReadAsync(cancellationToken)) return false;
                foderId = reader.IsDBNull(0) ? null : reader.GetInt32(0);
                antalFoer = reader.GetInt32(1);
                biomasseFoer = reader.GetDecimal(2);
                tempC = reader.IsDBNull(3) ? null : reader.GetDecimal(3);
            }

            int? haendelseId = null;
            if (dam.DoedeStk > 0)
            {
                await using var doed = new NpgsqlCommand("""
                    INSERT INTO haendelse (dam_id, type, dato, fiskeart_id, antal_stk, biomasse_kg, note)
                    VALUES ($1, $2, $3, (SELECT fiskeart_id FROM damme WHERE id = $1), $4, $5, $6)
                    RETURNING id
                    """, connection, transaction);
                doed.Parameters.AddWithValue(dam.DamId);
                doed.Parameters.AddWithValue(HaendelseType.Doed);
                doed.Parameters.AddWithValue(dato);
                doed.Parameters.AddWithValue(dam.DoedeStk);
                doed.Parameters.AddWithValue(dam.DoedeKg);
                doed.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Text, Value = (object?)dam.Note ?? DBNull.Value });
                haendelseId = (int?)await doed.ExecuteScalarAsync(cancellationToken);
            }

            await using var fodring = new NpgsqlCommand("""
                INSERT INTO fodring (dam_id, dato, foder_id, foder_kg, foreslaaet_kg, tilvaekst_kg, doede_stk, doede_kg, haendelse_id,
                                     antal_stk, biomasse_kg, temp_c, pille_mm, note)
                VALUES ($1, $2, $3, $4, $5, $6, $7, $8, $9, $10, $11, $12, $13, $14)
                """, connection, transaction);
            fodring.Parameters.AddWithValue(dam.DamId);
            fodring.Parameters.AddWithValue(dato);
            fodring.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Integer, Value = (object?)foderId ?? DBNull.Value });
            fodring.Parameters.AddWithValue(dam.FoderKg);
            fodring.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Numeric, Value = (object?)dam.ForeslaaetKg ?? DBNull.Value });
            fodring.Parameters.AddWithValue(dam.TilvaekstKg);
            fodring.Parameters.AddWithValue(dam.DoedeStk);
            fodring.Parameters.AddWithValue(dam.DoedeKg);
            fodring.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Integer, Value = (object?)haendelseId ?? DBNull.Value });
            fodring.Parameters.AddWithValue(antalFoer);
            fodring.Parameters.AddWithValue(biomasseFoer);
            fodring.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Numeric, Value = (object?)tempC ?? DBNull.Value });
            fodring.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Numeric, Value = (object?)dam.PilleMm ?? DBNull.Value });
            fodring.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Text, Value = (object?)dam.Note ?? DBNull.Value });
            await fodring.ExecuteNonQueryAsync(cancellationToken);
        }

        await using (var marker = new NpgsqlCommand("UPDATE dambrug SET fodret_til = $2 WHERE id = $1", connection, transaction))
        {
            marker.Parameters.AddWithValue(dambrugId);
            marker.Parameters.AddWithValue(dato);
            await marker.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task<FortrydResultat> FortrydDagAsync(int dambrugId, DateOnly dato, CancellationToken cancellationToken = default)
    {
        await using var connection = await database.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        // A command with $1 = dambrug id and $2 = the day.
        NpgsqlCommand Command(string sql)
        {
            var command = new NpgsqlCommand(sql, connection, transaction);
            command.Parameters.AddWithValue(dambrugId);
            command.Parameters.AddWithValue(dato);
            return command;
        }

        await using (var select = new NpgsqlCommand("SELECT fodret_til FROM dambrug WHERE id = $1 FOR UPDATE", connection, transaction))
        {
            select.Parameters.AddWithValue(dambrugId);
            await using var reader = await select.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken)) return FortrydResultat.IkkeFundet;
            if (reader.IsDBNull(0) || reader.GetFieldValue<DateOnly>(0) != dato) return FortrydResultat.IkkeSidsteDag;
        }

        // Rows made in the same transaction as the day share its timestamp, so only later rows count.
        await using (var later = Command("""
            SELECT EXISTS (
                SELECT 1 FROM haendelse h
                JOIN damme d ON d.id = h.dam_id
                WHERE d.dambrug_id = $1
                  AND h.oprettet > (SELECT min(f.oprettet) FROM fodring f JOIN damme fd ON fd.id = f.dam_id
                                    WHERE fd.dambrug_id = $1 AND f.dato = $2))
            """))
        {
            if (await later.ExecuteScalarAsync(cancellationToken) is true) return FortrydResultat.AendretSiden;
        }

        await using (var update = Command("""
            UPDATE damme d
            SET fish_amount = d.fish_amount + f.doede_stk,
                biomass_kg = d.biomass_kg - f.tilvaekst_kg + f.doede_kg,
                feed_fed_kg = GREATEST(COALESCE(d.feed_fed_kg, 0) - f.foder_kg, 0)
            FROM fodring f
            WHERE f.dam_id = d.id AND d.dambrug_id = $1 AND f.dato = $2
            """))
        {
            await update.ExecuteNonQueryAsync(cancellationToken);
        }

        await using (var deaths = Command("""
            DELETE FROM haendelse
            WHERE id IN (SELECT f.haendelse_id FROM fodring f JOIN damme d ON d.id = f.dam_id
                         WHERE d.dambrug_id = $1 AND f.dato = $2 AND f.haendelse_id IS NOT NULL)
            """))
        {
            await deaths.ExecuteNonQueryAsync(cancellationToken);
        }

        await using (var feedings = Command("DELETE FROM fodring f USING damme d WHERE d.id = f.dam_id AND d.dambrug_id = $1 AND f.dato = $2"))
        {
            await feedings.ExecuteNonQueryAsync(cancellationToken);
        }

        // Back a day, or to "not started" if no earlier day was registered.
        await using (var marker = Command("""
            UPDATE dambrug
            SET fodret_til = CASE WHEN EXISTS (SELECT 1 FROM fodring f JOIN damme d ON d.id = f.dam_id
                                               WHERE d.dambrug_id = $1 AND f.dato < $2)
                                  THEN $2::date - 1 END
            WHERE id = $1
            """))
        {
            await marker.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return FortrydResultat.Fortrudt;
    }

    public async Task<List<FodringRaekke>> GetForDamAsync(int dambrugId, int damId, CancellationToken cancellationToken = default)
    {
        await using var command = database.CreateCommand("""
            SELECT f.dato, fo.fodertype, f.foder_kg, f.foreslaaet_kg, f.tilvaekst_kg, f.doede_stk, f.doede_kg, f.note
            FROM fodring f
            JOIN damme d ON d.id = f.dam_id
            LEFT JOIN foder fo ON fo.id = f.foder_id
            WHERE f.dam_id = $1 AND d.dambrug_id = $2
            ORDER BY f.dato DESC
            """);
        command.Parameters.AddWithValue(damId);
        command.Parameters.AddWithValue(dambrugId);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var rows = new List<FodringRaekke>();
        while (await reader.ReadAsync(cancellationToken))
        {
            rows.Add(new FodringRaekke(
                reader.GetFieldValue<DateOnly>(0),
                reader.IsDBNull(1) ? null : reader.GetString(1),
                reader.GetDecimal(2),
                reader.IsDBNull(3) ? null : reader.GetDecimal(3),
                reader.GetDecimal(4),
                reader.GetInt32(5),
                reader.GetDecimal(6),
                reader.IsDBNull(7) ? null : reader.GetString(7)));
        }
        return rows;
    }

    public async Task<List<FodringSeddelRaekke>> GetDagAsync(int dambrugId, DateOnly dato, CancellationToken cancellationToken = default)
    {
        await using var command = database.CreateCommand("""
            SELECT f.dam_id, d.tank, fo.fodertype, f.temp_c, f.antal_stk, f.biomasse_kg, f.pille_mm, f.foreslaaet_kg, f.foder_kg, f.note
            FROM fodring f
            JOIN damme d ON d.id = f.dam_id
            LEFT JOIN foder fo ON fo.id = f.foder_id
            WHERE d.dambrug_id = $1 AND f.dato = $2
            ORDER BY d.tank, d.id
            """);
        command.Parameters.AddWithValue(dambrugId);
        command.Parameters.AddWithValue(dato);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var rows = new List<FodringSeddelRaekke>();
        while (await reader.ReadAsync(cancellationToken))
        {
            rows.Add(new FodringSeddelRaekke(
                reader.GetInt32(0),
                reader.IsDBNull(1) ? null : reader.GetString(1),
                reader.IsDBNull(2) ? null : reader.GetString(2),
                reader.IsDBNull(3) ? null : reader.GetDecimal(3),
                reader.GetInt32(4),
                reader.GetDecimal(5),
                reader.IsDBNull(6) ? null : reader.GetDecimal(6),
                reader.IsDBNull(7) ? null : reader.GetDecimal(7),
                reader.GetDecimal(8),
                reader.IsDBNull(9) ? null : reader.GetString(9)));
        }
        return rows;
    }

    public async Task<DateOnly?> GetFoersteDagAsync(int dambrugId, CancellationToken cancellationToken = default)
    {
        await using var command = database.CreateCommand("""
            SELECT min(f.dato) FROM fodring f JOIN damme d ON d.id = f.dam_id WHERE d.dambrug_id = $1
            """);
        command.Parameters.AddWithValue(dambrugId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        await reader.ReadAsync(cancellationToken);
        return reader.IsDBNull(0) ? null : reader.GetFieldValue<DateOnly>(0);
    }
}
