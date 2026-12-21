using System.Globalization;
using DataAccess;

namespace Service;

/// <summary>A pond with fish on the day to register: its numbers now and what the feeding sheet suggests.</summary>
public record FodringDam(
    int DamId,
    string? Tank,
    int AntalStk,
    decimal BiomasseKg,
    decimal? GnsVaegtGr,
    string? Fodertype,
    decimal? PilleMm,
    decimal? ForeslaaetKg,
    string? Besked);

/// <summary>
/// Where registering the feeding has got to. FodretTil is the last registered day (null: not started).
/// Dato is the next day to register: the day after FodretTil, or the chosen first day if not started;
/// null when every day up to today is registered.
/// </summary>
public record FodringDagDto(DateOnly? FodretTil, DateOnly? Dato, DateOnly Idag, List<FodringDam> Damme);

/// <summary>
/// One pond's numbers for the day. FodretKg null: as the sheet said. DoedeStk null or 0: no deaths.
/// DoedeKg null: worked out from the pond's average weight.
/// </summary>
public record RegistrerDamRequest(int DamId, decimal? FodretKg, int? DoedeStk, decimal? DoedeKg, string? Note);

/// <summary>A registered day. Ponds with fish that are not in Damme are fed as the sheet said, with no deaths.</summary>
public record RegistrerDagRequest(DateOnly? Dato, List<RegistrerDamRequest>? Damme);

/// <summary>
/// Registers every day up to TilDato as the sheet said: suggested feed, no deaths.
/// FraDato is only used if nothing has been registered yet.
/// </summary>
public record RegistrerTilRequest(DateOnly? FraDato, DateOnly? TilDato);

public record RegistrerTilResultat(int Dage, FodringDagDto Naeste);

/// <summary>One registered day of a pond: what it was fed, what the sheet suggested, the growth, and deaths.</summary>
public record FodringHistorikDto(
    DateOnly Dato,
    string? Fodertype,
    decimal FoderKg,
    decimal? ForeslaaetKg,
    decimal TilvaekstKg,
    int DoedeStk,
    decimal DoedeKg,
    string? Note = null);

/// <summary>One pond on an earlier feeding sheet: its numbers that morning, what the sheet said and what was fed.</summary>
public record TidligereSeddelDam(
    int DamId,
    string? Tank,
    string? Fodertype,
    decimal? TempC,
    int AntalStk,
    decimal BiomasseKg,
    decimal? GnsVaegtGr,
    decimal? PilleMm,
    decimal? ForeslaaetKg,
    decimal FodretKg,
    string? Note = null);

/// <summary>
/// An earlier, registered day's feeding sheet. Foerste and Sidste are the first and last registered days
/// (null if none); Dato is the day shown (null if none is registered). Doede are all deaths registered that day.
/// </summary>
public record TidligereSeddelDto(
    DateOnly? Dato,
    DateOnly? Foerste,
    DateOnly? Sidste,
    int FodringerPrDag,
    List<TidligereSeddelDam> Damme,
    List<FodringsarkDoede> Doede);

public interface IFodringService
{
    /// <summary>
    /// The feeding sheet of a registered day (default the last), as it was. Returns null if the dambrug does not exist.
    /// </summary>
    Task<TidligereSeddelDto?> GetTidligereAsync(int dambrugId, DateOnly? dato, CancellationToken cancellationToken = default);

    /// <summary>
    /// The next day to register, with each pond's suggested feed. If nothing has been registered yet,
    /// foersteDag (default today) is used as the first day. Returns null if the dambrug does not exist.
    /// </summary>
    Task<FodringDagDto?> GetAsync(int dambrugId, DateOnly? foersteDag = null, CancellationToken cancellationToken = default);

    /// <summary>Registers one day and returns the next. Returns null if the dambrug does not exist.</summary>
    Task<FodringDagDto?> RegistrerDagAsync(int dambrugId, RegistrerDagRequest request, CancellationToken cancellationToken = default);

