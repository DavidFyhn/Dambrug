using DataAccess;

namespace Service;

public interface IDammeService
{
    Task<List<DamDto>> GetForDambrugAsync(int dambrugId, CancellationToken cancellationToken = default);

    Task<DamDto> CreateAsync(int dambrugId, UpdateDamRequest request, CancellationToken cancellationToken = default);

    /// <summary>Returns null if the pond does not exist or belongs to another dambrug.</summary>
    Task<DamDto?> UpdateAsync(int dambrugId, int damId, UpdateDamRequest request, CancellationToken cancellationToken = default);
}

public class DammeService(
    IDammeRepository repository,
    IFoderRepository foderRepository,
    IFcrRepository fcrRepository,
    IFoderAnbefalingRepository anbefalingRepository) : IDammeService
{
    // Limits from the database columns: numeric(14,3) for kg and numeric(5,2) for temperature.
    private const decimal MaxKg = 99_999_999_999.999m;
    private const decimal MaxAbsTempC = 999.99m;

    public async Task<List<DamDto>> GetForDambrugAsync(int dambrugId, CancellationToken cancellationToken = default)
    {
        EnsurePositive(dambrugId, nameof(dambrugId));
        var damme = await repository.GetByDambrugAsync(dambrugId, cancellationToken);
        var curve = await LoadCurveAsync(cancellationToken);
        var tabeller = await LoadFoderTabellerAsync(damme, cancellationToken);
        return damme.Select(dam => ToDto(dam, curve, tabeller)).ToList();
    }

    public async Task<DamDto> CreateAsync(int dambrugId, UpdateDamRequest request, CancellationToken cancellationToken = default)
    {
        EnsurePositive(dambrugId, nameof(dambrugId));
        var input = await ValidateAsync(request, cancellationToken);
        var curve = await LoadCurveAsync(cancellationToken);
        var tables = await LoadFoderTabellerAsync(input.FoderId is { } id ? [id] : [], cancellationToken);
        var created = await repository.CreateAsync(dambrugId, input, cancellationToken);
        return ToDto(created, curve, tables);
    }

    public async Task<DamDto?> UpdateAsync(int dambrugId, int damId, UpdateDamRequest request, CancellationToken cancellationToken = default)
    {
        EnsurePositive(dambrugId, nameof(dambrugId));
        EnsurePositive(damId, nameof(damId));
        var input = await ValidateAsync(request, cancellationToken);
        var updated = await repository.UpdateAsync(dambrugId, damId, input, cancellationToken);
        if (updated is null) return null;

        var tabeller = await LoadFoderTabellerAsync([updated], cancellationToken);
        return ToDto(updated, await LoadCurveAsync(cancellationToken), tabeller);
    }

    private async Task<DamUpdate> ValidateAsync(UpdateDamRequest request, CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();
        void Error(string field, string message) => errors[field] = [message];

        var tank = Clean(request.Tank);
        var status = Clean(request.Status);
        if (tank is null) Error("tank", "Tank skal udfyldes.");
        if (status is null) Error("status", "Status skal udfyldes.");

        if (request.FishAmount < 0) Error("fishAmount", "Antal fisk kan ikke være negativt.");

        if (request.BiomassKg < 0) Error("biomassKg", "Biomasse kan ikke være negativ.");
        else if (request.BiomassKg > MaxKg) Error("biomassKg", "Biomasse er for stor.");
        else if (Decimals(request.BiomassKg) > 3) Error("biomassKg", "Biomasse må højst have 3 decimaler.");
        else if (request.FishAmount == 0 && request.BiomassKg != 0) Error("biomassKg", "Biomasse skal være 0, når der ikke er fisk i dammen.");

        if (request.FeedFedKg < 0) Error("feedFedKg", "Fodret mængde kan ikke være negativ.");
        else if (request.FeedFedKg > MaxKg) Error("feedFedKg", "Fodret mængde er for stor.");
        else if (Decimals(request.FeedFedKg) > 3) Error("feedFedKg", "Fodret mængde må højst have 3 decimaler.");

        if (request.TempC is { } temp)
        {
            if (temp is > MaxAbsTempC or < -MaxAbsTempC) Error("tempC", "Temperaturen er uden for det tilladte område.");
            else if (Decimals(temp) > 2) Error("tempC", "Temperaturen må højst have 2 decimaler.");
        }

        if (request.FoderId is { } foderId && !await foderRepository.ExistsAsync(foderId, cancellationToken))
        {
            Error("foderId", "Fodertypen findes ikke.");
        }

        if (errors.Count > 0)
        {
            throw new ValidationException(errors);
        }

        return new DamUpdate(
            tank!,
            status!,
            request.FishAmount,
            request.BiomassKg,
            request.TempC,
            request.FeedFedKg,
            request.FoderId,
            Clean(request.Feeder),
            Clean(request.Pipe));
    }

    private static void EnsurePositive(int id, string name)
    {
        if (id <= 0)
        {
            throw new ArgumentOutOfRangeException(name, "Id must be positive.");
        }
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    // Number of decimals, ignoring trailing zeros (2.500 counts as 1).
    private static int Decimals(decimal value) =>
        (decimal.GetBits(value / 1.000000000000000000000000000000000m)[3] >> 16) & 0xFF;

    /// <summary>Loads the Best Practice FCR curve, or null if the curve table is empty.</summary>
    private async Task<FcrCurve?> LoadCurveAsync(CancellationToken cancellationToken)
    {
        var points = await fcrRepository.GetCurveAsync(cancellationToken);
        return points.Count == 0 ? null : new FcrCurve(points.Select(p => (p.VaegtGr, p.FcrBestPractice)));
    }

    /// <summary>Loads the feeding tables for the feed types the ponds use, keyed by foder id.</summary>
    private Task<Dictionary<int, FoderTabel>> LoadFoderTabellerAsync(IEnumerable<Dam> damme, CancellationToken cancellationToken) =>
        LoadFoderTabellerAsync(damme.Where(d => d.FoderId is not null).Select(d => d.FoderId!.Value).Distinct().ToArray(), cancellationToken);

    private async Task<Dictionary<int, FoderTabel>> LoadFoderTabellerAsync(int[] foderIds, CancellationToken cancellationToken)
    {
        if (foderIds.Length == 0) return new();

        var rows = await anbefalingRepository.GetForFoderAsync(foderIds, cancellationToken);
        return foderIds.ToDictionary(id => id, id => new FoderTabel(rows.Where(r => r.FoderId == id)));
    }

    /// <summary>
    /// Suggested feed per day at 100 % growth: biomass x recommended % from the feed's table at the pond's
    /// fish size and temperature. Expected growth per day = suggested feed / FCR at the current weight.
    /// </summary>
    public static (decimal? Pct, decimal? PilleMm, decimal? FoderKg, decimal? TilvaekstKg, string? Besked) Forslag(
        Dam dam, FcrCurve? curve, IReadOnlyDictionary<int, FoderTabel> tabeller)
    {
        if (dam.FishAmount is not > 0 || dam.AvgWeightGr is not { } weight || dam.BiomassKg is not { } biomass)
        {
            return (null, null, null, null, null);
        }

        if (dam.FoderId is not { } foderId || !tabeller.TryGetValue(foderId, out var tabel))
        {
            return (null, null, null, null, "Vælg en fodertype for at få et foderforslag.");
        }

        if (dam.TempC is not { } temp)
        {
            return (null, null, null, null, "Angiv temperaturen for at få et foderforslag.");
        }

        var opslag = tabel.Opslag(weight, temp);
        if (opslag.Pct is not { } pct)
        {
            return (null, opslag.PilleMm, null, null, opslag.Besked);
        }

        var foderKg = biomass * pct / 100m;
        decimal? tilvaekstKg = curve is null ? null : Math.Round(foderKg / curve.FcrAt(weight), 2, MidpointRounding.AwayFromZero);
        return (Math.Round(pct, 3, MidpointRounding.AwayFromZero), opslag.PilleMm, Math.Round(foderKg, 2, MidpointRounding.AwayFromZero), tilvaekstKg, null);
    }

    private static DamDto ToDto(Dam dam, FcrCurve? curve, IReadOnlyDictionary<int, FoderTabel> tabeller)
    {
        var forslag = Forslag(dam, curve, tabeller);
        return new DamDto(
            dam.Id,
            dam.Tank,
            dam.Status,
            dam.FishAmount,
            dam.AvgWeightGr,
            dam.BiomassKg,
            dam.TempC,
            dam.FeedFedKg,
            dam.FoderId,
            dam.Fodertype,
            dam.Feeder,
            dam.Pipe,
            dam.SidsteUpdateDato,
            curve is not null && dam.AvgWeightGr is { } weight ? Math.Round(curve.FcrAt(weight), 2, MidpointRounding.AwayFromZero) : null,
            forslag.Pct,
            forslag.PilleMm,
            forslag.FoderKg,
            forslag.TilvaekstKg,
            forslag.Besked);
    }
}
