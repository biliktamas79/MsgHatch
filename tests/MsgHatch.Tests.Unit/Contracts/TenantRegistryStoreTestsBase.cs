using Microsoft.Extensions.Time.Testing;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Persistence;
using MsgHatch.Tests.Unit.TestTypes;

namespace MsgHatch.Tests.Unit.Contracts;

/// <summary>
/// What the tenant registry store interface cannot do: reset the storage. Test data that owns its storage implements
/// <see cref="IAsyncDisposable"/>, and the contract class disposes it at the end of a test in place of the last reset.
/// </summary>
public interface ITenantRegistryStoreTestData
{
    ValueTask ResetAsync(CancellationToken ct);
}

/// <summary>
/// The use cases of <see cref="ITenantRegistryStore"/> (D391, section 5.5). Each implementation gets them with one subclass
/// that only builds the store and its test data abstraction.
/// </summary>
/// <typeparam name="TStore">The store.</typeparam>
public abstract partial class TenantRegistryStoreTestsBase<TStore> : IAsyncLifetime
    where TStore : class, ITenantRegistryStore
{
    protected static readonly TenantId North = new("north");
    protected static readonly TenantId South = new("south");

    protected TenantRegistryStoreTestsBase(TStore store, Func<TStore, ITenantRegistryStoreTestData> testData)
    {
        Store = store;
        TestData = testData(store);
    }

    protected TStore Store { get; }

    protected ITenantRegistryStoreTestData TestData { get; }

    protected FakeTimeProvider Time { get; } = TestHost.NewFakeTime();

    protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    protected DateTime Now => Time.GetUtcNow().UtcDateTime;

    public ValueTask InitializeAsync() => TestData.ResetAsync(Ct);

    public ValueTask DisposeAsync()
    {
        GC.SuppressFinalize(this);
        return TestData is IAsyncDisposable ownedStorage ? ownedStorage.DisposeAsync() : TestData.ResetAsync(Ct);
    }

    protected TenantEntry ATenantEntry(TenantId? tenant = null, int revision = 1, string? displayName = "North shops", string? description = null) =>
        new() { Tenant = tenant ?? North, DisplayName = displayName, Description = description, Revision = revision, LastModifiedAtUtc = Now };

    protected async Task SaveEntriesOfAsync(params string[] ids)
    {
        foreach (var id in ids)
        {
            await Store.SaveTenantAsync(ATenantEntry(new TenantId(id)), Ct);
        }
    }

    protected async Task<TenantEntry?> StoredAsync(TenantId tenant) => (await Store.GetTenantAsync(tenant, Ct)).Value;

    protected async Task<IReadOnlyList<TenantEntry>> AllAsync() => (await Store.GetTenantsAsync(Ct)).Value;
}

/// <summary>The rows of the data-driven tests of <see cref="TenantRegistryStoreTestsBase{TStore}"/>. A generic class has no static members (CA1000).</summary>
public static class TenantRegistryStoreTestRows
{
    /// <summary>Ids that a file name escapes or that have an accented letter, with a name for each row.</summary>
    public static TheoryData<string, string> IdRows => new()
    {
        { "accented letter", "Zürich ő" },
        { "characters that a file name escapes", "a/b\\c:d*e?f\"g<h>i|j.k%l^M" },
        { "dot", "acme.com" },
        { "reserved file name", "CON" },
    };
}
