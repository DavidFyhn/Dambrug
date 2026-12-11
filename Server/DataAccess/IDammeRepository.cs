namespace DataAccess;

public interface IDammeRepository
{
    Task<List<Dam>> GetByDambrugAsync(int dambrugId, CancellationToken cancellationToken = default);

    /// <summary>Updates a pond that belongs to the given dambrug. Returns null if no such pond exists.</summary>
    Task<Dam?> UpdateAsync(int dambrugId, int damId, DamUpdate update, CancellationToken cancellationToken = default);
}
