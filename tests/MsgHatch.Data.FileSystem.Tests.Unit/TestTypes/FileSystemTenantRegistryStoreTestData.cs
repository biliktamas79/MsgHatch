using MsgHatch.Tests.Unit.Contracts;

namespace MsgHatch.Data.FileSystem.Tests.Unit.TestTypes;

/// <summary>The test data of the file tenant registry store. A reset empties the root folder, and a dispose deletes it.</summary>
public sealed class FileSystemTenantRegistryStoreTestData(FileSystemTenantRegistryStore store) : ITenantRegistryStoreTestData, IAsyncDisposable
{
    public ValueTask ResetAsync(CancellationToken ct)
    {
        StoreFolders.Reset(store.RootPath);
        return ValueTask.CompletedTask;
    }

    public ValueTask DisposeAsync()
    {
        StoreFolders.Delete(store.RootPath);
        return ValueTask.CompletedTask;
    }
}
