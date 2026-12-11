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

    [Fact]
    public void EmptyCurveIsRejected()
    {
        Assert.Throws<ArgumentException>(() => new FcrCurve([]));
    }
}
