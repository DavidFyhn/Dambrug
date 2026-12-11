using Service;

namespace Tests;

public class FcrCurveTests
{
    private static readonly FcrCurve Curve = new([(150m, 0.84m), (100m, 0.81m), (200m, 0.87m)]);

    [Theory]
    [InlineData(100, 0.81)]   // exact table point
    [InlineData(125, 0.825)]  // halfway between 100 and 150
    [InlineData(200, 0.87)]
    [InlineData(50, 0.81)]    // below the table: first value
    [InlineData(300, 0.87)]   // above the table: last value
    public void FcrAtInterpolatesAndClamps(double weight, double expected)
    {
        Assert.Equal((decimal)expected, Curve.FcrAt((decimal)weight));
    }

    [Theory]
    [InlineData(100, 200, 84)]    // (0.81+0.84)/2*50 + (0.84+0.87)/2*50
    [InlineData(125, 175, 42)]    // (0.825+0.84)/2*25 + (0.84+0.855)/2*25
    [InlineData(250, 300, 43.5)]  // above the table: 0.87 * 50
    [InlineData(200, 200, 0)]
    [InlineData(200, 150, 0)]     // target below current weight
    public void FeedPerFishAddsUpFcrAlongTheCurve(double from, double to, double expectedGr)
    {
        Assert.Equal((decimal)expectedGr, Curve.FeedPerFishGr((decimal)from, (decimal)to));
    }

    [Fact]
    public void EmptyCurveIsRejected()
    {
        Assert.Throws<ArgumentException>(() => new FcrCurve([]));
    }
}
