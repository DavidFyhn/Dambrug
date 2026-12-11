using DataAccess;

namespace Service;

/// <summary>Result of a feeding table lookup. Either Pct and PilleMm are set, or Besked says why not.</summary>
public record FoderOpslag(decimal? Pct, decimal? PilleMm, string? Besked);

/// <summary>
/// The feeding table for one feed product at 100 % growth: recommended feed per day in % of biomass,
/// by fish size range and water temperature.
/// </summary>
public class FoderTabel
{
    private readonly FoderAnbefaling[] rows;

    public FoderTabel(IEnumerable<FoderAnbefaling> rows)
    {
        this.rows = rows.OrderBy(r => r.FiskMinGr).ThenBy(r => r.TemperaturC).ToArray();
    }

    public FoderOpslag Opslag(decimal weightGr, decimal tempC)
    {
        if (rows.Length == 0)
        {
            return new(null, null, "Der er ingen fodertabel for denne fodertype.");
        }

        // A size range includes its minimum but not its maximum (60 g belongs to 60-80 g),
        // except the largest range, which also includes its maximum.
        var minGr = rows[0].FiskMinGr;
        var maxGr = rows.Max(r => r.FiskMaxGr);
        var range = rows
            .Where(r => r.FiskMinGr <= weightGr && (weightGr < r.FiskMaxGr || (weightGr == maxGr && r.FiskMaxGr == maxGr)))
            .OrderBy(r => r.TemperaturC)
            .ToArray();

        if (range.Length == 0)
        {
            return new(null, null, $"Fiskene ({weightGr:0.#} g) passer ikke til foderet ({minGr:0.##}-{maxGr:0.##} g).");
        }

        var pille = range[0].PilleStorrelseMm;
        var coldest = range[0];
        var warmest = range[^1];
        if (tempC < coldest.TemperaturC || tempC > warmest.TemperaturC)
        {
            return new(null, pille, $"Temperaturen ({tempC:0.#} °C) er uden for fodertabellen ({coldest.TemperaturC:0.#}-{warmest.TemperaturC:0.#} °C).");
        }

        var upper = Array.FindIndex(range, r => r.TemperaturC >= tempC);
        if (range[upper].TemperaturC == tempC)
        {
            return new(range[upper].AnbefalingPct, pille, null);
        }

        // Between two table temperatures: interpolate linearly.
        var (t0, p0) = (range[upper - 1].TemperaturC, range[upper - 1].AnbefalingPct);
        var (t1, p1) = (range[upper].TemperaturC, range[upper].AnbefalingPct);
        return new(p0 + (p1 - p0) * (tempC - t0) / (t1 - t0), pille, null);
    }
}
