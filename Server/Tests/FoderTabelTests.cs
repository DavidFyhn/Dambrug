using DataAccess;
using Service;

namespace Tests;

public class FoderTabelTests
{
    // Part of the real table for Blue IMPACT Aqua 9022.
    private static readonly FoderTabel Tabel = new(
    [
        new FoderAnbefaling(1, 60m, 80m, 3m, 12m, 1.30m),
        new FoderAnbefaling(1, 50m, 60m, 3m, 10m, 1.14m),
        new FoderAnbefaling(1, 50m, 60m, 3m, 12m, 1.32m),
        new FoderAnbefaling(1, 60m, 80m, 3m, 10m, 1.12m),
    ]);

    [Theory]
    [InlineData(55, 10, 1.14)]    // exact table value
    [InlineData(55, 11, 1.23)]    // halfway between 10 °C (1.14) and 12 °C (1.32)
    [InlineData(55, 11.5, 1.275)] // three quarters of the way
    [InlineData(60, 12, 1.30)]    // 60 g belongs to the 60-80 g range, not 50-60 g
    [InlineData(80, 10, 1.12)]    // the largest range includes its maximum
    public void FindsRecommendation(double weight, double temp, double expected)
    {
        var opslag = Tabel.Opslag((decimal)weight, (decimal)temp);

        Assert.Equal((decimal)expected, opslag.Pct);
        Assert.Equal(3m, opslag.PilleMm);
        Assert.Null(opslag.Besked);
    }

    [Theory]
    [InlineData(45)]
    [InlineData(80.5)]
    public void FishOutsideTheTableGetAMessage(double weight)
    {
        var opslag = Tabel.Opslag((decimal)weight, 10m);

        Assert.Null(opslag.Pct);
        Assert.Contains("passer ikke til foderet", opslag.Besked);
    }

    [Theory]
    [InlineData(9.9)]
    [InlineData(12.1)]
    public void TemperatureOutsideTheTableGetsAMessageButStillAPelletSize(double temp)
    {
        var opslag = Tabel.Opslag(55m, (decimal)temp);

        Assert.Null(opslag.Pct);
        Assert.Equal(3m, opslag.PilleMm);
        Assert.Contains("uden for fodertabellen", opslag.Besked);
    }

    [Fact]
    public void EmptyTableGetsAMessage()
    {
        var opslag = new FoderTabel([]).Opslag(55m, 10m);

        Assert.Null(opslag.Pct);
        Assert.NotNull(opslag.Besked);
    }
}
