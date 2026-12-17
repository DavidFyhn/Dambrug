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
/// <param name="FodringerPrDag">How many times a day the ponds are fed; the printed sheet shows the feed per feeding.</param>
public record FodringsarkDto(DateOnly Fra, DateOnly Til, int Dage, List<FodringsarkDam> Damme, int FodringerPrDag,
    List<FodringsarkDoede> Doede);

/// <summary>Dead fish already registered in a pond on one of the sheet's days (e.g. with "Fjern fisk").</summary>
public record FodringsarkDoede(int DamId, DateOnly Dato, int AntalStk, decimal BiomasseKg);

public record FodringerPrDagRequest(int? Fodringer);

public record FodringsarkDageRequest(int? Dage);

public interface IFodringsarkService
{
    /// <summary>
    /// The feeding sheet from today (or tomorrow, if today's feeding is registered), for as many days as the
    /// dambrug's setting says. The ponds' numbers are as of the last registered day; days not registered yet
    /// are carried forward as the sheet said. So it follows every registration, weighing, correction and removal.
    /// Returns null if the dambrug does not exist.
    /// </summary>
    Task<FodringsarkDto?> GetAsync(int dambrugId, CancellationToken cancellationToken = default);

    /// <summary>Sets how often a new feeding sheet is made (1-31 days). Returns false if the dambrug does not exist.</summary>
    Task<bool> SetDageAsync(int dambrugId, FodringsarkDageRequest request, CancellationToken cancellationToken = default);

    /// <summary>Sets how many times a day the ponds are fed (1-12). Returns false if the dambrug does not exist.</summary>
    Task<bool> SetFodringerPrDagAsync(int dambrugId, FodringerPrDagRequest request, CancellationToken cancellationToken = default);
}

public class FodringsarkService(
    IDammeRepository dammeRepository,
    IDambrugIndstillingerRepository indstillinger,
    IFcrRepository fcrRepository,
    IFoderAnbefalingRepository anbefalingRepository,
    IHaendelseRepository haendelser,
    TimeProvider timeProvider) : IFodringsarkService
{
    public const int MinDage = 1;
    public const int MaxDage = 31;
    public const int MaxFodringerPrDag = 12;

    private static readonly CultureInfo Dansk = CultureInfo.GetCultureInfo("da-DK");

    public async Task<FodringsarkDto?> GetAsync(int dambrugId, CancellationToken cancellationToken = default)
    {
        if (dambrugId <= 0) throw new ArgumentOutOfRangeException(nameof(dambrugId), "Id must be positive.");

        if (await indstillinger.GetAsync(dambrugId, cancellationToken) is not { } settings) return null;
        var dage = settings.FodringsarkDage;

        // The ponds' numbers are as of the last registered day. Start from the first day not registered,
        // carry unregistered days before today forward as the sheet said, and show from today.
        var idag = DateOnly.FromDateTime(timeProvider.GetLocalNow().DateTime);
        var naeste = FoersteIkkeRegistrerede(settings.FodretTil, idag);
        var start = naeste > idag ? naeste : idag;

        var damme = await dammeRepository.GetByDambrugAsync(dambrugId, cancellationToken);
        var curve = await FoderGrundlag.LoadCurveAsync(fcrRepository, cancellationToken);
        var tabeller = await FoderGrundlag.LoadTabellerAsync(anbefalingRepository, damme, cancellationToken);

        var til = start.AddDays(dage - 1);
        var doede = (await haendelser.GetDoedeAsync(dambrugId, start, til, cancellationToken))
            .Select(d => new FodringsarkDoede(d.DamId, d.Dato, d.AntalStk, d.BiomasseKg))
            .ToList();

        var foran = start.DayNumber - naeste.DayNumber;
        return new FodringsarkDto(start, til, dage,
            damme.Select(d => Udsnit(Fremskriv(d, curve, tabeller, naeste, foran + dage), start)).ToList(),
            settings.FodringerPrDag, doede);
    }

    /// <summary>The first day whose feeding is not registered: the day after the last registered, or today if none.</summary>
    public static DateOnly FoersteIkkeRegistrerede(DateOnly? fodretTil, DateOnly idag) => fodretTil?.AddDays(1) ?? idag;

    /// <summary>
    /// The pond from the given date on. If the days before it could be worked out but none from it on
    /// (the fish grew out of the feeding table), kilo, weight and pellet size are those of the last day worked out.
    /// </summary>
    public static FodringsarkDam Udsnit(FodringsarkDam dam, DateOnly fra)
    {
        var dage = dam.Dage.Where(d => d.Dato >= fra).ToList();
        if (dage.Count == dam.Dage.Count) return dam;
        if (dage.Count > 0) return dam with { Dage = dage };

        var sidst = dam.Dage[^1];
        return dam with { Dage = dage, BiomasseKg = sidst.BiomasseKg, GnsVaegtGr = sidst.GnsVaegtGr, PilleMm = sidst.PilleMm };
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

    public async Task<bool> SetFodringerPrDagAsync(int dambrugId, FodringerPrDagRequest request, CancellationToken cancellationToken = default)
    {
        if (dambrugId <= 0) throw new ArgumentOutOfRangeException(nameof(dambrugId), "Id must be positive.");

        if (request.Fodringer is not { } fodringer || fodringer < 1 || fodringer > MaxFodringerPrDag)
        {
            throw new ValidationException(new Dictionary<string, string[]>
            {
                ["fodringer"] = [$"Vælg mellem 1 og {MaxFodringerPrDag} fodringer om dagen."],
            });
        }

        return await indstillinger.SetFodringerPrDagAsync(dambrugId, fodringer, cancellationToken);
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
