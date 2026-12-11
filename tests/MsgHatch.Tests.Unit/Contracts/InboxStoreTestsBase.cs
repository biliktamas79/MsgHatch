using Microsoft.Extensions.Time.Testing;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Inbox;
using MsgHatch.Tests.Unit.TestTypes;

namespace MsgHatch.Tests.Unit.Contracts;

/// <summary>
/// The use cases of <see cref="IInboxStore"/> and of each role of the inbox dispatch store (section 5.5, D551). Each
/// implementation gets them with one subclass that only builds the store, gives each role to the base, and builds its test
/// data abstraction.
/// </summary>
/// <typeparam name="TStore">The store, which implements the dispatch store and gives the tenant store of a key.</typeparam>
public abstract partial class InboxStoreTestsBase<TStore> : IAsyncLifetime
    where TStore : class, IInboxDispatchStore
{
    protected static readonly TenantKey T1 = TenantKey.For(new TenantId("t1"));
    protected static readonly TenantKey T2 = TenantKey.For(new TenantId("t2"));

    /// <summary>A tenant id that differs from <see cref="T1"/> only in case. Windows and macOS ignore the case of a file name.</summary>
    protected static readonly TenantKey UpperCaseT1 = TenantKey.For(new TenantId("T1"));

    private readonly Func<TStore, TenantKey, IInboxStore> _tenantStore;

    protected InboxStoreTestsBase(
        InboxStoreRoles<TStore> roles, Func<TStore, TenantKey, IInboxStore> tenantStore, Func<TStore, IInboxStoreTestData> testData)
    {
        ArgumentNullException.ThrowIfNull(roles);
        Store = roles.Store;
        Housekeeping = roles.Housekeeping;
        Health = roles.Health;
        _tenantStore = tenantStore;
        TestData = testData(Store);
    }

    protected TStore Store { get; }

    protected IInboxHousekeepingStore Housekeeping { get; }

    protected IStoreHealthCheck Health { get; }

    protected IInboxStoreTestData TestData { get; }

    protected FakeTimeProvider Time { get; } = TestHost.NewFakeTime();

    protected DateTime Now => Time.GetUtcNow().UtcDateTime;

    protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync() => TestData.ResetAsync(Ct);

    public ValueTask DisposeAsync()
    {
        GC.SuppressFinalize(this);
        return TestData is IAsyncDisposable ownedStorage ? ownedStorage.DisposeAsync() : TestData.ResetAsync(Ct);
    }

    protected IInboxStore TenantStore(TenantKey key) => _tenantStore(Store, key);

    protected ReceivedMessage<TestEvent> AMessage(
        TenantKey key = default,
        string text = "text",
        MessageFlags flags = MessageFlags.None,
        Guid? id = null,
        DateTime? nextTryAtUtc = null) =>
        TestMessages.AReceivedMessage(
            new TestEvent(text), key.Tenant, flags: flags,
            delivery: TestMessages.ADeliveryState(id) with { CreatedAtUtc = Now, NextTryAtUtc = nextTryAtUtc ?? Now });

    protected async Task<ReceivedMessage<TestEvent>> AddAsync(ReceivedMessage<TestEvent> message)
    {
        await TenantStore(TenantKey.For(message.Tenant)).AddAsync(message, Ct);
        return message;
    }

    protected Task<FailureOr<ClaimResult<ReceivedMessage>>> ClaimAsync(int maxCount = 10) =>
        Store.ClaimDueAsync(maxCount, Now, TimeSpan.FromSeconds(30), Ct).AsTask();

    protected async Task<ReceivedMessage> StoredAsync(ReceivedMessage message) =>
        (await TestData.GetStoredAsync(Ct)).Single(stored => stored.Tenant == message.Tenant && stored.Delivery.Id == message.Delivery.Id);
}
