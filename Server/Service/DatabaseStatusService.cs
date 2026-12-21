using DataAccess;

namespace Service;

public interface IDatabaseStatusService
{
    /// <summary>Throws if the database cannot be reached.</summary>
    Task CheckAsync(CancellationToken cancellationToken = default);
}

public sealed class DatabaseStatusService(IDatabaseCheck database) : IDatabaseStatusService
{
    public Task CheckAsync(CancellationToken cancellationToken = default) => database.PingAsync(cancellationToken);
}
