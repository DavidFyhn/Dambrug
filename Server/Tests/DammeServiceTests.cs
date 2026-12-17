using DataAccess;
using Service;

namespace Tests;

public class DammeServiceTests
{
    private static readonly DateTimeOffset Updated = new(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);

    private sealed class FakeDammeRepository(List<Dam> damme) : IDammeRepository
    {
        public int? RequestedDambrugId { get; private set; }
        public DamUpdate? LastUpdate { get; private set; }
        public (int FarmId, DamUpdate Input)? LastCreate { get; private set; }
        public Rettelse? LastRettelse { get; private set; }
        public FiskTilfoejelse? LastFisk { get; private set; }
        public FiskFjernelse? LastFjern { get; private set; }
        public (int Fra, int Til, FiskFlytning Fisk)? LastFlyt { get; private set; }

        public Task<List<Dam>> GetByDambrugAsync(int dambrugId, CancellationToken cancellationToken = default)
        {
            RequestedDambrugId = dambrugId;
            return Task.FromResult(damme);
        }

        public Task<Dam> CreateAsync(int dambrugId, DamUpdate update, Rettelse rettelse, CancellationToken cancellationToken = default)
        {
            LastCreate = (dambrugId, update);
            LastRettelse = rettelse;
            decimal? weight = update.FishAmount > 0 ? update.BiomassKg * 1000 / update.FishAmount : null;
            return Task.FromResult(new Dam(8, update.Tank, update.Status, update.FishAmount, weight,
                update.BiomassKg, update.TempC, update.FeedFedKg, update.FoderId, null, update.Feeder, update.Pipe, Updated));
        }

        public Task<Dam?> UpdateAsync(int dambrugId, int damId, DamUpdate update, Rettelse rettelse, CancellationToken cancellationToken = default)
        {
            LastUpdate = update;
            LastRettelse = rettelse;
            var existing = damme.SingleOrDefault(d => d.Id == damId);
            return Task.FromResult(existing is null ? null : existing with
            {
                Tank = update.Tank,
                Status = update.Status,
                FishAmount = update.FishAmount,
                BiomassKg = update.BiomassKg,
                TempC = update.TempC,
                FeedFedKg = update.FeedFedKg,
                FoderId = update.FoderId,
                Feeder = update.Feeder,
                Pipe = update.Pipe,
            });
        }

        public Task<Dam?> GetByIdAsync(int dambrugId, int damId, CancellationToken cancellationToken = default) =>
            Task.FromResult(damme.SingleOrDefault(d => d.Id == damId));

        public Task<Dam?> AddFishAsync(int dambrugId, int damId, FiskTilfoejelse fisk, CancellationToken cancellationToken = default)
        {
            LastFisk = fisk;
            var existing = damme.SingleOrDefault(d => d.Id == damId);
            if (existing is null || (existing.FishAmount > 0 && existing.FiskeartId is { } art && art != fisk.FiskeartId))
            {
                return Task.FromResult<Dam?>(null);
            }

            var antal = (existing.FishAmount ?? 0) + fisk.AntalStk;
            var kg = (existing.BiomassKg ?? 0) + fisk.BiomasseKg;
            return Task.FromResult<Dam?>(existing with
            {
                FishAmount = antal,
                BiomassKg = kg,
                AvgWeightGr = kg * 1000 / antal,
                FiskeartId = fisk.FiskeartId,
                Fiskeart = Arter[fisk.FiskeartId],
            });
        }

        public Task<Dam?> RemoveFishAsync(int dambrugId, int damId, FiskFjernelse fisk, CancellationToken cancellationToken = default)
        {
            LastFjern = fisk;
            var existing = damme.SingleOrDefault(d => d.Id == damId);
            return Task.FromResult(existing is null ? null : TagUd(existing, fisk.AntalStk, fisk.BiomasseKg));
        }

        public (List<int> DamIds, decimal? TempC, int? FoderId)? LastFoderOgTemp { get; private set; }

        public Task<int> SetFoderOgTempAsync(int dambrugId, IReadOnlyCollection<int> damIds, decimal? tempC, int? foderId,
            CancellationToken cancellationToken = default)
        {
            LastFoderOgTemp = (damIds.ToList(), tempC, foderId);
            var updated = 0;
            for (var i = 0; i < damme.Count; i++)
            {
                if (!damIds.Contains(damme[i].Id)) continue;
                damme[i] = damme[i] with { TempC = tempC ?? damme[i].TempC, FoderId = foderId ?? damme[i].FoderId };
                updated++;
            }
            return Task.FromResult(updated);
        }

        public Proevevejning? LastVejning { get; private set; }
        public int? LastDelete { get; private set; }

        /// <summary>Like the SQL: only deletes a pond without fish.</summary>
        public Task<bool> DeleteAsync(int dambrugId, int damId, CancellationToken cancellationToken = default)
        {
            LastDelete = damId;
            return Task.FromResult(damme.RemoveAll(d => d.Id == damId && (d.FishAmount ?? 0) == 0) > 0);
        }

        /// <summary>Like the SQL: biomass = fish count × sample kg / sample count, rounded to 3 decimals.</summary>
        public Task<VejningResultat?> WeighAsync(int dambrugId, int damId, Proevevejning vejning, CancellationToken cancellationToken = default)
        {
            LastVejning = vejning;
            var existing = damme.SingleOrDefault(d => d.Id == damId);
            var fisk = existing?.FishAmount ?? 0;
            if (existing is null || fisk < vejning.AntalStk) return Task.FromResult<VejningResultat?>(null);

            var kg = Math.Round(fisk * vejning.BiomasseKg / vejning.AntalStk, 3, MidpointRounding.AwayFromZero);
            if (kg == 0) return Task.FromResult<VejningResultat?>(null);
            return Task.FromResult<VejningResultat?>(new VejningResultat(
                existing with { BiomassKg = kg, AvgWeightGr = kg * 1000 / fisk }, fisk, existing.BiomassKg ?? 0));
        }

