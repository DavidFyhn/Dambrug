namespace DataAccess;

public interface IDammeRepository
{
    Task<List<Dam>> GetByDambrugAsync(int dambrugId, CancellationToken cancellationToken = default);

    /// <summary>Creates a pond. If it starts with fish, a rettelse from 0 is recorded in its history.</summary>
    Task<Dam> CreateAsync(int dambrugId, DamUpdate update, Rettelse rettelse, CancellationToken cancellationToken = default);

    /// <summary>
    /// Updates a pond that belongs to the given dambrug. If the fish count or biomass changes,
    /// a rettelse with the numbers before and after is recorded in the same transaction.
    /// Returns null if no such pond exists.
    /// </summary>
    Task<Dam?> UpdateAsync(int dambrugId, int damId, DamUpdate update, Rettelse rettelse, CancellationToken cancellationToken = default);

    /// <summary>Returns null if no such pond exists for the dambrug.</summary>
    Task<Dam?> GetByIdAsync(int dambrugId, int damId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Adds fish to a pond and records the event in the history, in one transaction.
    /// Returns null if the pond does not exist for the dambrug or holds another species.
    /// </summary>
    Task<Dam?> AddFishAsync(int dambrugId, int damId, FiskTilfoejelse fisk, CancellationToken cancellationToken = default);

    /// <summary>
    /// Takes fish out of a pond and records the event, in one transaction.
    /// Returns null if the pond does not exist for the dambrug, or no longer has that many fish or that much weight.
    /// </summary>
    Task<Dam?> RemoveFishAsync(int dambrugId, int damId, FiskFjernelse fisk, CancellationToken cancellationToken = default);

    /// <summary>
    /// Moves fish between two ponds of the same dambrug and records an event on each, in one transaction.
    /// Returns null if a pond does not exist for the dambrug, the source no longer has the fish,
    /// or the target holds another species.
    /// </summary>
    Task<(Dam Fra, Dam Til)?> MoveFishAsync(int dambrugId, int fraDamId, int tilDamId, FiskFlytning fisk, CancellationToken cancellationToken = default);

    /// <summary>
    /// Sets the pond's biomass to its fish count × the sample's average weight, rounded to 3 decimals,
    /// and records the weighing, in one transaction.
    /// Returns null if the pond does not exist for the dambrug, has fewer fish than the sample,
    /// or the new biomass would round to 0.
    /// </summary>
    Task<VejningResultat?> WeighAsync(int dambrugId, int damId, Proevevejning vejning, CancellationToken cancellationToken = default);

    /// <summary>
    /// Sets the temperature and/or feed type of several ponds of the dambrug at once. A null value leaves
    /// that field as it is. Ponds of other dambrug are not touched. Returns how many ponds were updated.
    /// </summary>
    /// <summary>
    /// Deletes an empty pond of the dambrug, with its history and feedings. Returns false if there is no such pond
    /// or it has fish.
    /// </summary>
    Task<bool> DeleteAsync(int dambrugId, int damId, CancellationToken cancellationToken = default);

    Task<int> SetFoderOgTempAsync(int dambrugId, IReadOnlyCollection<int> damIds, decimal? tempC, int? foderId,
        CancellationToken cancellationToken = default);
}
