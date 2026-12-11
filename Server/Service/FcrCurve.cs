namespace Service;

/// <summary>
/// FCR (kg feed per kg growth) as a function of average fish weight in grams.
/// Between table points the FCR is interpolated linearly; outside the table the nearest end value is used.
/// </summary>
public class FcrCurve
{
    private readonly (decimal Weight, decimal Fcr)[] points;

    public FcrCurve(IEnumerable<(decimal Weight, decimal Fcr)> points)
    {
        this.points = points.OrderBy(p => p.Weight).ToArray();
        if (this.points.Length == 0)
        {
            throw new ArgumentException("The FCR curve needs at least one point.", nameof(points));
        }
    }

    public decimal FcrAt(decimal weightGr)
    {
        if (weightGr <= points[0].Weight) return points[0].Fcr;
        if (weightGr >= points[^1].Weight) return points[^1].Fcr;

        var upper = Array.FindIndex(points, p => p.Weight >= weightGr);
        var (w0, f0) = points[upper - 1];
        var (w1, f1) = points[upper];
        return f0 + (f1 - f0) * (weightGr - w0) / (w1 - w0);
    }

    /// <summary>
    /// Grams of feed one fish needs to grow from <paramref name="fromGr"/> to <paramref name="toGr"/>.
    /// The FCR changes as the fish grows, so this adds up FCR x growth along the curve.
    /// </summary>
    public decimal FeedPerFishGr(decimal fromGr, decimal toGr)
    {
        if (toGr <= fromGr) return 0m;

        var stops = points.Select(p => p.Weight)
            .Where(w => w > fromGr && w < toGr)
            .Prepend(fromGr)
            .Append(toGr)
            .ToArray();

        var feed = 0m;
        for (var i = 0; i < stops.Length - 1; i++)
        {
            // FCR is a straight line between stops, so the trapezoid rule is exact here.
            feed += (FcrAt(stops[i]) + FcrAt(stops[i + 1])) / 2 * (stops[i + 1] - stops[i]);
        }

        return feed;
    }
}
