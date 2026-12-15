using System.Globalization;
using DataAccess;

namespace Service;

/// <summary>One day of a pond on the feeding sheet: expected biomass and weight that morning, and the feed for the day.</summary>
public record FodringsarkDag(DateOnly Dato, decimal BiomasseKg, decimal GnsVaegtGr, decimal FoderKg, decimal? PilleMm);

/// <summary>
/// One pond on the feeding sheet. BiomasseKg and GnsVaegtGr are the pond's numbers now, also when no feed
/// can be worked out. PilleMm is the pellet size for the fish now, when the feeding table knows it (also when
/// the temperature is outside the table); null if the fish are outside the table's sizes or there is no feed. Dage has a row per day the feed could be worked out; if it stops early, or is empty,
/// Besked says why (no feed type, no temperature, or the fish are outside the feeding table).
/// </summary>
public record FodringsarkDam(
    int DamId,
    string? Tank,
    string? Fodertype,
    decimal? TempC,
    int AntalStk,
    decimal BiomasseKg,
    decimal? GnsVaegtGr,
    decimal? PilleMm,
    List<FodringsarkDag> Dage,
    string? Besked);

/// <summary>
/// The feeding sheet for a dambrug: Dage days from Fra, for every pond. Empty ponds are included with
/// AntalStk 0 and no days, so the printed sheet has a line for each pond.
/// </summary>
public record FodringsarkDto(DateOnly Fra, DateOnly Til, int Dage, List<FodringsarkDam> Damme);

public record FodringsarkDageRequest(int? Dage);

public interface IFodringsarkService
{
    /// <summary>
    /// The feeding sheet from today, for as many days as the dambrug's setting says.
    /// It is worked out from the ponds' current numbers, so it follows every weighing, correction and removal.
    /// Returns null if the dambrug does not exist.
    /// </summary>
    Task<FodringsarkDto?> GetAsync(int dambrugId, CancellationToken cancellationToken = default);

    /// <summary>Sets how often a new feeding sheet is made (1-31 days). Returns false if the dambrug does not exist.</summary>
    Task<bool> SetDageAsync(int dambrugId, FodringsarkDageRequest request, CancellationToken cancellationToken = default);
}

public class FodringsarkService(
    IDammeRepository dammeRepository,
    IDambrugIndstillingerRepository indstillinger,
    IFcrRepository fcrRepository,
    IFoderAnbefalingRepository anbefalingRepository,
    TimeProvider timeProvider) : IFodringsarkService
{
    public const int MinDage = 1;
    public const int MaxDage = 31;

    private static readonly CultureInfo Dansk = CultureInfo.GetCultureInfo("da-DK");

    public async Task<FodringsarkDto?> GetAsync(int dambrugId, CancellationToken cancellationToken = default)
    {
        if (dambrugId <= 0) throw new ArgumentOutOfRangeException(nameof(dambrugId), "Id must be positive.");

        if (await indstillinger.GetFodringsarkDageAsync(dambrugId, cancellationToken) is not { } dage) return null;

        var damme = await dammeRepository.GetByDambrugAsync(dambrugId, cancellationToken);
        var curve = await FoderGrundlag.LoadCurveAsync(fcrRepository, cancellationToken);
        var tabeller = await FoderGrundlag.LoadTabellerAsync(anbefalingRepository, damme, cancellationToken);

        var fra = DateOnly.FromDateTime(timeProvider.GetLocalNow().DateTime);
        return new FodringsarkDto(fra, fra.AddDays(dage - 1), dage,
            damme.Select(d => Fremskriv(d, curve, tabeller, fra, dage)).ToList());
    }

    public async Task<bool> SetDageAsync(int dambrugId, FodringsarkDageRequest request, CancellationToken cancellationToken = default)
    {
        if (dambrugId <= 0) throw new ArgumentOutOfRangeException(nameof(dambrugId), "Id must be positive.");

        if (request.Dage is not { } dage || dage < MinDage || dage > MaxDage)
        {
            throw new ValidationException(new Dictionary<string, string[]>
            {
                ["dage"] = [$"Vælg mellem {MinDage} og {MaxDage} dage."],
            });
        }

        return await indstillinger.SetFodringsarkDageAsync(dambrugId, dage, cancellationToken);
    }

    /// <summary>
    /// Works out the pond day by day at 100 % growth, as the feed suggestion does for one day:
    /// feed = biomass × the table's % at that day's weight and the pond's temperature;
    /// growth = feed ÷ FCR at that weight; the next day starts with biomass + growth.
    /// The fish count is kept as it is (no expected deaths). Without an FCR curve no growth is added.
    /// </summary>
    public static FodringsarkDam Fremskriv(Dam dam, FcrCurve? curve, IReadOnlyDictionary<int, FoderTabel> tabeller,
        DateOnly fra, int dage)
    {
        var antal = dam.FishAmount ?? 0;
        var dagListe = new List<FodringsarkDag>();
        decimal? pilleNu = null;
        FodringsarkDam Svar(string? besked) => new(dam.Id, dam.Tank, dam.Fodertype, dam.TempC, antal,
            dam.BiomassKg ?? 0, dam.AvgWeightGr is { } g ? Rund(g, 1) : null, pilleNu, dagListe, besked);

        // An empty pond gets a line without days and without a message.
        if (antal <= 0 || dam.BiomassKg is not > 0)
            return Svar(null);
        if (dam.FoderId is not { } foderId || !tabeller.TryGetValue(foderId, out var tabel))
            return Svar("Vælg en fodertype for at få et fodringsark.");
        if (dam.TempC is not { } temp)
            return Svar("Angiv temperaturen for at få et fodringsark.");

        var biomasse = dam.BiomassKg.Value;
        for (var i = 0; i < dage; i++)
        {
            var dato = fra.AddDays(i);
            var vaegt = biomasse * 1000 / antal;
            var opslag = tabel.Opslag(vaegt, temp);
            if (i == 0) pilleNu = opslag.PilleMm;
            if (opslag.Pct is not { } pct)
            {
                return Svar(i == 0 ? opslag.Besked : string.Create(Dansk, $"Fra {dato:d. MMMM}: {opslag.Besked}"));
            }

            var foder = biomasse * pct / 100m;
            dagListe.Add(new FodringsarkDag(dato, Rund(biomasse, 2), Rund(vaegt, 1), Rund(foder, 2), opslag.PilleMm));
            if (curve is not null)
            {
                biomasse += foder / curve.FcrAt(vaegt);
            }
        }

        return Svar(curve is null ? "Der er ingen FCR-kurve, så tilvæksten er ikke regnet med." : null);
    }

    private static decimal Rund(decimal value, int decimals) => Math.Round(value, decimals, MidpointRounding.AwayFromZero);
}
