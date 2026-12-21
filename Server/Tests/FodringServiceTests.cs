using DataAccess;
using Service;

namespace Tests;

/// <summary>
/// Registering the feeding sheet afterwards. SampleDam: 1000 fish, 55 kg (55 g), 10 °C, feed 1.
/// The sheet suggests 55 kg × 1.14 % = 0.63 kg; FCR at 55 g is 0.756, so 0.63 kg gives 0.833 kg growth.
/// </summary>
public class FodringServiceTests
{
    private static readonly DateOnly Today = FoderData.Today;

    private sealed record Opsaetning(FodringService Service, FakeDamme Damme, FakeIndstillinger Indstillinger, FakeFodring Fodring);

    private static Opsaetning Lav(DateOnly? fodretTil, params Dam[] damme) => Lav(fodretTil, [], damme);

    private static Opsaetning Lav(DateOnly? fodretTil, DoedeDag[] doede, params Dam[] damme)
    {
        var dammeRepo = new FakeDamme(damme.ToList());
        var indstillinger = new FakeIndstillinger(7, fodretTil);
        var fodring = new FakeFodring(dammeRepo, indstillinger);
        var service = new FodringService(dammeRepo, indstillinger, fodring, new FakeFcr(), new FakeAnbefalinger(),
            new FakeDoede(doede), new FixedTime14Dec());
        return new(service, dammeRepo, indstillinger, fodring);
    }

    [Fact]
    public async Task GetBeforeAnythingIsRegisteredStartsTodayWithTheSuggestion()
    {
        var o = Lav(null, FoderData.SampleDam(7), FoderData.SampleDam(8, fisk: 0, kg: 0));

        var dag = await o.Service.GetAsync(3);

        Assert.Equal((null, Today), (dag!.FodretTil, dag.Dato));
        var dam = Assert.Single(dag.Damme);   // only ponds with fish
        Assert.Equal((7, 0.63m, 3m), (dam.DamId, dam.ForeslaaetKg, dam.PilleMm));
    }

    [Fact]
    public async Task GetCanStartOnAnEarlierDay()
    {
        var dag = await Lav(null, FoderData.SampleDam()).Service.GetAsync(3, Today.AddDays(-6));

        Assert.Equal(Today.AddDays(-6), dag!.Dato);
    }

    [Fact]
    public async Task GetWhenEverythingIsRegisteredHasNoDay()
    {
        var dag = await Lav(Today, FoderData.SampleDam()).Service.GetAsync(3);

        Assert.Null(dag!.Dato);
    }

    [Fact]
    public async Task RegistrerDagWithoutLinesFeedsAsTheSheetSaid()
    {
        var o = Lav(Today.AddDays(-1), FoderData.SampleDam());

        var naeste = await o.Service.RegistrerDagAsync(3, new(Today, null));

        var kald = Assert.Single(o.Fodring.Kald);
        Assert.Equal((Today, (DateOnly?)Today.AddDays(-1)), (kald.Dato, kald.Forventet));
        Assert.Equal(new DamFodring(7, 0.63m, 0.63m, 0.833m, 0, 0m, null, 3m), Assert.Single(kald.Damme));
        Assert.Equal(55.833m, o.Damme.Damme[0].BiomassKg);
        Assert.Equal((Today, (DateOnly?)null), (naeste!.FodretTil, naeste.Dato));
    }

    [Fact]
    public async Task RegistrerDagUsesWhatWasFedAndTakesOutTheDead()
    {
        var o = Lav(Today.AddDays(-1), FoderData.SampleDam());

        await o.Service.RegistrerDagAsync(3, new(Today, [new(7, 0.5m, 10, null, "  Fundet ved risten  ")]));

        // 10 dead at 55 g = 0.55 kg. 0.5 kg feed / 0.756 = 0.661 kg growth.
        Assert.Equal(new DamFodring(7, 0.5m, 0.63m, 0.661m, 10, 0.55m, "Fundet ved risten", 3m), o.Fodring.Kald[0].Damme[0]);
        Assert.Equal((990, 55.111m), (o.Damme.Damme[0].FishAmount, o.Damme.Damme[0].BiomassKg));
    }