        public Task<(Dam Fra, Dam Til)?> MoveFishAsync(int dambrugId, int fraDamId, int tilDamId, FiskFlytning fisk,
            CancellationToken cancellationToken = default)
        {
            LastFlyt = (fraDamId, tilDamId, fisk);
            var fra = damme.SingleOrDefault(d => d.Id == fraDamId);
            var til = damme.SingleOrDefault(d => d.Id == tilDamId);
            if (fra is null || til is null || TagUd(fra, fisk.AntalStk, fisk.BiomasseKg) is not { } nyFra) return Task.FromResult<(Dam, Dam)?>(null);
            if (til.FishAmount > 0 && til.FiskeartId is { } t && fra.FiskeartId is { } f && t != f) return Task.FromResult<(Dam, Dam)?>(null);

            var antal = (til.FishAmount ?? 0) + fisk.AntalStk;
            var kg = (til.BiomassKg ?? 0) + fisk.BiomasseKg;
            var nyTil = til with
            {
                FishAmount = antal,
                BiomassKg = kg,
                AvgWeightGr = kg * 1000 / antal,
                FiskeartId = til.FishAmount > 0 ? til.FiskeartId ?? fra.FiskeartId : fra.FiskeartId,
                Fiskeart = til.FishAmount > 0 ? til.Fiskeart ?? fra.Fiskeart : fra.Fiskeart,
            };
            return Task.FromResult<(Dam, Dam)?>((nyFra, nyTil));
        }
    }

    // Same rules as the SQL: never more fish than there are, never fish left without weight.
    private static Dam? TagUd(Dam dam, int antal, decimal kg)
    {
        var fisk = dam.FishAmount ?? 0;
        var vaegt = dam.BiomassKg ?? 0;
        if (fisk < antal || (fisk != antal && vaegt <= kg)) return null;
        var nyAntal = fisk - antal;
        var nyVaegt = nyAntal == 0 ? 0 : vaegt - kg;
        return dam with { FishAmount = nyAntal, BiomassKg = nyVaegt, AvgWeightGr = nyAntal == 0 ? null : nyVaegt * 1000 / nyAntal };
    }

    private static readonly Dictionary<int, string> Arter = new() { [1] = "Regnbueørred", [2] = "Laks" };

    private sealed class FakeFiskeartRepository : IFiskeartRepository
    {
        public Task<List<Fiskeart>> GetAllAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Arter.Select(a => new Fiskeart(a.Key, a.Value)).ToList());

