using DataAccess;
using Service;

namespace Tests;

public class FodringsarkTests
{
    private static readonly DateOnly Today = new(2026, 12, 14);
    private static readonly DateTimeOffset Updated = new(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);

    // Best Practice FCR: 0.75 at 50 g, 0.81 at 100 g.
    private static readonly FcrCurve Curve = new([(50m, 0.75m), (100m, 0.81m)]);

    // Feed 1 at 50-60 g: 1.14 % at 10 °C and 1.32 % at 12 °C, 3 mm pellets.
    private static readonly FoderAnbefaling[] TabelRows =
    [
        new(1, 50m, 60m, 3m, 10m, 1.14m),
        new(1, 50m, 60m, 3m, 12m, 1.32m),
    ];

    private static readonly Dictionary<int, FoderTabel> Tabeller = new() { [1] = new FoderTabel(TabelRows) };

    // 1000 fish, 55 kg (55 g), 10 °C, feed 1.
    private static Dam SampleDam(int id = 7, int fisk = 1000, decimal kg = 55m) =>
        new(id, $"T{id}", "active", fisk, fisk > 0 ? kg * 1000 / fisk : null, kg, 10m, 0m, 1, "Foder 1", null, null, Updated);

    [Fact]
    public void FremskrivAddsExpectedGrowthDayByDay()
    {
        var dam = FodringsarkService.Fremskriv(SampleDam(), Curve, Tabeller, Today, 2);

        Assert.Null(dam.Besked);
        Assert.Equal(2, dam.Dage.Count);
        // Day 1: 55 kg × 1.14 % = 0.627 kg feed. FCR at 55 g = 0.756, so growth = 0.627 / 0.756 = 0.8294 kg.
        Assert.Equal(new FodringsarkDag(Today, 55m, 55m, 0.63m, 3m), dam.Dage[0]);
        // Day 2: 55.8294 kg (55.8 g) × 1.14 % = 0.6365 kg feed.
        Assert.Equal(new FodringsarkDag(Today.AddDays(1), 55.83m, 55.8m, 0.64m, 3m), dam.Dage[1]);
    }

    [Fact]
    public void FremskrivFirstDayMatchesTheFeedSuggestion()
    {
        var sheet = FodringsarkService.Fremskriv(SampleDam(), Curve, Tabeller, Today, 1);
        var forslag = DammeService.Forslag(SampleDam(), Curve, Tabeller);

        Assert.Equal(forslag.FoderKg, sheet.Dage[0].FoderKg);
    }

    [Fact]
    public void FremskrivStopsWhenFishGrowOutOfTheTable()
    {
        // 59.5 g: day 1 is in the 50-60 g range, but after a day's growth the fish weigh about 60.4 g.
        var dam = FodringsarkService.Fremskriv(SampleDam(kg: 59.5m), Curve, Tabeller, Today, 5);

        Assert.Single(dam.Dage);
        Assert.StartsWith("Fra 15. december: ", dam.Besked);
    }

    [Fact]
    public void FremskrivKeepsThePondsNumbersWhenFishAreTooSmallForTheFeed()
    {
        // 10 fish of 40 g, like a pond with fry: the table starts at 50 g, so no feed, but kilo and weight are known.
        var dam = FodringsarkService.Fremskriv(SampleDam(fisk: 10, kg: 0.4m), Curve, Tabeller, Today, 7);

        Assert.Empty(dam.Dage);
        Assert.Equal((10, 0.4m, 40m), (dam.AntalStk, dam.BiomasseKg, dam.GnsVaegtGr));
        Assert.Null(dam.PilleMm);   // no pellet size in this feed fits 40 g fish
        Assert.NotNull(dam.Besked);
    }

    [Fact]
    public void FremskrivGivesThePelletSizeWhenOnlyTheTemperatureIsOutsideTheTable()
    {
        // 55 g fits the 50-60 g range (3 mm), but the table only covers 10-12 °C.
        var dam = FodringsarkService.Fremskriv(SampleDam() with { TempC = 4m }, Curve, Tabeller, Today, 7);

        Assert.Empty(dam.Dage);
        Assert.Equal(3m, dam.PilleMm);
        Assert.Contains("Temperaturen", dam.Besked);
    }

    [Fact]
    public void FremskrivExplainsMissingFeedTypeAndTemperature()
    {
        var utenFoder = FodringsarkService.Fremskriv(SampleDam() with { FoderId = null }, Curve, Tabeller, Today, 3);
        var utenTemp = FodringsarkService.Fremskriv(SampleDam() with { TempC = null }, Curve, Tabeller, Today, 3);

        Assert.Empty(utenFoder.Dage);
        Assert.Equal("Vælg en fodertype for at få et fodringsark.", utenFoder.Besked);
        Assert.Equal((55m, 55m), (utenFoder.BiomasseKg, utenFoder.GnsVaegtGr));   // the pond's numbers now
        Assert.Empty(utenTemp.Dage);
        Assert.Equal("Angiv temperaturen for at få et fodringsark.", utenTemp.Besked);
    }

