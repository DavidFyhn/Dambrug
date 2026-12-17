using DataAccess;

namespace Service;

public interface IDammeService
{
    Task<List<DamDto>> GetForDambrugAsync(int dambrugId, CancellationToken cancellationToken = default);

    Task<DamDto> CreateAsync(int dambrugId, UpdateDamRequest request, CancellationToken cancellationToken = default);

    /// <summary>Returns null if the pond does not exist or belongs to another dambrug.</summary>
    Task<DamDto?> UpdateAsync(int dambrugId, int damId, UpdateDamRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes an empty pond with its history. A pond with fish is refused: remove or move the fish first.
    /// Returns false if the pond does not exist or belongs to another dambrug.
    /// </summary>
    Task<bool> SletAsync(int dambrugId, int damId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Adds fish from a purchase or hatching and records it in the pond's history.
    /// Returns null if the pond does not exist or belongs to another dambrug.
    /// </summary>
    Task<DamDto?> TilfoejFiskAsync(int dambrugId, int damId, TilfoejFiskRequest request, CancellationToken cancellationToken = default);

    /// <summary>The pond's history, newest first. Returns null if the pond does not exist or belongs to another dambrug.</summary>
    Task<List<HaendelseDto>?> GetHistorikAsync(int dambrugId, int damId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Takes fish out of a pond (død, salg, fejlberegning) and records it in the history.
    /// Returns null if the pond does not exist or belongs to another dambrug.
    /// </summary>
    Task<DamDto?> FjernFiskAsync(int dambrugId, int damId, FjernFiskRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Moves fish to another pond of the same dambrug and records it in both histories.
    /// Returns null if the source pond does not exist or belongs to another dambrug.
    /// </summary>
    Task<FlytResultat?> FlytFiskAsync(int dambrugId, int fraDamId, FlytFiskRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records a sample weighing, sets the pond's biomass to fish count × the sample's average weight,
    /// and returns feedback on the weighing.
    /// Returns null if the pond does not exist or belongs to another dambrug.
    /// </summary>
    /// <summary>
    /// Sets the temperature and/or feed type of the chosen ponds of the dambrug, and returns all its ponds.
    /// </summary>
    Task<List<DamDto>> SaetFoderOgTempAsync(int dambrugId, FoderOgTempRequest request, CancellationToken cancellationToken = default);

    Task<ProevevejningResultat?> ProevevejningAsync(int dambrugId, int damId, ProevevejningRequest request, CancellationToken cancellationToken = default);
}

public class DammeService(
    IDammeRepository repository,
    IFoderRepository foderRepository,
    IFcrRepository fcrRepository,
    IFoderAnbefalingRepository anbefalingRepository,
    IFiskeartRepository fiskeartRepository,
    IHaendelseRepository haendelseRepository,
    IDambrugIndstillingerRepository indstillinger,
    TimeProvider timeProvider) : IDammeService
{
    public async Task<bool> SletAsync(int dambrugId, int damId, CancellationToken cancellationToken = default)
    {
        EnsurePositive(dambrugId, nameof(dambrugId));
        EnsurePositive(damId, nameof(damId));

        var dam = await repository.GetByIdAsync(dambrugId, damId, cancellationToken);
        if (dam is null) return false;
        if (dam.FishAmount is > 0)
        {
            throw new ValidationException(new Dictionary<string, string[]>
            {
                ["dam"] = ["Dammen har stadig fisk. Fjern eller flyt dem først."],
            });
        }

        if (!await repository.DeleteAsync(dambrugId, damId, cancellationToken))
        {
            // Deleted, or given fish, after we looked at it.
            if (await repository.GetByIdAsync(dambrugId, damId, cancellationToken) is null) return false;
            throw Aendret("dam");
        }
        return true;
    }

    // Limits from the database columns: numeric(14,3) for kg, numeric(5,2) for temperature,
    // numeric(8,2) for an average weight in grams.
    private const decimal MaxKg = 99_999_999_999.999m;
    private const decimal MaxAbsTempC = 999.99m;
    private const decimal MaxWeightGr = 999_999.99m;
    private const int MaxNoteLength = 500;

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
        var (input, rettelse) = await ValidateAsync(request, cancellationToken);
        var curve = await LoadCurveAsync(cancellationToken);
        var tables = await LoadFoderTabellerAsync(input.FoderId is { } id ? [id] : [], cancellationToken);
        var created = await repository.CreateAsync(dambrugId, input, rettelse, cancellationToken);
        return ToDto(created, curve, tables);
    }

    public async Task<DamDto?> UpdateAsync(int dambrugId, int damId, UpdateDamRequest request, CancellationToken cancellationToken = default)
    {
        EnsurePositive(dambrugId, nameof(dambrugId));
        EnsurePositive(damId, nameof(damId));
        var (input, rettelse) = await ValidateAsync(request, cancellationToken);
        var updated = await repository.UpdateAsync(dambrugId, damId, input, rettelse, cancellationToken);
        if (updated is null) return null;

        var tabeller = await LoadFoderTabellerAsync([updated], cancellationToken);
        return ToDto(updated, await LoadCurveAsync(cancellationToken), tabeller);
    }

    /// <summary>
    /// Checks the pond's fields. The rettelse (today, with the note) is recorded by the repository
    /// only if the fish count or biomass changes.
    /// </summary>
    public async Task<List<DamDto>> SaetFoderOgTempAsync(int dambrugId, FoderOgTempRequest request,
        CancellationToken cancellationToken = default)
    {
        EnsurePositive(dambrugId, nameof(dambrugId));

        var errors = new Dictionary<string, string[]>();
        void Error(string field, string message) => errors.TryAdd(field, [message]);

        var damIds = (request.DamIds ?? []).Distinct().ToList();
        if (damIds.Count == 0)
        {
            Error("damIds", "Vælg mindst én dam.");
        }
        else
        {
            var egne = (await repository.GetByDambrugAsync(dambrugId, cancellationToken)).Select(d => d.Id).ToHashSet();
            if (!damIds.All(egne.Contains)) Error("damIds", "En eller flere af dammene findes ikke.");
        }

        if (request.TempC is null && request.FoderId is null)
        {
            Error("tempC", "Angiv en temperatur, en fodertype eller begge.");
        }
        ValiderTemp(request.TempC, Error);
        if (request.FoderId is { } foderId && !await foderRepository.ExistsAsync(foderId, cancellationToken))
        {
            Error("foderId", "Fodertypen findes ikke.");
        }

        if (errors.Count > 0)
        {
            throw new ValidationException(errors);
        }

        await repository.SetFoderOgTempAsync(dambrugId, damIds, request.TempC, request.FoderId, cancellationToken);
        return await GetForDambrugAsync(dambrugId, cancellationToken);
    }

    /// <summary>Checks a temperature against the database column: numeric(5,2).</summary>
    private static void ValiderTemp(decimal? tempC, Action<string, string> error)
    {
        if (tempC is not { } temp) return;
        if (temp is > MaxAbsTempC or < -MaxAbsTempC) error("tempC", "Temperaturen er uden for det tilladte område.");
        else if (Decimals(temp) > 2) error("tempC", "Temperaturen må højst have 2 decimaler.");
    }

    private async Task<(DamUpdate Input, Rettelse Rettelse)> ValidateAsync(UpdateDamRequest request, CancellationToken cancellationToken)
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

        ValiderTemp(request.TempC, Error);

        if (request.FoderId is { } foderId && !await foderRepository.ExistsAsync(foderId, cancellationToken))
        {
            Error("foderId", "Fodertypen findes ikke.");
        }

        var note = ValiderNote(request.Note, Error);

        if (errors.Count > 0)
        {
            throw new ValidationException(errors);
        }

        var input = new DamUpdate(
            tank!,
            status!,
            request.FishAmount,
            request.BiomassKg,
            request.TempC,
            request.FeedFedKg,
            request.FoderId,
            Clean(request.Feeder),
            Clean(request.Pipe));
        return (input, new Rettelse(Idag(), note));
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

    private Task<FcrCurve?> LoadCurveAsync(CancellationToken cancellationToken) =>
        FoderGrundlag.LoadCurveAsync(fcrRepository, cancellationToken);

    private Task<Dictionary<int, FoderTabel>> LoadFoderTabellerAsync(IEnumerable<Dam> damme, CancellationToken cancellationToken) =>
        FoderGrundlag.LoadTabellerAsync(anbefalingRepository, damme, cancellationToken);

    private Task<Dictionary<int, FoderTabel>> LoadFoderTabellerAsync(int[] foderIds, CancellationToken cancellationToken) =>
        FoderGrundlag.LoadTabellerAsync(anbefalingRepository, foderIds, cancellationToken);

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
            forslag.Besked,
            dam.FiskeartId,
            dam.Fiskeart);
    }

    public async Task<DamDto?> TilfoejFiskAsync(int dambrugId, int damId, TilfoejFiskRequest request, CancellationToken cancellationToken = default)
    {
        EnsurePositive(dambrugId, nameof(dambrugId));
        EnsurePositive(damId, nameof(damId));

        var errors = new Dictionary<string, string[]>();
        void Error(string field, string message) => errors.TryAdd(field, [message]);

        var type = request.Type is HaendelseType.Indkoeb or HaendelseType.Klaekning ? request.Type : null;
        if (type is null) Error("type", "Vælg indkøb eller klækning.");

        ValiderDato(request.Dato, Error);

        Fiskeart? art = null;
        if (request.FiskeartId is not { } fiskeartId) Error("fiskeartId", "Vælg en fiskeart.");
        else if ((art = await fiskeartRepository.GetByIdAsync(fiskeartId, cancellationToken)) is null) Error("fiskeartId", "Fiskearten findes ikke.");

        var note = ValiderNote(request.Note, Error);

        var (antal, biomasse) = BeregnFisk(request, Error);

        var dam = await repository.GetByIdAsync(dambrugId, damId, cancellationToken);
        if (dam is null) return null;
        if (art is not null && HarAndenArt(dam, art.Id))
        {
            Error("fiskeartId", $"Dammen har allerede {dam.Fiskeart}. En dam kan kun have én art ad gangen.");
        }

        if (errors.Count > 0)
        {
            throw new ValidationException(errors);
        }

        var fisk = new FiskTilfoejelse(type!, request.Dato!.Value, art!.Id, antal, biomasse, note);
        var updated = await repository.AddFishAsync(dambrugId, damId, fisk, cancellationToken);
        if (updated is null)
        {
            // The pond was deleted, or got another species, after we looked at it.
            var current = await repository.GetByIdAsync(dambrugId, damId, cancellationToken);
            if (current is null) return null;
            throw new ValidationException(new Dictionary<string, string[]>
            {
                ["fiskeartId"] = [$"Dammen har allerede {current.Fiskeart}. En dam kan kun have én art ad gangen."],
            });
        }

        var tabeller = await LoadFoderTabellerAsync([updated], cancellationToken);
        return ToDto(updated, await LoadCurveAsync(cancellationToken), tabeller);
    }

    public async Task<List<HaendelseDto>?> GetHistorikAsync(int dambrugId, int damId, CancellationToken cancellationToken = default)
    {
        EnsurePositive(dambrugId, nameof(dambrugId));
        EnsurePositive(damId, nameof(damId));
        if (await repository.GetByIdAsync(dambrugId, damId, cancellationToken) is null) return null;

        var rows = await haendelseRepository.GetForDamAsync(dambrugId, damId, cancellationToken);
        return rows.Select(h => new HaendelseDto(
            h.Id,
            h.Type,
            h.Dato,
            h.Fiskeart,
            h.AntalStk,
            h.BiomasseKg,
            h.GnsVaegtGr is { } gns ? Math.Round(gns, 2, MidpointRounding.AwayFromZero) : null,
            h.Note,
            h.Oprettet,
            h.ModpartDamId,
            h.ModpartTank,
            h.FraAntalStk,
            h.FraBiomasseKg)).ToList();
    }

    public async Task<DamDto?> FjernFiskAsync(int dambrugId, int damId, FjernFiskRequest request, CancellationToken cancellationToken = default)
    {
        EnsurePositive(dambrugId, nameof(dambrugId));
        EnsurePositive(damId, nameof(damId));

        var errors = new Dictionary<string, string[]>();
        void Error(string field, string message) => errors.TryAdd(field, [message]);

        var type = request.Type is HaendelseType.Doed or HaendelseType.Salg or HaendelseType.Fejlberegning ? request.Type : null;
        if (type is null) Error("type", "Vælg død, salg eller fejlberegning.");
        ValiderDato(request.Dato, Error);
        var note = ValiderNote(request.Note, Error);

        var dam = await repository.GetByIdAsync(dambrugId, damId, cancellationToken);
        if (dam is null) return null;
        var (antal, biomasse) = BeregnUdtag(dam, request.AntalStk, request.BiomasseKg, Error);

        if (errors.Count > 0)
        {
            throw new ValidationException(errors);
        }

        var updated = await repository.RemoveFishAsync(dambrugId, damId,
            new FiskFjernelse(type!, request.Dato!.Value, antal, biomasse, note), cancellationToken);
        if (updated is null)
        {
            // The pond was deleted, or lost fish, after we looked at it.
            if (await repository.GetByIdAsync(dambrugId, damId, cancellationToken) is null) return null;
            throw Aendret("antalStk");
        }

        var tabeller = await LoadFoderTabellerAsync([updated], cancellationToken);
        return ToDto(updated, await LoadCurveAsync(cancellationToken), tabeller);
    }

    public async Task<FlytResultat?> FlytFiskAsync(int dambrugId, int fraDamId, FlytFiskRequest request, CancellationToken cancellationToken = default)
    {
        EnsurePositive(dambrugId, nameof(dambrugId));
        EnsurePositive(fraDamId, nameof(fraDamId));

        var errors = new Dictionary<string, string[]>();
        void Error(string field, string message) => errors.TryAdd(field, [message]);

        ValiderDato(request.Dato, Error);
        var note = ValiderNote(request.Note, Error);

        var fra = await repository.GetByIdAsync(dambrugId, fraDamId, cancellationToken);
        if (fra is null) return null;

        Dam? til = null;
        if (request.TilDamId is not { } tilDamId || tilDamId <= 0) Error("tilDamId", "Vælg hvilken dam fiskene skal flyttes til.");
        else if (tilDamId == fraDamId) Error("tilDamId", "Vælg en anden dam end den, fiskene er i.");
        else if ((til = await repository.GetByIdAsync(dambrugId, tilDamId, cancellationToken)) is null) Error("tilDamId", "Måldammen findes ikke.");
        else if (fra.FiskeartId is { } art && HarAndenArt(til, art))
        {
            Error("tilDamId", $"Dam {til.Tank} har {til.Fiskeart}, men fiskene er {fra.Fiskeart}. En dam kan kun have én art ad gangen.");
        }

        var (antal, biomasse) = BeregnUdtag(fra, request.AntalStk, request.BiomasseKg, Error);

        if (errors.Count > 0)
        {
            throw new ValidationException(errors);
        }

        var moved = await repository.MoveFishAsync(dambrugId, fraDamId, til!.Id,
            new FiskFlytning(request.Dato!.Value, antal, biomasse, note), cancellationToken);
        if (moved is not var (nyFra, nyTil))
        {
            // A pond was deleted or changed after we looked at it.
            if (await repository.GetByIdAsync(dambrugId, fraDamId, cancellationToken) is null) return null;
            throw Aendret("antalStk");
        }

        var tabeller = await LoadFoderTabellerAsync([nyFra, nyTil], cancellationToken);
        var curve = await LoadCurveAsync(cancellationToken);
        return new FlytResultat(ToDto(nyFra, curve, tabeller), ToDto(nyTil, curve, tabeller));
    }

    // Deviations below this are reported as matching; above StorAfvigelsePct the user is asked to check the numbers.
    private const decimal PasserPct = 3m;
    private const decimal StorAfvigelsePct = 25m;

    public async Task<ProevevejningResultat?> ProevevejningAsync(int dambrugId, int damId, ProevevejningRequest request,
        CancellationToken cancellationToken = default)
    {
        EnsurePositive(dambrugId, nameof(dambrugId));
        EnsurePositive(damId, nameof(damId));

        var errors = new Dictionary<string, string[]>();
        void Error(string field, string message) => errors.TryAdd(field, [message]);

        ValiderDato(request.Dato, Error);
        var note = ValiderNote(request.Note, Error);

        // Once feeding is registered, the pond's biomass is as of the last registered day. A weighing must be that
        // day or the next morning: later, the unregistered days' growth would be added again when they are
        // registered; earlier, the growth registered since would be lost.
        if (request.Dato is { } vejeDato && (await indstillinger.GetAsync(dambrugId, cancellationToken))?.FodretTil is { } fodretTil)
        {
            if (vejeDato > fodretTil.AddDays(1))
                Error("dato", string.Create(Dansk, $"Registrér fodringen til og med {vejeDato.AddDays(-1):d. MMMM} først, så tilvæksten ikke tælles med to gange."));
            else if (vejeDato < fodretTil)
                Error("dato", string.Create(Dansk, $"Fodringen er registreret til og med {fodretTil:d. MMMM}. Prøvevejningen skal ligge den dag eller dagen efter."));
        }

        var dam = await repository.GetByIdAsync(dambrugId, damId, cancellationToken);
        if (dam is null) return null;
        var fisk = dam.FishAmount ?? 0;

        if (fisk == 0) Error("antalStk", "Dammen har ingen fisk at veje.");
        else if (request.AntalStk is not { } antal || antal <= 0) Error("antalStk", "Antal fisk i prøven skal være mindst 1.");
        else if (antal > fisk) Error("antalStk", $"Dammen har kun {fisk} fisk.");

        if (request.BiomasseKg is not { } kg || kg <= 0) Error("biomasseKg", "Prøvens vægt skal være over 0.");
        else if (kg > MaxKg) Error("biomasseKg", "Prøvens vægt er for stor.");
        else if (Decimals(kg) > 3) Error("biomasseKg", "Prøvens vægt må højst have 3 decimaler.");
        else if (!errors.ContainsKey("antalStk"))
        {
            var n = request.AntalStk!.Value;
            var efter = Math.Round(fisk * kg / n, 3, MidpointRounding.AwayFromZero);
            if (kg * 1000 / n > MaxWeightGr) Error("biomasseKg", "Gennemsnitsvægten bliver urealistisk høj. Tjek prøvens vægt.");
            else if (efter == 0) Error("biomasseKg", "Prøven er for let til at give dammen en biomasse. Vej flere fisk.");
            else if (efter > MaxKg) Error("biomasseKg", "Dammens biomasse bliver for stor.");
        }

        if (errors.Count > 0)
        {
            throw new ValidationException(errors);
        }

        var vejning = new Proevevejning(request.Dato!.Value, request.AntalStk!.Value, request.BiomasseKg!.Value, note);

        // The latest earlier weighing, for growth since then. Read before saving this one.
        var forrige = (await haendelseRepository.GetForDamAsync(dambrugId, damId, cancellationToken))
            .FirstOrDefault(h => h.Type == HaendelseType.Proevevejning && h.Dato < vejning.Dato && h.GnsVaegtGr > 0);

        var resultat = await repository.WeighAsync(dambrugId, damId, vejning, cancellationToken);
        if (resultat is null)
        {
            // The pond was deleted, or lost fish, after we looked at it.
            if (await repository.GetByIdAsync(dambrugId, damId, cancellationToken) is null) return null;
            throw Aendret("antalStk");
        }

        var tabeller = await LoadFoderTabellerAsync([resultat.Dam], cancellationToken);
        var dto = ToDto(resultat.Dam, await LoadCurveAsync(cancellationToken), tabeller);
        return Feedback(dto, vejning, resultat, forrige);
    }

    /// <summary>Compares a sample weighing with the pond's recorded average weight and with the previous weighing.</summary>
    public static ProevevejningResultat Feedback(DamDto dam, Proevevejning vejning, VejningResultat resultat, Haendelse? forrige)
    {
        static decimal Rund(decimal value, int decimals) => Math.Round(value, decimals, MidpointRounding.AwayFromZero);

        var maalt = vejning.BiomasseKg * 1000 / vejning.AntalStk;
        decimal? beregnet = resultat.FoerAntalStk > 0 && resultat.FoerBiomasseKg > 0
            ? resultat.FoerBiomasseKg * 1000 / resultat.FoerAntalStk
            : null;
        decimal? afvigelse = beregnet is { } b ? Rund((maalt - b) / b * 100, 1) : null;
        var efterKg = dam.BiomassKg ?? 0;

        int? dage = null;
        decimal? tilvaekst = null, sgr = null;
        if (forrige is { GnsVaegtGr: { } w1 })
        {
            dage = vejning.Dato.DayNumber - forrige.Dato.DayNumber;
            tilvaekst = Rund((maalt - w1) / dage.Value, 2);
            sgr = Rund((decimal)((Math.Log((double)maalt) - Math.Log((double)w1)) / dage.Value * 100), 2);
        }

        var besked = afvigelse switch
        {
            null => string.Create(Dansk, $"Dammens biomasse er sat til {efterKg:0.###} kg ud fra prøven."),
            { } a when Math.Abs(a) < PasserPct => string.Create(Dansk, $"Vejningen passer med det beregnede ({Fortegn(a)} %)."),
            { } a => string.Create(Dansk, $"Fiskene er {Math.Abs(a):0.#} % {(a > 0 ? "tungere" : "lettere")} end beregnet. ")
                + string.Create(Dansk, $"Biomassen er rettet fra {resultat.FoerBiomasseKg:0.###} til {efterKg:0.###} kg."),
        };
        if (afvigelse is { } stor && Math.Abs(stor) >= StorAfvigelsePct)
        {
            besked += " Det er en stor afvigelse: tjek antallet af fisk i dammen, og at prøven er repræsentativ.";
        }
        if (tilvaekst is < 0)
        {
            besked += " Fiskene vejer mindre end ved sidste prøvevejning.";
        }

        return new ProevevejningResultat(dam, Rund(maalt, 2), beregnet is { } x ? Rund(x, 2) : null, afvigelse,
            resultat.FoerBiomasseKg, efterKg, forrige?.Dato, forrige?.GnsVaegtGr is { } f ? Rund(f, 2) : null,
            dage, tilvaekst, sgr, besked);
    }

    private static readonly System.Globalization.CultureInfo Dansk = System.Globalization.CultureInfo.GetCultureInfo("da-DK");

    private static string Fortegn(decimal value) =>
        value > 0 ? string.Create(Dansk, $"+{value:0.#}") : string.Create(Dansk, $"{value:0.#}");

    private static ValidationException Aendret(string field) => new(new Dictionary<string, string[]>
    {
        [field] = ["Dammen er blevet ændret imens. Luk vinduet, og prøv igen."],
    });

    private void ValiderDato(DateOnly? dato, Action<string, string> error)
    {
        if (dato is null) error("dato", "Dato skal udfyldes.");
        else if (dato > Idag()) error("dato", "Datoen kan ikke ligge i fremtiden.");
    }

    private DateOnly Idag() => DateOnly.FromDateTime(timeProvider.GetLocalNow().DateTime);

    private static string? ValiderNote(string? value, Action<string, string> error)
    {
        var note = Clean(value);
        if (note is { Length: > MaxNoteLength }) error("note", $"Noten må højst være {MaxNoteLength} tegn.");
        return note;
    }

    /// <summary>
    /// Works out how many fish and how many kg leave a pond, from a count, a weight or both.
    /// With only one, the other comes from the pond's current average weight; taking every fish takes all the weight.
    /// Reports problems through <paramref name="error"/> and returns zeros if the input is not usable.
    /// </summary>
    public static (int AntalStk, decimal BiomasseKg) BeregnUdtag(Dam dam, int? antalStk, decimal? biomasseKg, Action<string, string> error)
    {
        var fisk = dam.FishAmount ?? 0;
        var vaegt = dam.BiomassKg ?? 0;
        if (fisk <= 0)
        {
            error("antalStk", "Dammen er tom.");
            return (0, 0);
        }

        if (antalStk is null && biomasseKg is null)
        {
            error("antalStk", "Angiv antal stk., kg eller begge.");
            return (0, 0);
        }

        var ok = true;
        if (antalStk is { } stk)
        {
            if (stk < 1) { error("antalStk", "Antal stk. skal være mindst 1."); ok = false; }
            else if (stk > fisk) { error("antalStk", $"Dammen har kun {fisk} fisk."); ok = false; }
        }

        if (biomasseKg is { } kg)
        {
            if (kg <= 0) { error("biomasseKg", "Vægten skal være større end 0."); ok = false; }
            else if (Decimals(kg) > 3) { error("biomasseKg", "Vægten må højst have 3 decimaler."); ok = false; }
            else if (kg > vaegt) { error("biomasseKg", $"Dammen vejer kun {vaegt:0.###} kg."); ok = false; }
        }

        if (!ok) return (0, 0);

        var gns = dam.AvgWeightGr ?? vaegt * 1000m / fisk;
        int antal;
        decimal biomasse;
        if (antalStk is { } a && biomasseKg is { } b)
        {
            (antal, biomasse) = (a, b);
        }
        else if (antalStk is { } n)
        {
            antal = n;
            biomasse = n == fisk ? vaegt : Math.Round(n * gns / 1000m, 3, MidpointRounding.AwayFromZero);
            if (biomasse == 0)
            {
                error("antalStk", "Fiskene vejer tilsammen under 1 g. Det er for lidt til at registrere.");
                return (0, 0);
            }
        }
        else
        {
            biomasse = biomasseKg!.Value;
            if (biomasse == vaegt)
            {
                antal = fisk;
            }
            else
            {
                var beregnet = Math.Round(biomasse * 1000m / gns, 0, MidpointRounding.AwayFromZero);
                if (beregnet < 1)
                {
                    error("biomasseKg", "Det svarer til under 1 fisk. Tjek vægten.");
                    return (0, 0);
                }

                if (beregnet >= fisk)
                {
                    error("biomasseKg", $"Det svarer til alle {fisk} fisk, men ikke hele vægten. Angiv også antal stk.");
                    return (0, 0);
                }

                antal = (int)beregnet;
            }
        }

        if (antal < fisk && biomasse >= vaegt)
        {
            error("biomasseKg", "Der skal være vægt tilbage, når der er fisk tilbage.");
            return (0, 0);
        }

        return (antal, biomasse);
    }

    private static bool HarAndenArt(Dam dam, int fiskeartId) =>
        dam.FishAmount > 0 && dam.FiskeartId is { } current && current != fiskeartId;

    /// <summary>
    /// Works out count and total kg from two of: count, average weight (g), total kg.
    /// Reports problems through <paramref name="error"/> and returns zeros if the input is not usable.
    /// </summary>
    public static (int AntalStk, decimal BiomasseKg) BeregnFisk(TilfoejFiskRequest request, Action<string, string> error)
    {
        var givet = new[] { request.AntalStk is not null, request.GnsVaegtGr is not null, request.BiomasseKg is not null }.Count(g => g);
        if (givet < 2)
        {
            error(request.GnsVaegtGr is null ? "gnsVaegtGr" : "antalStk",
                "Angiv gennemsnitsvægt og enten antal stk. eller samlet vægt.");
            return (0, 0);
        }

        if (givet == 3)
        {
            error("biomasseKg", "Angiv kun to af de tre tal. Programmet regner det tredje ud.");
            return (0, 0);
        }

        var ok = true;
        if (request.AntalStk is { } stk && stk < 1) { error("antalStk", "Antal stk. skal være mindst 1."); ok = false; }
        if (request.GnsVaegtGr is { } g)
        {
            if (g <= 0) { error("gnsVaegtGr", "Gennemsnitsvægten skal være større end 0."); ok = false; }
            else if (g > MaxWeightGr) { error("gnsVaegtGr", "Gennemsnitsvægten er for stor."); ok = false; }
            else if (Decimals(g) > 2) { error("gnsVaegtGr", "Gennemsnitsvægten må højst have 2 decimaler."); ok = false; }
        }

        if (request.BiomasseKg is { } kg)
        {
            if (kg <= 0) { error("biomasseKg", "Samlet vægt skal være større end 0."); ok = false; }
            else if (kg > MaxKg) { error("biomasseKg", "Samlet vægt er for stor."); ok = false; }
            else if (Decimals(kg) > 3) { error("biomasseKg", "Samlet vægt må højst have 3 decimaler."); ok = false; }
        }

        if (!ok) return (0, 0);

        if (request.AntalStk is { } antal && request.BiomasseKg is { } samlet)
        {
            return (antal, samlet);
        }

        var gns = request.GnsVaegtGr!.Value;
        if (request.AntalStk is { } n)
        {
            var beregnetKg = Math.Round(n * gns / 1000m, 3, MidpointRounding.AwayFromZero);
            if (beregnetKg == 0)
            {
                error("antalStk", "Fiskene vejer tilsammen under 1 g. Det er for lidt til at registrere.");
                return (0, 0);
            }

            return (n, beregnetKg);
        }

        var beregnetAntal = Math.Round(request.BiomasseKg!.Value * 1000m / gns, 0, MidpointRounding.AwayFromZero);
        if (beregnetAntal < 1)
        {
            error("biomasseKg", "Det giver under 1 fisk. Tjek vægtene.");
            return (0, 0);
        }

        if (beregnetAntal > int.MaxValue)
        {
            error("biomasseKg", "Det giver for mange fisk. Tjek vægtene.");
            return (0, 0);
        }

        return ((int)beregnetAntal, request.BiomasseKg.Value);
    }
}