    [Fact]
    public async Task RegistrerDagKeepsTheNoteForAPondWithoutDeadFish()
    {
        var o = Lav(Today.AddDays(-1), FoderData.SampleDam());

        await o.Service.RegistrerDagAsync(3, new(Today, [new(7, null, null, null, "  Uklart vand  ")]));

        var dam = Assert.Single(o.Fodring.Kald[0].Damme);
        Assert.Equal((0, "Uklart vand"), (dam.DoedeStk, dam.Note));
    }

    [Fact]
    public async Task RegistrerDagWithNothingFedAddsNoGrowth()
    {
        var o = Lav(Today.AddDays(-1), FoderData.SampleDam());

        await o.Service.RegistrerDagAsync(3, new(Today, [new(7, 0m, null, null, null)]));

        Assert.Equal(0m, o.Fodring.Kald[0].Damme[0].TilvaekstKg);
        Assert.Equal(55m, o.Damme.Damme[0].BiomassKg);
    }

    public static TheoryData<RegistrerDagRequest, string> UgyldigeDage => new()
    {
        { new(null, null), "dato" },
        { new(Today.AddDays(1), null), "dato" },                       // the future
        { new(Today.AddDays(-1), null), "dato" },                      // not the next day (yesterday is registered)
        { new(Today, [new(99, 1m, null, null, null)]), "damme" },       // not a pond with fish here
        { new(Today, [new(7, 1m, null, null, null), new(7, 1m, null, null, null)]), "damme" },
        { new(Today, [new(7, -1m, null, null, null)]), "7.fodretKg" },
        { new(Today, [new(7, 1.2345m, null, null, null)]), "7.fodretKg" },
        { new(Today, [new(7, null, -1, null, null)]), "7.doedeStk" },
        { new(Today, [new(7, null, 1001, null, null)]), "7.doedeStk" },
        { new(Today, [new(7, null, null, 2m, null)]), "7.doedeStk" },   // kg without a count
        { new(Today, [new(7, null, 10, 60m, null)]), "7.doedeKg" },     // heavier than the pond
        { new(Today, [new(7, null, null, null, new string('x', 501))]), "7.note" },
    };

    [Theory]
    [MemberData(nameof(UgyldigeDage))]
    public async Task RegistrerDagRejectsInvalidInput(RegistrerDagRequest request, string field)
    {
        var o = Lav(Today.AddDays(-1), FoderData.SampleDam());

        var error = await Assert.ThrowsAsync<ValidationException>(() => o.Service.RegistrerDagAsync(3, request));

        Assert.Contains(field, error.Errors.Keys);
        Assert.Empty(o.Fodring.Kald);
    }

    [Fact]
    public async Task RegistrerDagWhenSomeoneElseRegisteredMeanwhileSaysSo()
    {
        var o = Lav(Today.AddDays(-1), FoderData.SampleDam());
        o.Fodring.Fejl = true;

        var error = await Assert.ThrowsAsync<ValidationException>(() => o.Service.RegistrerDagAsync(3, new(Today, null)));

        Assert.Contains("ændret imens", error.Errors["dato"][0]);
    }

    [Fact]
    public async Task RegistrerTilRegistersEveryDayAsTheSheetSaid()
    {
        var o = Lav(null, FoderData.SampleDam());

        var resultat = await o.Service.RegistrerTilAsync(3, new(Today.AddDays(-2), Today));

        Assert.Equal(3, resultat!.Dage);
        Assert.Equal([Today.AddDays(-2), Today.AddDays(-1), Today], o.Fodring.Kald.Select(k => k.Dato));
        // Each day starts from the day before: the second day is fed a little more (55.83 kg × 1.14 %).
        Assert.Equal([0.63m, 0.64m], o.Fodring.Kald.Take(2).Select(k => k.Damme[0].FoderKg));
        Assert.All(o.Fodring.Kald, k => Assert.Equal(0, k.Damme[0].DoedeStk));
        Assert.Equal((Today, (DateOnly?)null), (resultat.Naeste.FodretTil, resultat.Naeste.Dato));
    }

