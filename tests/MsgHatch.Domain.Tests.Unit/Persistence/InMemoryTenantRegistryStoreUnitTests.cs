using MsgHatch.Domain.Persistence;
using MsgHatch.Domain.Tests.Unit.Contracts;

namespace MsgHatch.Domain.Tests.Unit.Persistence;

public sealed class InMemoryTenantRegistryStoreUnitTests()
    : TenantRegistryStoreTestsBase<InMemoryTenantRegistryStore>(
        new InMemoryTenantRegistryStore(),
        static _ => new InMemoryTenantRegistryStoreTestData());

/// <summary>The test data of the in-memory tenant registry store. Each test gets a new store, so a reset has nothing to do.</summary>
public sealed class InMemoryTenantRegistryStoreTestData : ITenantRegistryStoreTestData
{
    public ValueTask ResetAsync(CancellationToken ct) => ValueTask.CompletedTask;
}