    /// <summary>Registers every day up to TilDato as the sheet said. Returns null if the dambrug does not exist.</summary>
    Task<RegistrerTilResultat?> RegistrerTilAsync(int dambrugId, RegistrerTilRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Takes back the last registered day and returns that day as the next to register. Refused if something else
    /// has happened to the ponds since. Returns null if the dambrug does not exist.
    /// </summary>
    Task<FodringDagDto?> FortrydAsync(int dambrugId, CancellationToken cancellationToken = default);

    /// <summary>A pond's registered days, newest first. Returns null if the pond does not exist or belongs to another dambrug.</summary>
    Task<List<FodringHistorikDto>?> GetForDamAsync(int dambrugId, int damId, CancellationToken cancellationToken = default);
}

public class FodringService(
    IDammeRepository dammeRepository,
    IDambrugIndstillingerRepository indstillinger,
    IFodringRepository fodringRepository,
    IFcrRepository fcrRepository,
    IFoderAnbefalingRepository anbefalingRepository,
    IHaendelseRepository haendelser,
    TimeProvider timeProvider) : IFodringService
{
    /// <summary>How far back the first registered day may be.</summary>
    public const int MaxDageTilbage = 60;

    private const decimal MaxKg = 99_999_999_999.999m;
    private const int MaxNoteLength = 500;
    private static readonly CultureInfo Dansk = CultureInfo.GetCultureInfo("da-DK");

    private DateOnly Idag() => DateOnly.FromDateTime(timeProvider.GetLocalNow().DateTime);

    public async Task<FodringDagDto?> FortrydAsync(int dambrugId, CancellationToken cancellationToken = default)
    {
        EnsurePositive(dambrugId);
        if (await indstillinger.GetAsync(dambrugId, cancellationToken) is not { } settings) return null;
        if (settings.FodretTil is not { } dato)
        {
            throw Fejl("dato", "Der er ingen registreret dag at fortryde.");
        }

        switch (await fodringRepository.FortrydDagAsync(dambrugId, dato, cancellationToken))
        {
            case FortrydResultat.IkkeFundet:
                return null;
            case FortrydResultat.IkkeSidsteDag:
                throw Fejl("dato", "Den sidste registrerede dag er ændret imens. Indlæs siden igen.");
            case FortrydResultat.AendretSiden:
                throw Fejl("dato", string.Create(Dansk, $"Dagen kan ikke fortrydes, fordi der er sket andet med dammene siden {dato:d. MMMM} ") +
                    "(fx fisk tilføjet, fjernet eller vejet). Ret i stedet dammen med Rediger.");
        }

        return await GetAsync(dambrugId, dato, cancellationToken);
    }

    public async Task<List<FodringHistorikDto>?> GetForDamAsync(int dambrugId, int damId, CancellationToken cancellationToken = default)
    {
        EnsurePositive(dambrugId);
        if (damId <= 0) throw new ArgumentOutOfRangeException(nameof(damId), "Id must be positive.");
        if (await dammeRepository.GetByIdAsync(dambrugId, damId, cancellationToken) is null) return null;

        return (await fodringRepository.GetForDamAsync(dambrugId, damId, cancellationToken))
            .Select(r => new FodringHistorikDto(r.Dato, r.Fodertype, r.FoderKg, r.ForeslaaetKg, r.TilvaekstKg, r.DoedeStk, r.DoedeKg, r.Note))
            .ToList();
    }

    public async Task<FodringDagDto?> GetAsync(int dambrugId, DateOnly? foersteDag = null, CancellationToken cancellationToken = default)
    {
        EnsurePositive(dambrugId);
        if (await indstillinger.GetAsync(dambrugId, cancellationToken) is not { } settings) return null;

        var idag = Idag();
        DateOnly? dato = settings.FodretTil is { } til ? til.AddDays(1) : foersteDag ?? idag;
        if (settings.FodretTil is null && (dato > idag || dato < idag.AddDays(-MaxDageTilbage))) dato = idag;
        if (dato > idag) dato = null;

        var (damme, curve, tabeller) = await LoadAsync(dambrugId, cancellationToken);
        var visDato = dato ?? idag.AddDays(1);
        return new FodringDagDto(settings.FodretTil, dato, idag, damme.Select(dam =>
        {
            var forslag = FodringsarkService.Fremskriv(dam, curve, tabeller, visDato, 1);
            var dag = forslag.Dage.FirstOrDefault();
            return new FodringDam(dam.Id, dam.Tank, forslag.AntalStk, forslag.BiomasseKg, forslag.GnsVaegtGr,
                dam.Fodertype, dag?.PilleMm ?? forslag.PilleMm, dag?.FoderKg, forslag.Besked);
        }).ToList());
    }

    public async Task<TidligereSeddelDto?> GetTidligereAsync(int dambrugId, DateOnly? dato, CancellationToken cancellationToken = default)
    {
        EnsurePositive(dambrugId);
        if (await indstillinger.GetAsync(dambrugId, cancellationToken) is not { } settings) return null;

        var sidste = settings.FodretTil;
        var foerste = sidste is null ? null : await fodringRepository.GetFoersteDagAsync(dambrugId, cancellationToken);
        if (sidste is null || foerste is null)
        {
            if (dato is not null) throw Fejl("dato", "Der er ikke registreret nogen fodring endnu.");
            return new TidligereSeddelDto(null, null, null, settings.FodringerPrDag, [], []);
        }

        var dag = dato ?? sidste.Value;
        if (dag < foerste || dag > sidste)
        {
            throw Fejl("dato", string.Create(Dansk,
                $"Vælg en dag fra {foerste:d. MMMM yyyy} til {sidste:d. MMMM yyyy}. Kun registrerede dage har en foderseddel."));
        }

        var damme = (await fodringRepository.GetDagAsync(dambrugId, dag, cancellationToken))
            .Select(r => new TidligereSeddelDam(r.DamId, r.Tank, r.Fodertype, r.TempC, r.AntalStk, r.BiomasseKg,
                r.AntalStk > 0 ? Math.Round(r.BiomasseKg * 1000 / r.AntalStk, 1, MidpointRounding.AwayFromZero) : null,
                r.PilleMm, r.ForeslaaetKg, r.FoderKg, r.Note))
            .ToList();
        var doede = (await haendelser.GetDoedeAsync(dambrugId, dag, dag, cancellationToken))
            .Select(d => new FodringsarkDoede(d.DamId, d.Dato, d.AntalStk, d.BiomasseKg))
            .ToList();
        return new TidligereSeddelDto(dag, foerste, sidste, settings.FodringerPrDag, damme, doede);
    }

    private static ValidationException Fejl(string field, string message) =>
        new(new Dictionary<string, string[]> { [field] = [message] });

    public async Task<FodringDagDto?> RegistrerDagAsync(int dambrugId, RegistrerDagRequest request,
        CancellationToken cancellationToken = default)
    {
        EnsurePositive(dambrugId);
        if (await indstillinger.GetAsync(dambrugId, cancellationToken) is not { } settings) return null;

        var errors = new Dictionary<string, string[]>();
        void Error(string field, string message) => errors.TryAdd(field, [message]);

        if (request.Dato is not { } dato)
        {
            Error("dato", "Dato skal udfyldes.");
            throw new ValidationException(errors);
        }
        ValiderDag(dato, settings.FodretTil, Error);
        if (errors.Count > 0) throw new ValidationException(errors);

        if (!await RegistrerEnDagAsync(dambrugId, dato, settings.FodretTil, request.Damme ?? [], cancellationToken))
        {
            return null;
        }
        return await GetAsync(dambrugId, cancellationToken: cancellationToken);
    }

    public async Task<RegistrerTilResultat?> RegistrerTilAsync(int dambrugId, RegistrerTilRequest request,
        CancellationToken cancellationToken = default)
    {
        EnsurePositive(dambrugId);
        if (await indstillinger.GetAsync(dambrugId, cancellationToken) is not { } settings) return null;

        var errors = new Dictionary<string, string[]>();
        void Error(string field, string message) => errors.TryAdd(field, [message]);

        var idag = Idag();
        DateOnly? fra = settings.FodretTil?.AddDays(1) ?? request.FraDato;
        if (fra is null) Error("fraDato", "Vælg den første dag, der skal registreres.");
        else ValiderDag(fra.Value, settings.FodretTil, (_, message) => Error("fraDato", message));

        if (request.TilDato is not { } tilDato) Error("tilDato", "Vælg til og med hvilken dag.");
        else if (tilDato > idag) Error("tilDato", "Du kan ikke registrere dage i fremtiden.");
        else if (fra is { } f && tilDato < f) Error("tilDato", string.Create(Dansk, $"Næste dag, der skal registreres, er {f:d. MMMM}."));

        if (errors.Count > 0) throw new ValidationException(errors);

        var fodretTil = settings.FodretTil;
        var dage = 0;
        for (var dato = fra!.Value; dato <= request.TilDato!.Value; dato = dato.AddDays(1))
        {
            if (!await RegistrerEnDagAsync(dambrugId, dato, fodretTil, [], cancellationToken)) return null;
            fodretTil = dato;
            dage++;
        }

        return new RegistrerTilResultat(dage, (await GetAsync(dambrugId, cancellationToken: cancellationToken))!);
    }

    /// <summary>The day must be the next one after the last registered, or, if none, within the last MaxDageTilbage days.</summary>
    private void ValiderDag(DateOnly dato, DateOnly? fodretTil, Action<string, string> error)
    {
        var idag = Idag();
        if (dato > idag) error("dato", "Du kan ikke registrere en dag i fremtiden.");
        else if (fodretTil is { } til && dato != til.AddDays(1))
            error("dato", string.Create(Dansk, $"Næste dag, der skal registreres, er {til.AddDays(1):d. MMMM}."));
        else if (fodretTil is null && dato < idag.AddDays(-MaxDageTilbage))
            error("dato", $"Den første dag kan højst være {MaxDageTilbage} dage tilbage.");
    }

    /// <summary>
    /// Works out and saves one day. Throws a ValidationException for bad numbers, or if someone registered
    /// meanwhile. Returns false if the dambrug no longer exists.
    /// </summary>
    private async Task<bool> RegistrerEnDagAsync(int dambrugId, DateOnly dato, DateOnly? fodretTil,
        IReadOnlyList<RegistrerDamRequest> input, CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();
        void Error(string field, string message) => errors.TryAdd(field, [message]);

        var (damme, curve, tabeller) = await LoadAsync(dambrugId, cancellationToken);
        var ids = damme.Select(d => d.Id).ToHashSet();
        if (input.Any(i => !ids.Contains(i.DamId)) || input.Select(i => i.DamId).Distinct().Count() != input.Count)
        {
            Error("damme", "En eller flere af dammene findes ikke, har ingen fisk eller står der flere gange.");
        }

        var fodringer = new List<DamFodring>();
        foreach (var dam in damme)
        {
            var linje = input.FirstOrDefault(i => i.DamId == dam.Id);
            var felt = (string navn) => $"{dam.Id}.{navn}";
            var ark = FodringsarkService.Fremskriv(dam, curve, tabeller, dato, 1);
            var forslag = ark.Dage.FirstOrDefault()?.FoderKg;
            var pille = ark.Dage.FirstOrDefault()?.PilleMm ?? ark.PilleMm;

            var fodret = linje?.FodretKg ?? forslag ?? 0m;
            if (fodret < 0) Error(felt("fodretKg"), "Fodret mængde kan ikke være negativ.");
            else if (fodret > MaxKg) Error(felt("fodretKg"), "Fodret mængde er for stor.");
            else if (Decimals(fodret) > 3) Error(felt("fodretKg"), "Fodret mængde må højst have 3 decimaler.");

            var doedeStk = linje?.DoedeStk ?? 0;
            var doedeKg = 0m;
            if (doedeStk < 0) Error(felt("doedeStk"), "Antal døde kan ikke være negativt.");
            else if (doedeStk == 0 && linje?.DoedeKg is > 0) Error(felt("doedeStk"), "Angiv hvor mange fisk der døde.");
            else if (doedeStk > 0)
            {
                (doedeStk, doedeKg) = DammeService.BeregnUdtag(dam, doedeStk, linje?.DoedeKg,
                    (field, message) => Error(felt(field == "antalStk" ? "doedeStk" : "doedeKg"), message));
            }

            var note = linje?.Note?.Trim();
            if (string.IsNullOrEmpty(note)) note = null;
            if (note is { Length: > MaxNoteLength }) Error(felt("note"), $"Noten må højst være {MaxNoteLength} tegn.");

            // Growth from what was actually fed, at the morning's average weight. No fish left: no growth.
            var fisk = dam.FishAmount ?? 0;
            var tilvaekst = curve is not null && dam.AvgWeightGr is > 0 && doedeStk < fisk
                ? Math.Round(Math.Max(fodret, 0) / curve.FcrAt(dam.AvgWeightGr.Value), 3, MidpointRounding.AwayFromZero)
                : 0m;

            var biomasse = dam.BiomassKg ?? 0;
            if (doedeStk < fisk && biomasse - doedeKg + tilvaekst <= 0)
                Error(felt("doedeKg"), "De døde kan ikke veje mere end hele dammen.");

            fodringer.Add(new DamFodring(dam.Id, fodret, forslag, tilvaekst, doedeStk, doedeKg, note, pille));
        }

        if (errors.Count > 0) throw new ValidationException(errors);

        if (!await fodringRepository.RegistrerDagAsync(dambrugId, dato, fodretTil, fodringer, cancellationToken))
        {
            if (await indstillinger.GetAsync(dambrugId, cancellationToken) is null) return false;
            throw new ValidationException(new Dictionary<string, string[]>
            {
                ["dato"] = ["Fodringen eller dammene er blevet ændret imens. Indlæs siden igen, og prøv igen."],
            });
        }
        return true;
    }

    /// <summary>The ponds with fish, and the FCR curve and feeding tables for them.</summary>
    private async Task<(List<Dam> Damme, FcrCurve? Curve, Dictionary<int, FoderTabel> Tabeller)> LoadAsync(
        int dambrugId, CancellationToken cancellationToken)
    {
        var damme = (await dammeRepository.GetByDambrugAsync(dambrugId, cancellationToken))
            .Where(d => d.FishAmount is > 0)
            .ToList();
        var curve = await FoderGrundlag.LoadCurveAsync(fcrRepository, cancellationToken);
        var tabeller = await FoderGrundlag.LoadTabellerAsync(anbefalingRepository, damme, cancellationToken);
        return (damme, curve, tabeller);
    }

    private static void EnsurePositive(int dambrugId)
    {
        if (dambrugId <= 0) throw new ArgumentOutOfRangeException(nameof(dambrugId), "Id must be positive.");
    }

    // Number of decimals, ignoring trailing zeros (2.500 counts as 1).
    private static int Decimals(decimal value) =>
        (decimal.GetBits(value / 1.000000000000000000000000000000000m)[3] >> 16) & 0xFF;
}