    [Fact]
    public async Task RegistrerTilContinuesFromTheLastRegisteredDay()
    {
        var o = Lav(Today.AddDays(-2), FoderData.SampleDam());

        var resultat = await o.Service.RegistrerTilAsync(3, new(Today.AddDays(-10), Today));   // FraDato is ignored

        Assert.Equal(2, resultat!.Dage);
        Assert.Equal(Today.AddDays(-1), o.Fodring.Kald[0].Dato);
    }

    [Theory]
    [InlineData(1, "tilDato")]     // the future
    [InlineData(-3, "tilDato")]    // before the next day
    public async Task RegistrerTilRejectsBadEndDate(int tilDage, string field)
    {
        var o = Lav(Today.AddDays(-2), FoderData.SampleDam());

        var error = await Assert.ThrowsAsync<ValidationException>(() => o.Service.RegistrerTilAsync(3, new(null, Today.AddDays(tilDage))));

        Assert.Contains(field, error.Errors.Keys);
        Assert.Empty(o.Fodring.Kald);
    }

    [Fact]
    public async Task RegistrerTilBeforeAnythingIsRegisteredNeedsAFirstDay()
    {
        var o = Lav(null, FoderData.SampleDam());

        var error = await Assert.ThrowsAsync<ValidationException>(() => o.Service.RegistrerTilAsync(3, new(null, Today)));

        Assert.Contains("fraDato", error.Errors.Keys);
    }

    [Fact]
    public async Task RegistrerDagWhenAllFishDieAddsNoGrowth()
    {
        var o = Lav(Today.AddDays(-1), FoderData.SampleDam());

        await o.Service.RegistrerDagAsync(3, new(Today, [new(7, 0.5m, 1000, null, null)]));

        Assert.Equal(0m, o.Fodring.Kald[0].Damme[0].TilvaekstKg);
        Assert.Equal((0, 0m), (o.Damme.Damme[0].FishAmount, o.Damme.Damme[0].BiomassKg));
    }

    // ---- Fortryd ----

    [Fact]
    public async Task FortrydUndoesTheLastDayAndShowsItAgain()
    {
        var o = Lav(Today, FoderData.SampleDam());

        var dag = await o.Service.FortrydAsync(3);

        Assert.Equal([Today], o.Fodring.Fortrudt);
        Assert.Equal((Today.AddDays(-1), Today), (dag!.FodretTil, dag.Dato));
    }

    [Fact]
    public async Task FortrydWithNothingRegisteredIsRejected()
    {
        var o = Lav(null, FoderData.SampleDam());

        var error = await Assert.ThrowsAsync<ValidationException>(() => o.Service.FortrydAsync(3));

        Assert.Equal("Der er ingen registreret dag at fortryde.", error.Errors["dato"][0]);
        Assert.Empty(o.Fodring.Fortrudt);
    }

    [Theory]
    [InlineData(FortrydResultat.AendretSiden, "Dagen kan ikke fortrydes")]
    [InlineData(FortrydResultat.IkkeSidsteDag, "Den sidste registrerede dag er ændret imens")]
    public async Task FortrydExplainsWhyItCannot(FortrydResultat svar, string besked)
    {
        var o = Lav(Today, FoderData.SampleDam());
        o.Fodring.FortrydSvar = svar;

        var error = await Assert.ThrowsAsync<ValidationException>(() => o.Service.FortrydAsync(3));

        Assert.StartsWith(besked, error.Errors["dato"][0]);
        Assert.Equal(Today, o.Indstillinger.FodretTil);
    }