        public Task<Fiskeart?> GetByIdAsync(int id, CancellationToken cancellationToken = default) =>
            Task.FromResult(Arter.TryGetValue(id, out var navn) ? new Fiskeart(id, navn) : null);
    }

    private sealed class FakeHaendelseRepository(params Haendelse[] rows) : IHaendelseRepository
    {
        public Task<List<Haendelse>> GetForDamAsync(int dambrugId, int damId, CancellationToken cancellationToken = default) =>
            Task.FromResult(rows.Where(h => h.DamId == damId).ToList());

        public Task<List<DoedeDag>> GetDoedeAsync(int dambrugId, DateOnly fra, DateOnly til, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    /// <summary>A clock fixed at 14 December 2026, noon UTC.</summary>
    private sealed class FixedTime : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    private static readonly DateOnly Today = new(2026, 12, 14);

    private sealed class FakeFoderRepository(params int[] ids) : IFoderRepository
    {
        public Task<List<Foder>> GetAllAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(ids.Select(id => new Foder(id, $"Foder {id}", null, null)).ToList());

        public Task<bool> ExistsAsync(int id, CancellationToken cancellationToken = default) =>
            Task.FromResult(ids.Contains(id));
    }

    private sealed class FakeFcrRepository(params FcrPoint[] points) : IFcrRepository
    {
        public Task<List<FcrPoint>> GetCurveAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(points.ToList());
    }

    private sealed class FakeAnbefalingRepository(params FoderAnbefaling[] rows) : IFoderAnbefalingRepository
    {
        public Task<List<FoderAnbefaling>> GetForFoderAsync(IReadOnlyCollection<int> foderIds, CancellationToken cancellationToken = default) =>
            Task.FromResult(rows.Where(r => foderIds.Contains(r.FoderId)).ToList());
    }

    // Two points from the real FCR curve (Best Practice): 0.75 at 50 g and 0.81 at 100 g.
    private static readonly FcrPoint[] Curve = [new(50m, 0.68m, 0.75m), new(100m, 0.74m, 0.81m)];

    // Feed 1 at 50-60 g, from the real table: 1.14 % at 10 °C and 1.32 % at 12 °C.
    private static readonly FoderAnbefaling[] Tabel =
    [
        new(1, 50m, 60m, 3m, 10m, 1.14m),
        new(1, 50m, 60m, 3m, 12m, 1.32m),
    ];

    // 1000 fish x 55 g = 55 kg biomass at 11 °C, fed with feed 1.
    private static Dam SampleDam(int id = 7) =>
        new(id, "T1", "active", 1000, 55m, 55m, 11m, 4.5m, 1, "Foder 1", "F1", "P2", Updated);

    private static UpdateDamRequest ValidRequest() =>
        new("T1", "active", 1000, 250m, 11.5m, 3.2m, 1, "F1", "P2");

    private static DammeService CreateService(FakeDammeRepository repository, params Haendelse[] historik) =>
        CreateService(repository, null, historik);

    private static DammeService CreateService(FakeDammeRepository repository, DateOnly? fodretTil, params Haendelse[] historik) =>
        new(repository, new FakeFoderRepository(1), new FakeFcrRepository(Curve), new FakeAnbefalingRepository(Tabel),
            new FakeFiskeartRepository(), new FakeHaendelseRepository(historik), new FakeIndstillinger(7, fodretTil), new FixedTime());

    private static (decimal? Pct, decimal? PilleMm, decimal? FoderKg, decimal? TilvaekstKg, string? Besked) Forslag(Dam dam) =>
        DammeService.Forslag(
            dam,
            new FcrCurve(Curve.Select(p => (p.VaegtGr, p.FcrBestPractice))),
            new Dictionary<int, FoderTabel> { [1] = new FoderTabel(Tabel) });

    [Fact]
    public async Task ReturnsDammeWithFeedSuggestion()
    {
        var repository = new FakeDammeRepository([SampleDam()]);

        var result = await CreateService(repository).GetForDambrugAsync(3);

        Assert.Equal(3, repository.RequestedDambrugId);
        var dam = Assert.Single(result);
        // FCR at 55 g = 0.75 + 0.06 x 5/50 = 0.756 -> 0.76.
        // 11 °C is halfway between 1.14 and 1.32 -> 1.23 %. Feed = 55 kg x 1.23 % = 0.6765 kg -> 0.68.
        // Expected growth = 0.6765 / 0.756 = 0.8948 kg -> 0.89.
        Assert.Equal(
            new DamDto(7, "T1", "active", 1000, 55m, 55m, 11m, 4.5m, 1, "Foder 1", "F1", "P2", Updated,
                0.76m, 1.23m, 3m, 0.68m, 0.89m, null),
            dam);
    }

    [Fact]
    public void NoSuggestionAndNoMessageForEmptyPond()
    {
        var forslag = Forslag(SampleDam() with { FishAmount = 0, AvgWeightGr = null, BiomassKg = 0m });

        Assert.Equal((null, null, null, null, null), forslag);
    }

    [Fact]
    public void AsksForFeedTypeWhenMissing()
    {
        var forslag = Forslag(SampleDam() with { FoderId = null });

        Assert.Null(forslag.FoderKg);
        Assert.Contains("fodertype", forslag.Besked);
    }

    [Fact]
    public void AsksForTemperatureWhenMissing()
    {
        var forslag = Forslag(SampleDam() with { TempC = null });

        Assert.Null(forslag.FoderKg);
        Assert.Contains("temperaturen", forslag.Besked);
    }

    [Fact]
    public void ExplainsWhenFishDoNotFitTheFeed()
    {
        var forslag = Forslag(SampleDam() with { AvgWeightGr = 250m, BiomassKg = 250m });

        Assert.Null(forslag.FoderKg);
        Assert.Contains("passer ikke til foderet", forslag.Besked);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task RejectsInvalidDambrugId(int dambrugId)
    {
        var service = CreateService(new FakeDammeRepository([]));

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.GetForDambrugAsync(dambrugId));
    }

    [Fact]
    public async Task CreateSavesToTheSelectedFarmAndReturnsTheFeedingSuggestion()
    {
        var repository = new FakeDammeRepository([]);
        var request = new UpdateDamRequest("  T8 ", "active", 1000, 55m, 11m, 0m, 1, null, null);

        var result = await CreateService(repository).CreateAsync(3, request);

        Assert.Equal((3, new DamUpdate("T8", "active", 1000, 55m, 11m, 0m, 1, null, null)), repository.LastCreate!.Value);
        Assert.Equal(8, result.Id);
        Assert.Equal(0.68m, result.FoderForslagKg);
    }

    [Fact]
    public async Task CreateAllowsAnEmptyPondWithoutFeedTypeOrTemperature()
    {
        var repository = new FakeDammeRepository([]);
        var request = new UpdateDamRequest("T8", "active", 0, 0m, null, 0m, null, null, null);

        var result = await CreateService(repository).CreateAsync(3, request);

        Assert.Equal("T8", result.Tank);
        Assert.Equal(0, result.FishAmount);
        Assert.Null(result.FoderForslagKg);
    }

    [Theory]
    [MemberData(nameof(InvalidRequests))]
    public async Task CreateRejectsInvalidInput(UpdateDamRequest request, string field)
    {
        var repository = new FakeDammeRepository([]);

        var error = await Assert.ThrowsAsync<ValidationException>(() => CreateService(repository).CreateAsync(3, request));

        Assert.Contains(field, error.Errors.Keys);
        Assert.Null(repository.LastCreate);
    }

    [Fact]
    public async Task UpdateSavesTrimmedValuesAndReturnsUpdatedDam()
    {
        var repository = new FakeDammeRepository([SampleDam()]);
        var request = ValidRequest() with { Tank = "  T9 ", Feeder = "   ", Pipe = " P3 " };

        var result = await CreateService(repository).UpdateAsync(3, 7, request);

        Assert.NotNull(result);
        Assert.Equal("T9", result.Tank);
        Assert.Equal(new DamUpdate("T9", "active", 1000, 250m, 11.5m, 3.2m, 1, null, "P3"), repository.LastUpdate);
    }

    [Fact]
    public async Task UpdateReturnsNullWhenDamDoesNotExist()
    {
        var result = await CreateService(new FakeDammeRepository([])).UpdateAsync(3, 99, ValidRequest());

        Assert.Null(result);
    }

    public static TheoryData<UpdateDamRequest, string> InvalidRequests => new()
    {
        { ValidRequest() with { Tank = " " }, "tank" },
        { ValidRequest() with { Status = null }, "status" },
        { ValidRequest() with { FishAmount = -1 }, "fishAmount" },
        { ValidRequest() with { BiomassKg = -0.5m }, "biomassKg" },
        { ValidRequest() with { BiomassKg = 1.2345m }, "biomassKg" },
        { ValidRequest() with { FishAmount = 0, BiomassKg = 10m }, "biomassKg" },
        { ValidRequest() with { FeedFedKg = -1m }, "feedFedKg" },
        { ValidRequest() with { TempC = 1000m }, "tempC" },
        { ValidRequest() with { TempC = 10.123m }, "tempC" },
        { ValidRequest() with { FoderId = 42 }, "foderId" },
    };

    [Theory]
    [MemberData(nameof(InvalidRequests))]
    public async Task UpdateRejectsInvalidInput(UpdateDamRequest request, string field)
    {
        var repository = new FakeDammeRepository([SampleDam()]);

        var exception = await Assert.ThrowsAsync<ValidationException>(
            () => CreateService(repository).UpdateAsync(3, 7, request));

        Assert.Contains(field, exception.Errors.Keys);
        Assert.Null(repository.LastUpdate);
    }

    [Fact]
    public async Task UpdateAllowsTrailingZerosEmptyPondAndNoTemperatureOrFoder()
    {
        var repository = new FakeDammeRepository([SampleDam()]);
        var request = ValidRequest() with { FishAmount = 0, BiomassKg = 0.000m, FeedFedKg = 2.5000m, TempC = null, FoderId = null };

        var result = await CreateService(repository).UpdateAsync(3, 7, request);

        Assert.NotNull(result);
    }

    // ---- Rettelse (manual edit of count or biomass) ----

    [Fact]
    public async Task UpdatePassesTodayAndTrimmedNoteForTheRettelse()
    {
        var repository = new FakeDammeRepository([SampleDam()]);

        await CreateService(repository).UpdateAsync(3, 7, ValidRequest() with { FishAmount = 990, Note = "  Optalt igen  " });

        Assert.Equal(new Rettelse(Today, "Optalt igen"), repository.LastRettelse);
    }

    [Fact]
    public async Task CreatePassesTodayAndNoNoteForTheRettelse()
    {
        var repository = new FakeDammeRepository([]);

        await CreateService(repository).CreateAsync(3, ValidRequest() with { Note = "   " });

        Assert.Equal(new Rettelse(Today, null), repository.LastRettelse);
    }

    [Fact]
    public async Task UpdateRejectsTooLongNote()
    {
        var repository = new FakeDammeRepository([SampleDam()]);

        var error = await Assert.ThrowsAsync<ValidationException>(
            () => CreateService(repository).UpdateAsync(3, 7, ValidRequest() with { Note = new string('x', 501) }));

        Assert.Contains("note", error.Errors.Keys);
        Assert.Null(repository.LastUpdate);
    }

    [Fact]
    public async Task HistorikShowsRettelseWithBeforeAndAfterAndNoAverageWhenEmptied()
    {
        var created = new DateTimeOffset(2026, 12, 14, 9, 0, 0, TimeSpan.Zero);
        var service = CreateService(new FakeDammeRepository([SampleDam()]),
            new Haendelse(5, 7, HaendelseType.Rettelse, Today, 1, "Regnbueørred", 0, 0m, null, "Tømt", created,
                FraAntalStk: 1000, FraBiomasseKg: 55m));

        var row = Assert.Single((await service.GetHistorikAsync(3, 7))!);

        Assert.Equal(new HaendelseDto(5, HaendelseType.Rettelse, Today, "Regnbueørred", 0, 0m, null, "Tømt", created,
            FraAntalStk: 1000, FraBiomasseKg: 55m), row);
    }

    // ---- Tilføj fisk ----

    private static TilfoejFiskRequest Indkoeb(int? antal = 500, decimal? gns = 50m, decimal? kg = null) =>
        new(HaendelseType.Indkoeb, Today, 1, antal, gns, kg, "  Fra leverandør A  ");

    [Fact]
    public async Task TilfoejFiskWithCountAndAverageWorksOutKg()
    {
        var repository = new FakeDammeRepository([SampleDam()]);

        var result = await CreateService(repository).TilfoejFiskAsync(3, 7, Indkoeb(antal: 500, gns: 50m));

        // 500 fish x 50 g = 25 kg. Note is trimmed.
        Assert.Equal(new FiskTilfoejelse(HaendelseType.Indkoeb, Today, 1, 500, 25m, "Fra leverandør A"), repository.LastFisk);
        Assert.NotNull(result);
        Assert.Equal(1500, result.FishAmount);
        Assert.Equal(80m, result.BiomassKg);
        Assert.Equal("Regnbueørred", result.Fiskeart);
    }

    [Fact]
    public async Task TilfoejFiskWithKgAndAverageWorksOutCount()
    {
        var repository = new FakeDammeRepository([SampleDam()]);

        await CreateService(repository).TilfoejFiskAsync(3, 7, Indkoeb(antal: null, gns: 50m, kg: 25m));

        Assert.Equal(500, repository.LastFisk!.AntalStk);
        Assert.Equal(25m, repository.LastFisk.BiomasseKg);
    }

    [Fact]
    public async Task TilfoejFiskWithCountAndKgKeepsBoth()
    {
        var repository = new FakeDammeRepository([SampleDam()]);

        await CreateService(repository).TilfoejFiskAsync(3, 7, Indkoeb(antal: 300, gns: null, kg: 12.5m));

        Assert.Equal((300, 12.5m), (repository.LastFisk!.AntalStk, repository.LastFisk.BiomasseKg));
    }

    [Fact]
    public async Task HatchingIntoEmptyPondIsAllowed()
    {
        var empty = SampleDam() with { FishAmount = 0, BiomassKg = 0m, AvgWeightGr = null, FiskeartId = 2, Fiskeart = "Laks" };
        var repository = new FakeDammeRepository([empty]);
        var request = Indkoeb(antal: 20000, gns: 0.2m) with { Type = HaendelseType.Klaekning };

        var result = await CreateService(repository).TilfoejFiskAsync(3, 7, request);

        // 20000 x 0.2 g = 4 kg. The empty pond takes the new species.
        Assert.Equal(4m, repository.LastFisk!.BiomasseKg);
        Assert.Equal("Regnbueørred", result!.Fiskeart);
    }

    [Fact]
    public async Task TilfoejFiskRejectsAnotherSpeciesInAPondWithFish()
    {
        var repository = new FakeDammeRepository([SampleDam() with { FiskeartId = 2, Fiskeart = "Laks" }]);

        var error = await Assert.ThrowsAsync<ValidationException>(
            () => CreateService(repository).TilfoejFiskAsync(3, 7, Indkoeb()));

        Assert.Contains("Laks", error.Errors["fiskeartId"][0]);
        Assert.Null(repository.LastFisk);
    }

    [Fact]
    public async Task TilfoejFiskReturnsNullForUnknownPond()
    {
        var result = await CreateService(new FakeDammeRepository([])).TilfoejFiskAsync(3, 99, Indkoeb());

        Assert.Null(result);
    }

    public static TheoryData<TilfoejFiskRequest, string> InvalidFisk => new()
    {
        { Indkoeb() with { Type = "salg" }, "type" },
        { Indkoeb() with { Type = null }, "type" },
        { Indkoeb() with { Dato = null }, "dato" },
        { Indkoeb() with { Dato = Today.AddDays(1) }, "dato" },
        { Indkoeb() with { FiskeartId = null }, "fiskeartId" },
        { Indkoeb() with { FiskeartId = 99 }, "fiskeartId" },
        { Indkoeb() with { Note = new string('x', 501) }, "note" },
        { Indkoeb(antal: null, gns: 50m, kg: null), "antalStk" },      // only one number
        { Indkoeb(antal: 500, gns: null, kg: null), "gnsVaegtGr" },    // only one number
        { Indkoeb(antal: 500, gns: 50m, kg: 25m), "biomasseKg" },      // all three
        { Indkoeb(antal: 0, gns: 50m), "antalStk" },
        { Indkoeb(antal: 500, gns: 0m), "gnsVaegtGr" },
        { Indkoeb(antal: 500, gns: 50.123m), "gnsVaegtGr" },
        { Indkoeb(antal: null, gns: 50m, kg: 1.2345m), "biomasseKg" },
        { Indkoeb(antal: 1, gns: 0.1m), "antalStk" },                  // 0.1 g in total rounds to 0 kg
        { Indkoeb(antal: null, gns: 500m, kg: 0.001m), "biomasseKg" }, // 1 g at 500 g each is under 1 fish
    };

    [Theory]
    [MemberData(nameof(InvalidFisk))]
    public async Task TilfoejFiskRejectsInvalidInput(TilfoejFiskRequest request, string field)
    {
        var repository = new FakeDammeRepository([SampleDam()]);

        var error = await Assert.ThrowsAsync<ValidationException>(
            () => CreateService(repository).TilfoejFiskAsync(3, 7, request));

        Assert.Contains(field, error.Errors.Keys);
        Assert.Null(repository.LastFisk);
    }

    [Fact]
    public async Task TilfoejFiskAllowsToday()
    {
        var repository = new FakeDammeRepository([SampleDam()]);

        Assert.NotNull(await CreateService(repository).TilfoejFiskAsync(3, 7, Indkoeb() with { Dato = Today }));
    }

    [Fact]
    public async Task HistorikIsNullForUnknownPondAndListsEvents()
    {
        var created = new DateTimeOffset(2026, 12, 14, 9, 0, 0, TimeSpan.Zero);
        var row = new Haendelse(1, 7, HaendelseType.Indkoeb, Today, 1, "Regnbueørred", 3, 0.5m, 166.666666m, null, created);
        var service = CreateService(new FakeDammeRepository([SampleDam()]), row);

        Assert.Null(await service.GetHistorikAsync(3, 99));
        var historik = await service.GetHistorikAsync(3, 7);
        Assert.Equal(new HaendelseDto(1, HaendelseType.Indkoeb, Today, "Regnbueørred", 3, 0.5m, 166.67m, null, created), Assert.Single(historik!));
    }

    // ---- Fjern fisk ----
    // SampleDam: 1000 fish, 55 kg, so 55 g on average.

    private static FjernFiskRequest Fjern(int? antal, decimal? kg, string type = HaendelseType.Doed) =>
        new(type, Today, antal, kg, null);

    [Theory]
    [InlineData(100, null, 100, 5.5)]     // count only: 100 x 55 g = 5.5 kg
    [InlineData(null, 11.0, 200, 11.0)]   // kg only: 11 kg / 55 g = 200 fish
    [InlineData(100, 6.0, 100, 6.0)]      // both, e.g. a weighed sale: kept as given
    [InlineData(1000, null, 1000, 55.0)]  // every fish takes all the weight
    [InlineData(null, 55.0, 1000, 55.0)]  // all the weight takes every fish
    public void BeregnUdtagWorksOutTheMissingNumber(int? antal, double? kg, int expectedAntal, double expectedKg)
    {
        var errors = new List<string>();

        var result = DammeService.BeregnUdtag(SampleDam(), antal, (decimal?)kg, (field, _) => errors.Add(field));

        Assert.Empty(errors);
        Assert.Equal((expectedAntal, (decimal)expectedKg), result);
    }

    [Fact]
    public async Task FjernFiskUpdatesPondAndRecordsEvent()
    {
        var repository = new FakeDammeRepository([SampleDam()]);

        var result = await CreateService(repository).FjernFiskAsync(3, 7, Fjern(100, 6m, HaendelseType.Salg) with { Note = " Kunde B " });

        Assert.Equal(new FiskFjernelse(HaendelseType.Salg, Today, 100, 6m, "Kunde B"), repository.LastFjern);
        Assert.Equal((900, 49m), (result!.FishAmount, result.BiomassKg));
    }

    [Fact]
    public async Task FjernAlleFiskEmptiesPond()
    {
        var repository = new FakeDammeRepository([SampleDam()]);

        var result = await CreateService(repository).FjernFiskAsync(3, 7, Fjern(1000, null));

        Assert.Equal((0, 0m), (result!.FishAmount, result.BiomassKg));
    }

    public static TheoryData<FjernFiskRequest, string> InvalidFjern => new()
    {
        { Fjern(10, null) with { Type = null }, "type" },
        { Fjern(10, null, HaendelseType.Indkoeb), "type" },
        { Fjern(10, null) with { Dato = Today.AddDays(1) }, "dato" },
        { Fjern(null, null), "antalStk" },
        { Fjern(0, null), "antalStk" },
        { Fjern(1001, null), "antalStk" },        // more fish than the pond has
        { Fjern(null, 56m), "biomasseKg" },       // more weight than the pond has
        { Fjern(null, 1.2345m), "biomasseKg" },
        { Fjern(null, 54.99m), "biomasseKg" },    // rounds to every fish but not all the weight
        { Fjern(500, 55m), "biomasseKg" },        // fish left behind without weight
        { Fjern(1, null) with { Note = new string('x', 501) }, "note" },
    };

    [Theory]
    [MemberData(nameof(InvalidFjern))]
    public async Task FjernFiskRejectsInvalidInput(FjernFiskRequest request, string field)
    {
        var repository = new FakeDammeRepository([SampleDam()]);

        var error = await Assert.ThrowsAsync<ValidationException>(() => CreateService(repository).FjernFiskAsync(3, 7, request));

        Assert.Contains(field, error.Errors.Keys);
        Assert.Null(repository.LastFjern);
    }

    [Fact]
    public async Task FjernFiskFromEmptyPondIsRejected()
    {
        var empty = SampleDam() with { FishAmount = 0, BiomassKg = 0m, AvgWeightGr = null };

        var error = await Assert.ThrowsAsync<ValidationException>(
            () => CreateService(new FakeDammeRepository([empty])).FjernFiskAsync(3, 7, Fjern(1, null)));

        Assert.Contains("tom", error.Errors["antalStk"][0]);
    }

    [Fact]
    public async Task FjernFiskReturnsNullForUnknownPond()
    {
        Assert.Null(await CreateService(new FakeDammeRepository([])).FjernFiskAsync(3, 99, Fjern(1, null)));
    }

    // ---- Flyt fisk ----

    private static Dam Oerred() => SampleDam() with { FiskeartId = 1, Fiskeart = "Regnbueørred" };

    private static Dam TomDam(int id = 8) =>
        SampleDam(id) with { Tank = "T2", FishAmount = 0, BiomassKg = 0m, AvgWeightGr = null, FiskeartId = 2, Fiskeart = "Laks" };

    private static FlytFiskRequest Flyt(int? til, int? antal = 100, decimal? kg = null) => new(til, Today, antal, kg, null);

    [Fact]
    public async Task FlytFiskMovesFishAndSpeciesToEmptyPond()
    {
        var repository = new FakeDammeRepository([Oerred(), TomDam()]);

        var result = await CreateService(repository).FlytFiskAsync(3, 7, Flyt(8, antal: 100));

        // 100 fish at 55 g = 5.5 kg move from T1 to T2. The empty T2 takes the species.
        Assert.Equal((7, 8, new FiskFlytning(Today, 100, 5.5m, null)), repository.LastFlyt);
        Assert.Equal((900, 49.5m), (result!.Fra.FishAmount, result.Fra.BiomassKg));
        Assert.Equal((100, 5.5m, "Regnbueørred"), (result.Til.FishAmount, result.Til.BiomassKg, result.Til.Fiskeart));
    }

    [Fact]
    public async Task FlytFiskRejectsTargetWithAnotherSpecies()
    {
        var laks = TomDam() with { FishAmount = 10, BiomassKg = 1m, AvgWeightGr = 100m };
        var repository = new FakeDammeRepository([Oerred(), laks]);

        var error = await Assert.ThrowsAsync<ValidationException>(() => CreateService(repository).FlytFiskAsync(3, 7, Flyt(8)));

        Assert.Contains("Laks", error.Errors["tilDamId"][0]);
        Assert.Null(repository.LastFlyt);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(7)]   // the same pond
    [InlineData(99)]  // a pond that does not exist
    public async Task FlytFiskNeedsAnotherExistingPond(int? til)
    {
        var repository = new FakeDammeRepository([Oerred(), TomDam()]);

        var error = await Assert.ThrowsAsync<ValidationException>(() => CreateService(repository).FlytFiskAsync(3, 7, Flyt(til)));

        Assert.Contains("tilDamId", error.Errors.Keys);
    }

    [Fact]
    public async Task FlytFiskChecksTheAmountLikeFjern()
    {
        var repository = new FakeDammeRepository([Oerred(), TomDam()]);

        var error = await Assert.ThrowsAsync<ValidationException>(() => CreateService(repository).FlytFiskAsync(3, 7, Flyt(8, antal: 2000)));

        Assert.Contains("antalStk", error.Errors.Keys);
    }

    [Fact]
    public async Task FlytFiskReturnsNullForUnknownSourcePond()
    {
        Assert.Null(await CreateService(new FakeDammeRepository([TomDam()])).FlytFiskAsync(3, 99, Flyt(8)));
    }

    // ---- Prøvevejning ----
    // SampleDam: 1000 fish, 55 kg, so 55 g on average.

    private static ProevevejningRequest Vejning(int? antal, decimal? kg, DateOnly? dato = null) =>
        new(dato ?? Today, antal, kg, "  Prøve fra net  ");

    private static Haendelse TidligereVejning(DateOnly dato, decimal gns) =>
        new(9, 7, HaendelseType.Proevevejning, dato, 1, "Regnbueørred", 10, gns / 100, gns, null,
            new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.Zero), FraAntalStk: 1000, FraBiomasseKg: 50m);

    [Fact]
    public async Task ProevevejningSetsBiomassFromSampleAndReportsDeviation()
    {
        var repository = new FakeDammeRepository([SampleDam()]);

        var result = await CreateService(repository).ProevevejningAsync(3, 7, Vejning(20, 1.2m));

        Assert.NotNull(result);
        Assert.Equal(new Proevevejning(Today, 20, 1.2m, "Prøve fra net"), repository.LastVejning);
        Assert.Equal(60m, result.MaaltGnsVaegtGr);
        Assert.Equal(55m, result.BeregnetGnsVaegtGr);
        Assert.Equal(9.1m, result.AfvigelsePct);       // (60 − 55) / 55 = 9.09 %
        Assert.Equal(55m, result.FoerBiomasseKg);
        Assert.Equal(60m, result.EfterBiomasseKg);     // 1000 fish × 60 g
        Assert.Equal(60m, result.Dam.BiomassKg);
        Assert.Null(result.Dage);
        Assert.Equal("Fiskene er 9,1 % tungere end beregnet. Biomassen er rettet fra 55 til 60 kg.", result.Besked);
    }

    [Fact]
    public async Task ProevevejningCloseToRecordedSaysItMatches()
    {
        var result = await CreateService(new FakeDammeRepository([SampleDam()])).ProevevejningAsync(3, 7, Vejning(20, 1.09m));

        Assert.Equal(-0.9m, result!.AfvigelsePct);     // 54.5 g against 55 g
        Assert.Equal("Vejningen passer med det beregnede (-0,9 %).", result.Besked);
    }

    [Fact]
    public async Task ProevevejningWarnsAboutLargeDeviation()
    {
        var result = await CreateService(new FakeDammeRepository([SampleDam()])).ProevevejningAsync(3, 7, Vejning(10, 0.4m));

        Assert.Equal(-27.3m, result!.AfvigelsePct);    // 40 g against 55 g
        Assert.Contains("lettere end beregnet", result.Besked);
        Assert.Contains("stor afvigelse", result.Besked);
    }

    [Fact]
    public async Task ProevevejningReportsGrowthSinceLastWeighing()
    {
        var service = CreateService(new FakeDammeRepository([SampleDam()]),
            TidligereVejning(Today.AddDays(-10), 50m), TidligereVejning(Today.AddDays(-20), 40m));

        var result = await service.ProevevejningAsync(3, 7, Vejning(20, 1.2m));

        Assert.Equal(Today.AddDays(-10), result!.ForrigeDato);
        Assert.Equal(50m, result.ForrigeGnsVaegtGr);
        Assert.Equal(10, result.Dage);
        Assert.Equal(1m, result.TilvaekstGrPrDag);     // (60 − 50) / 10 days
        Assert.Equal(1.82m, result.SgrPctPrDag);       // ln(60 / 50) / 10 × 100 = 1.823
    }

    [Fact]
    public async Task ProevevejningIgnoresWeighingOnTheSameDayForGrowth()
    {
        var service = CreateService(new FakeDammeRepository([SampleDam()]), TidligereVejning(Today, 50m));

        var result = await service.ProevevejningAsync(3, 7, Vejning(20, 1.2m));

        Assert.Null(result!.ForrigeDato);
        Assert.Null(result.SgrPctPrDag);
    }

    [Fact]
    public async Task ProevevejningInEmptyPondIsRejected()
    {
        var repository = new FakeDammeRepository([SampleDam() with { FishAmount = 0, BiomassKg = 0, AvgWeightGr = null }]);

        var error = await Assert.ThrowsAsync<ValidationException>(
            () => CreateService(repository).ProevevejningAsync(3, 7, Vejning(10, 1m)));

        Assert.Equal("Dammen har ingen fisk at veje.", error.Errors["antalStk"][0]);
        Assert.Null(repository.LastVejning);
    }

    public static TheoryData<ProevevejningRequest, string> InvalidVejninger => new()
    {
        { Vejning(null, 1m), "antalStk" },
        { Vejning(0, 1m), "antalStk" },
        { Vejning(1001, 60m), "antalStk" },
        { Vejning(10, null), "biomasseKg" },
        { Vejning(10, 0m), "biomasseKg" },
        { Vejning(10, 0.0001m), "biomasseKg" },
        { Vejning(10, 10_000m), "biomasseKg" },        // 1,000,000 g per fish
        { Vejning(1000, 0.0004m), "biomasseKg" },      // rounds to 0 kg for the pond
        { Vejning(10, 1m, Today.AddDays(1)), "dato" },
        { new ProevevejningRequest(null, 10, 1m, null), "dato" },
    };

    [Theory]
    [MemberData(nameof(InvalidVejninger))]
    public async Task ProevevejningRejectsInvalidInput(ProevevejningRequest request, string field)
    {
        var repository = new FakeDammeRepository([SampleDam()]);

        var error = await Assert.ThrowsAsync<ValidationException>(() => CreateService(repository).ProevevejningAsync(3, 7, request));

        Assert.Contains(field, error.Errors.Keys);
        Assert.Null(repository.LastVejning);
    }

    [Fact]
    public async Task ProevevejningReturnsNullForUnknownPond()
    {
        Assert.Null(await CreateService(new FakeDammeRepository([])).ProevevejningAsync(3, 99, Vejning(10, 1m)));
    }

    [Theory]
    [InlineData(-2, "Registrér fodringen til og med")]   // fed to the 12th: weighing on the 14th would skip the 13th
    [InlineData(1, "Fodringen er registreret til og med")] // fed to the 15th: the 14th is already counted
    public async Task ProevevejningMustFollowTheRegisteredFeeding(int fodretTilDage, string besked)
    {
        var repository = new FakeDammeRepository([SampleDam()]);

        var error = await Assert.ThrowsAsync<ValidationException>(
            () => CreateService(repository, Today.AddDays(fodretTilDage)).ProevevejningAsync(3, 7, Vejning(20, 1.2m)));

        Assert.StartsWith(besked, error.Errors["dato"][0]);
        Assert.Null(repository.LastVejning);
    }

    [Theory]
    [InlineData(0)]    // fed to today: the weighing is measured after today's feeding
    [InlineData(-1)]   // fed to yesterday: the weighing replaces today's growth
    public async Task ProevevejningOnTheRegisteredDayOrTheDayAfterIsAllowed(int fodretTilDage)
    {
        var result = await CreateService(new FakeDammeRepository([SampleDam()]), Today.AddDays(fodretTilDage))
            .ProevevejningAsync(3, 7, Vejning(20, 1.2m));

        Assert.NotNull(result);
    }

    // ---- Slet dam ----

    [Fact]
    public async Task SletRemovesAnEmptyPond()
    {
        var repository = new FakeDammeRepository([TomDam(7)]);

        Assert.True(await CreateService(repository).SletAsync(3, 7));
        Assert.Equal(7, repository.LastDelete);
    }

    [Fact]
    public async Task SletRefusesAPondWithFish()
    {
        var repository = new FakeDammeRepository([SampleDam()]);

        var error = await Assert.ThrowsAsync<ValidationException>(() => CreateService(repository).SletAsync(3, 7));

        Assert.Equal("Dammen har stadig fisk. Fjern eller flyt dem først.", error.Errors["dam"][0]);
        Assert.Null(repository.LastDelete);
    }

    [Fact]
    public async Task SletReturnsFalseForUnknownPond()
    {
        Assert.False(await CreateService(new FakeDammeRepository([])).SletAsync(3, 99));
    }

    // ---- Foder og temperatur for flere damme ----

    [Fact]
    public async Task SaetFoderOgTempUpdatesOnlyChosenPondsAndReturnsAll()
    {
        var repository = new FakeDammeRepository([SampleDam(7), SampleDam(8) with { FoderId = null }, SampleDam(9)]);

        var result = await CreateService(repository).SaetFoderOgTempAsync(3, new([7, 8, 8], 9.5m, 1));

        Assert.Equal([7, 8], repository.LastFoderOgTemp!.Value.DamIds);
        Assert.Equal(3, result.Count);
        Assert.All(result.Where(d => d.Id != 9), d => Assert.Equal((9.5m, 1), (d.TempC, d.FoderId)));
        Assert.Equal(11m, result.Single(d => d.Id == 9).TempC);
    }

    [Fact]
    public async Task SaetFoderOgTempWithOnlyFoderKeepsTemperature()
    {
        var repository = new FakeDammeRepository([SampleDam(7) with { FoderId = null }]);

        var result = await CreateService(repository).SaetFoderOgTempAsync(3, new([7], null, 1));

        Assert.Equal((11m, 1), (result[0].TempC, result[0].FoderId));
    }

    public static TheoryData<FoderOgTempRequest, string> InvalidFoderOgTemp => new()
    {
        { new FoderOgTempRequest([7], null, null), "tempC" },
        { new FoderOgTempRequest([], 10m, null), "damIds" },
        { new FoderOgTempRequest(null, 10m, null), "damIds" },
        { new FoderOgTempRequest([7, 99], 10m, null), "damIds" },   // 99 is not on this dambrug
        { new FoderOgTempRequest([7], 1000m, null), "tempC" },
        { new FoderOgTempRequest([7], 10.123m, null), "tempC" },
        { new FoderOgTempRequest([7], null, 42), "foderId" },
    };

    [Theory]
    [MemberData(nameof(InvalidFoderOgTemp))]
    public async Task SaetFoderOgTempRejectsInvalidInput(FoderOgTempRequest request, string field)
    {
        var repository = new FakeDammeRepository([SampleDam(7)]);

        var error = await Assert.ThrowsAsync<ValidationException>(() => CreateService(repository).SaetFoderOgTempAsync(3, request));

        Assert.Contains(field, error.Errors.Keys);
        Assert.Null(repository.LastFoderOgTemp);
    }
}
