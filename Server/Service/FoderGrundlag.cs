using DataAccess;

namespace Service;

/// <summary>Loads what the feed calculations need: the FCR curve and the feeding tables.</summary>
internal static class FoderGrundlag
{
    /// <summary>The Best Practice FCR curve, or null if the curve table is empty.</summary>
    public static async Task<FcrCurve?> LoadCurveAsync(IFcrRepository fcrRepository, CancellationToken cancellationToken)
    {
        var points = await fcrRepository.GetCurveAsync(cancellationToken);
        return points.Count == 0 ? null : new FcrCurve(points.Select(p => (p.VaegtGr, p.FcrBestPractice)));
    }

    /// <summary>The feeding tables for the feed types the ponds use, keyed by foder id.</summary>
    public static async Task<Dictionary<int, FoderTabel>> LoadTabellerAsync(IFoderAnbefalingRepository anbefalingRepository,
        IEnumerable<Dam> damme, CancellationToken cancellationToken)
    {
        var foderIds = damme.Where(d => d.FoderId is not null).Select(d => d.FoderId!.Value).Distinct().ToArray();
        return await LoadTabellerAsync(anbefalingRepository, foderIds, cancellationToken);
    }

    public static async Task<Dictionary<int, FoderTabel>> LoadTabellerAsync(IFoderAnbefalingRepository anbefalingRepository,
        int[] foderIds, CancellationToken cancellationToken)
    {
        if (foderIds.Length == 0) return new();

        var rows = await anbefalingRepository.GetForFoderAsync(foderIds, cancellationToken);
        return foderIds.ToDictionary(id => id, id => new FoderTabel(rows.Where(r => r.FoderId == id)));
    }
}
