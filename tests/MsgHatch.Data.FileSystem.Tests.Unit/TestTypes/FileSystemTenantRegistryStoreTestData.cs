using MsgHatch.Domain.Tests.Unit.Contracts;

namespace MsgHatch.Data.FileSystem.Tests.Unit.TestTypes;

/// <summary>The test data of the file tenant registry store. A reset deletes the root folder.</summary>
public sealed class FileSystemTenantRegistryStoreTestData(FileSystemTenantRegistryStore store) : ITenantRegistryStoreTestData
{
    public ValueTask ResetAsync(CancellationToken ct)
    {
        StoreFolders.Delete(store.RootPath);
        return ValueTask.CompletedTask;
    }
}
