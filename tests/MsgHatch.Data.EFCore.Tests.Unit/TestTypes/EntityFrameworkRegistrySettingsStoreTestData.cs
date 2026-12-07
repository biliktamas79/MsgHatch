using MsgHatch.Domain.Tests.Unit.Contracts;

namespace MsgHatch.Data.EFCore.Tests.Unit.TestTypes;

/// <summary>
/// The test data of the EF Core registry settings store on SQLite. A reset makes a new file with the tables. The disposal
/// deletes the file.
/// </summary>
public sealed class EntityFrameworkRegistrySettingsStoreTestData(SqliteTestDatabase database) : IRegistrySettingsStoreTestData, IAsyncDisposable
{
    public ValueTask ResetAsync(CancellationToken ct) => database.ResetAsync(database.Contexts, ct);

    public ValueTask DisposeAsync()
    {
        database.Dispose();
        return ValueTask.CompletedTask;
    }
}
