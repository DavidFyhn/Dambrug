using DataAccess;

namespace Service;

public interface IDammeService
{
    Task<List<DamDto>> GetForDambrugAsync(int dambrugId, CancellationToken cancellationToken = default);

    /// <summary>Returns null if the pond does not exist or belongs to another dambrug.</summary>
    Task<DamDto?> UpdateAsync(int dambrugId, int damId, UpdateDamRequest request, CancellationToken cancellationToken = default);
}

public class DammeService(IDammeRepository repository, IFoderRepository foderRepository, IFcrRepository fcrRepository)
    : IDammeService
{
    // Limits from the database columns: numeric(14,3) for kg and numeric(5,2) for temperature.
    private const decimal MaxKg = 99_999_999_999.999m;
    private const decimal MaxAbsTempC = 999.99m;
    private const decimal MaxWeightGr = 999_999.99m;

    public async Task<List<DamDto>> GetForDambrugAsync(int dambrugId, CancellationToken cancellationToken = default)
    {
        EnsurePositive(dambrugId, nameof(dambrugId));
        var damme = await repository.GetByDambrugAsync(dambrugId, cancellationToken);
        var curve = await LoadCurveAsync(cancellationToken);
        return damme.Select(dam => ToDto(dam, curve)).ToList();
    }

    public async Task<DamDto?> UpdateAsync(int dambrugId, int damId, UpdateDamRequest request, CancellationToken cancellationToken = default)
    {
        EnsurePositive(dambrugId, nameof(dambrugId));
        EnsurePositive(damId, nameof(damId));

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
            if (Math.Abs(temp) > MaxAbsTempC) Error("tempC", "Temperaturen er uden for det tilladte område.");
            else if (Decimals(temp) > 2) Error("tempC", "Temperaturen må højst have 2 decimaler.");
        }

        if (request.MaalVaegtGr is { } maal)
        {
            if (maal <= 0) Error("maalVaegtGr", "Målvægten skal være større end 0.");
            else if (maal > MaxWeightGr) Error("maalVaegtGr", "Målvægten er for stor.");
            else if (Decimals(maal) > 2) Error("maalVaegtGr", "Målvægten må højst have 2 decimaler.");
        }

        if (request.FoderId is { } foderId && !await foderRepository.ExistsAsync(foderId, cancellationToken))
        {
            Error("foderId", "Fodertypen findes ikke.");
        }

        if (errors.Count > 0)
        {
            throw new ValidationException(errors);
        }

        var updated = await repository.UpdateAsync(dambrugId, damId, new DamUpdate(
            tank!,
            status!,
            request.FishAmount,
            request.BiomassKg,
            request.TempC,
            request.FeedFedKg,
            request.MaalVaegtGr,
            request.FoderId,
            Clean(request.Feeder),
            Clean(request.Pipe)), cancellationToken);

        return updated is null ? null : ToDto(updated, await LoadCurveAsync(cancellationToken));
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

    /// <summary>
    /// Feed in kg to grow every fish in the pond from its current average weight to the target weight.
    /// Null when the pond has no fish, no average weight or no target; 0 when the target is already reached.
    /// </summary>
    public static decimal? FoderForslagKg(Dam dam, FcrCurve? curve)
    {
        if (curve is null || dam.FishAmount is not > 0 || dam.AvgWeightGr is not { } current || dam.MaalVaegtGr is not { } target)
        {
            return null;
        }

        return Math.Round(curve.FeedPerFishGr(current, target) * dam.FishAmount.Value / 1000m, 3);
    }

    private static DamDto ToDto(Dam dam, FcrCurve? curve) => new(
        dam.Id,
        dam.Tank,
        dam.Status,
        dam.FishAmount,
        dam.AvgWeightGr,
        dam.MaalVaegtGr,
        dam.BiomassKg,
        dam.TempC,
        dam.FeedFedKg,
        dam.FoderId,
        dam.Fodertype,
        dam.Feeder,
        dam.Pipe,
        dam.SidsteUpdateDato,
        curve is not null && dam.AvgWeightGr is { } weight ? Math.Round(curve.FcrAt(weight), 2) : null,
        FoderForslagKg(dam, curve));
}