    [Fact]
    public async Task FortrydForUnknownDambrugReturnsNull()
    {
        var o = Lav(Today, FoderData.SampleDam());
        o.Fodring.FortrydSvar = FortrydResultat.IkkeFundet;

        Assert.Null(await o.Service.FortrydAsync(3));
    }

    // ---- Historik ----

    [Fact]
    public async Task GetForDamReturnsTheRegisteredDays()
    {
        var o = Lav(Today, FoderData.SampleDam());
        o.Fodring.Raekker.Add(new FodringRaekke(Today, "Foder 1", 0.5m, 0.63m, 0.661m, 10, 0.55m, "Uklart vand"));

        var rows = await o.Service.GetForDamAsync(3, 7);

        Assert.Equal(new FodringHistorikDto(Today, "Foder 1", 0.5m, 0.63m, 0.661m, 10, 0.55m, "Uklart vand"), Assert.Single(rows!));
    }

    [Fact]
    public async Task GetForDamReturnsNullForUnknownPond()
    {
        Assert.Null(await Lav(Today, FoderData.SampleDam()).Service.GetForDamAsync(3, 99));
    }

    // ---- Tidligere fodersedler ----

    private static FodringSeddelRaekke Raekke(int damId = 7, decimal foreslaaet = 0.63m, decimal fodret = 0.5m) =>
        new(damId, $"T{damId}", "Foder 1", 10m, 1000, 55m, 3m, foreslaaet, fodret);

    [Fact]
    public async Task TidligereShowsTheLastRegisteredDayAsItWas()
    {
        var o = Lav(Today.AddDays(-1), [new DoedeDag(7, Today.AddDays(-1), 10, 0.55m)], FoderData.SampleDam());
        o.Fodring.Sedler[Today.AddDays(-3)] = [Raekke()];
        o.Fodring.Sedler[Today.AddDays(-1)] = [Raekke(foreslaaet: 0.64m, fodret: 0.7m)];

        var seddel = await o.Service.GetTidligereAsync(3, null);

        Assert.Equal((Today.AddDays(-1), Today.AddDays(-3), Today.AddDays(-1)), (seddel!.Dato, seddel.Foerste, seddel.Sidste));
        Assert.Equal(new TidligereSeddelDam(7, "T7", "Foder 1", 10m, 1000, 55m, 55m, 3m, 0.64m, 0.7m), Assert.Single(seddel.Damme));
        Assert.Equal(new FodringsarkDoede(7, Today.AddDays(-1), 10, 0.55m), Assert.Single(seddel.Doede));
    }

    [Fact]
    public async Task TidligereCanShowAnEarlierRegisteredDay()
    {
        var o = Lav(Today.AddDays(-1), FoderData.SampleDam());
        o.Fodring.Sedler[Today.AddDays(-3)] = [Raekke(fodret: 0.1m)];

        var seddel = await o.Service.GetTidligereAsync(3, Today.AddDays(-3));

        Assert.Equal(0.1m, Assert.Single(seddel!.Damme).FodretKg);
        Assert.Empty(seddel.Doede);
    }

    [Theory]
    [InlineData(-4)]   // before the first registered day
    [InlineData(0)]    // after the last
    public async Task TidligereRejectsDaysThatAreNotRegistered(int dage)
    {
        var o = Lav(Today.AddDays(-1), FoderData.SampleDam());
        o.Fodring.Sedler[Today.AddDays(-3)] = [Raekke()];

        var error = await Assert.ThrowsAsync<ValidationException>(() => o.Service.GetTidligereAsync(3, Today.AddDays(dage)));

        Assert.StartsWith("Vælg en dag fra 11. december 2026 til 13. december 2026", error.Errors["dato"][0]);
    }

    [Fact]
    public async Task TidligereWithNothingRegisteredIsEmpty()
    {
        var seddel = await Lav(null, FoderData.SampleDam()).Service.GetTidligereAsync(3, null);

        Assert.Null(seddel!.Dato);
        Assert.Empty(seddel.Damme);
    }
}
