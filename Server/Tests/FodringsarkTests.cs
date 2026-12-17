using DataAccess;
using Service;

namespace Tests;

public class FodringsarkTests
{
    private static readonly DateOnly Today = FoderData.Today;

    // Best Practice FCR: 0.75 at 50 g, 0.81 at 100 g.
    private static readonly FcrCurve Curve = new([(50m, 0.75m), (100m, 0.81m)]);

    private static readonly Dictionary<int, FoderTabel> Tabeller = new() { [1] = new FoderTabel(FoderData.TabelRows) };

    private static Dam SampleDam(int id = 7, int fisk = 1000, decimal kg = 55m) => FoderData.SampleDam(id, fisk, kg);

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
    public async Task GetCarriesUnregisteredDaysForwardAsTheSheetSaid()
    {
        // Registered up to the day before yesterday: yesterday is carried forward, the sheet starts today.
        var service = CreateService([SampleDam(7)], new FakeIndstillinger(2, fodretTil: Today.AddDays(-2)));

        var sheet = await service.GetAsync(3);

        Assert.Equal((Today, Today.AddDays(1)), (sheet!.Fra, sheet.Til));
        // The same as day 2 of a sheet from yesterday: one day's growth already added.
        Assert.Equal(new FodringsarkDag(Today, 55.83m, 55.8m, 0.64m, 3m), sheet.Damme[0].Dage[0]);
        Assert.Equal(2, sheet.Damme[0].Dage.Count);
    }

    [Fact]
    public async Task GetWhenTodayIsRegisteredStartsTomorrowFromThePondsNumbers()
    {
        var service = CreateService([SampleDam(7)], new FakeIndstillinger(2, fodretTil: Today));

        var sheet = await service.GetAsync(3);

        Assert.Equal(Today.AddDays(1), sheet!.Fra);
        Assert.Equal(new FodringsarkDag(Today.AddDays(1), 55m, 55m, 0.63m, 3m), sheet.Damme[0].Dage[0]);
    }

    [Fact]
    public async Task GetAfterTheFishOutgrewTheFeedShowsTheLastKnownNumbers()
    {
        // Registered up to 10 December. 59.5 g fits 50-60 g on the 11th; on the 12th the fish are too big.
        var service = CreateService([SampleDam(7, kg: 59.5m)], new FakeIndstillinger(2, fodretTil: Today.AddDays(-4)));

        var dam = (await service.GetAsync(3))!.Damme[0];

        Assert.Empty(dam.Dage);
        Assert.Equal((59.5m, 59.5m, 3m), (dam.BiomasseKg, dam.GnsVaegtGr, dam.PilleMm));
        Assert.StartsWith("Fra 12. december: ", dam.Besked);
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

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(13)]
    public async Task SetFodringerPrDagRejectsOutsideOneToTwelve(int? fodringer)
    {
        var indstillinger = new FakeIndstillinger(7);

        var error = await Assert.ThrowsAsync<ValidationException>(
            () => CreateService([], indstillinger).SetFodringerPrDagAsync(3, new(fodringer)));

        Assert.Contains("fodringer", error.Errors.Keys);
        Assert.Equal(1, indstillinger.FodringerPrDag);
    }

    [Fact]
    public async Task FodringerPrDagIsSavedAndShownOnTheSheet()
    {
        var indstillinger = new FakeIndstillinger(7);
        var service = CreateService([SampleDam()], indstillinger);

        Assert.True(await service.SetFodringerPrDagAsync(3, new(3)));
        Assert.Equal(3, (await service.GetAsync(3))!.FodringerPrDag);
    }

    [Fact]
    public async Task SheetShowsDeathsAlreadyRegisteredOnItsDays()
    {
        var service = CreateService([SampleDam()], new FakeIndstillinger(2),
            new DoedeDag(7, Today.AddDays(-1), 5, 0.3m),   // before the sheet
            new DoedeDag(7, Today, 2, 0.11m),
            new DoedeDag(7, Today.AddDays(1), 1, 0.06m),
            new DoedeDag(7, Today.AddDays(2), 4, 0.2m));   // after the sheet

        var ark = await service.GetAsync(3);

        Assert.Equal(
            [new FodringsarkDoede(7, Today, 2, 0.11m), new FodringsarkDoede(7, Today.AddDays(1), 1, 0.06m)],
            ark!.Doede);
    }

    private static FodringsarkService CreateService(List<Dam> damme, int? dage) =>
        CreateService(damme, new FakeIndstillinger(dage));

    private static FodringsarkService CreateService(List<Dam> damme, FakeIndstillinger indstillinger, params DoedeDag[] doede) =>
        new(new FakeDamme(damme), indstillinger, new FakeFcr(), new FakeAnbefalinger(), new FakeDoede(doede), new FixedTime14Dec());
}
