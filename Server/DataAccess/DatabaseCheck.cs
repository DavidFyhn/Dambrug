using Npgsql;

namespace DataAccess;

public interface IDatabaseCheck
{
    /// <summary>Runs a trivial query. Throws if the database cannot be reached.</summary>
    Task PingAsync(CancellationToken cancellationToken = default);
}

public sealed class DatabaseCheck(NpgsqlDataSource database) : IDatabaseCheck
{
    public async Task PingAsync(CancellationToken cancellationToken = default)
    {
        await using var command = database.CreateCommand("SELECT 1");
        await command.ExecuteScalarAsync(cancellationToken);
    }
}