    [Fact]
    public void FremskrivWithoutCurveKeepsBiomassAndSaysSo()
    {
        var dam = FodringsarkService.Fremskriv(SampleDam(), null, Tabeller, Today, 3);

        Assert.All(dam.Dage, d => Assert.Equal(55m, d.BiomasseKg));
        Assert.Contains("FCR-kurve", dam.Besked);
    }

    [Fact]
    public async Task GetUsesTheDambrugsDaysFromTodayAndKeepsEmptyPondsWithoutDays()
    {
        var service = CreateService([SampleDam(7), SampleDam(8, fisk: 0, kg: 0) with { FoderId = null }], dage: 3);

        var sheet = await service.GetAsync(3);

        Assert.NotNull(sheet);
        Assert.Equal((Today, Today.AddDays(2), 3), (sheet.Fra, sheet.Til, sheet.Dage));
        Assert.Equal([7, 8], sheet.Damme.Select(d => d.DamId));
        Assert.Equal(3, sheet.Damme[0].Dage.Count);
        Assert.Equal((0, 0, (string?)null), (sheet.Damme[1].AntalStk, sheet.Damme[1].Dage.Count, sheet.Damme[1].Besked));
    }

    [Fact]
    public async Task GetReturnsNullForUnknownDambrug()
    {
        Assert.Null(await CreateService([], dage: null).GetAsync(3));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(32)]
    public async Task SetDageRejectsOutsideOneToThirtyOne(int? dage)
    {
        var indstillinger = new FakeIndstillinger(7);
        var service = CreateService([], indstillinger);

        var error = await Assert.ThrowsAsync<ValidationException>(() => service.SetDageAsync(3, new(dage)));

        Assert.Contains("dage", error.Errors.Keys);
        Assert.Equal(7, indstillinger.Dage);
    }

    [Fact]
    public async Task SetDageSavesTheSetting()
    {
        var indstillinger = new FakeIndstillinger(7);

        Assert.True(await CreateService([], indstillinger).SetDageAsync(3, new(14)));
        Assert.Equal(14, indstillinger.Dage);
    }

    private static FodringsarkService CreateService(List<Dam> damme, int? dage) =>
        CreateService(damme, new FakeIndstillinger(dage));

    private static FodringsarkService CreateService(List<Dam> damme, FakeIndstillinger indstillinger) =>
        new(new FakeDamme(damme), indstillinger, new FakeFcr(), new FakeAnbefalinger(), new FixedTime());

    private sealed class FakeIndstillinger(int? dage) : IDambrugIndstillingerRepository
    {
        public int? Dage { get; private set; } = dage;

        public Task<int?> GetFodringsarkDageAsync(int dambrugId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Dage);

        public Task<bool> SetFodringsarkDageAsync(int dambrugId, int dage, CancellationToken cancellationToken = default)
        {
            if (Dage is null) return Task.FromResult(false);
            Dage = dage;
            return Task.FromResult(true);
        }
    }

    /// <summary>Only listing ponds is used by the feeding sheet.</summary>
    private sealed class FakeDamme(List<Dam> damme) : IDammeRepository
    {
        public Task<List<Dam>> GetByDambrugAsync(int dambrugId, CancellationToken cancellationToken = default) => Task.FromResult(damme);
        public Task<Dam> CreateAsync(int dambrugId, DamUpdate update, Rettelse rettelse, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<Dam?> UpdateAsync(int dambrugId, int damId, DamUpdate update, Rettelse rettelse, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<Dam?> GetByIdAsync(int dambrugId, int damId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<Dam?> AddFishAsync(int dambrugId, int damId, FiskTilfoejelse fisk, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<Dam?> RemoveFishAsync(int dambrugId, int damId, FiskFjernelse fisk, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<(Dam Fra, Dam Til)?> MoveFishAsync(int dambrugId, int fraDamId, int tilDamId, FiskFlytning fisk, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<VejningResultat?> WeighAsync(int dambrugId, int damId, Proevevejning vejning, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<int> SetFoderOgTempAsync(int dambrugId, IReadOnlyCollection<int> damIds, decimal? tempC, int? foderId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private sealed class FakeFcr : IFcrRepository
    {
        public Task<List<FcrPoint>> GetCurveAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new List<FcrPoint> { new(50m, 0.68m, 0.75m), new(100m, 0.74m, 0.81m) });
    }

    private sealed class FakeAnbefalinger : IFoderAnbefalingRepository
    {
        public Task<List<FoderAnbefaling>> GetForFoderAsync(IReadOnlyCollection<int> foderIds, CancellationToken cancellationToken = default) =>
            Task.FromResult(TabelRows.Where(r => foderIds.Contains(r.FoderId)).ToList());
    }

    /// <summary>A clock fixed at 14 December 2026, noon UTC.</summary>
    private sealed class FixedTime : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }
}
