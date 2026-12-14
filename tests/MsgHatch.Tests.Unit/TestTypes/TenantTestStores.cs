using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Inbox;
using MsgHatch.Domain.Outbox;
using MsgHatch.Domain.Persistence;
using MsgHatch.Tests.Unit.Contracts;

namespace MsgHatch.Tests.Unit.TestTypes;

/// <summary>
/// An in-memory store for each tenant key through a test function, behind the dispatch composites of
/// <c>UseStorageForEachTenant</c> (D125), with no logging wrappers. The tenant source gives the tenants of the created
/// stores and of <see cref="Listed"/>, in the ordinal order of their ids. A dispatch store in
/// <see cref="OutboxDispatchStores"/> or <see cref="InboxDispatchStores"/> replaces the in-memory store of its key.
/// </summary>
public sealed class TenantTestStores
{
    private readonly Lock _lock = new();
    private readonly List<(TenantKey Key, InMemoryInboxStore Store)> _inbox = [];
    private readonly List<(TenantKey Key, InMemoryOutboxStore Store)> _outbox = [];

    public TenantTestStores(string? maxPollInterval = null, Action<MsgHatchBuilder>? more = null)
    {
        var services = TestHost.CreateServices(Time, maxPollInterval is null ? null : new Dictionary<string, string?>
        {
            ["MsgHatch:Dispatch:Inbox:MaxPollInterval"] = maxPollInterval,
            ["MsgHatch:Dispatch:Outbox:MaxPollInterval"] = maxPollInterval,
        });
        services.AddSingleton(this);
        var builder = services.AddMsgHatch(static o => o.EnableLogging = false)
            .UseStorageForEachTenant<TestTenantSource>(
                (_, key) => InboxOf(key).For(key),
                (_, key) => InboxDispatchStores.GetValueOrDefault(key) ?? InboxOf(key),
                (_, key) => OutboxOf(key).For(key),
                (_, key) => OutboxDispatchStores.GetValueOrDefault(key) ?? OutboxOf(key));
        more?.Invoke(builder);
        Provider = services.Build();
    }

    public ServiceProvider Provider { get; }

    public FakeTimeProvider Time { get; } = TestHost.NewFakeTime();

    public HashSet<TenantId> Listed { get; } = [];

    /// <summary>The tenants that the tenant source leaves out, also when they have a store.</summary>
    public HashSet<TenantId> Unlisted { get; } = [];

    /// <summary>An error that the tenant source gives in place of the tenants.</summary>
    public Failure? TenantsError { get; set; }

    public Dictionary<TenantKey, IInboxDispatchStore> InboxDispatchStores { get; } = [];

    public Dictionary<TenantKey, IOutboxDispatchStore> OutboxDispatchStores { get; } = [];

    public IInboxDispatchStore InboxDispatch => Provider.GetRequiredService<IInboxDispatchStore>();

    public IOutboxDispatchStore OutboxDispatch => Provider.GetRequiredService<IOutboxDispatchStore>();

    /// <summary>The roles of the inbox composite, each from the container. The health role has no registration (D551).</summary>
    public InboxStoreRoles<IInboxDispatchStore> InboxRoles =>
        new(InboxDispatch, Provider.GetRequiredService<IInboxHousekeepingStore>(), (IStoreHealthCheck)InboxDispatch);

    /// <summary>The roles of the outbox composite, each from the container. The health role has no registration (D551).</summary>
    public OutboxStoreRoles<IOutboxDispatchStore> OutboxRoles =>
        new(
            OutboxDispatch, Provider.GetRequiredService<IOutboxHousekeepingStore>(), Provider.GetRequiredService<IChannelStateStore>(),
            (IStoreHealthCheck)OutboxDispatch);

    public IReadOnlyList<TenantId> Tenants
    {
        get
        {
            lock (_lock)
            {
                return
                [
                    .. _inbox.Select(static item => item.Key).Concat(_outbox.Select(static item => item.Key))
                        .Where(static key => key.Tenant is not null)
                        .Select(static key => key.Tenant!.Value)
                        .Concat(Listed)
                        .Except(Unlisted)
                        .Distinct()
                        .OrderBy(static tenant => tenant.Value, StringComparer.Ordinal),
                ];
            }
        }
    }

    public IReadOnlyList<InMemoryInboxStore> InboxStores
    {
        get
        {
            lock (_lock)
            {
                return [.. _inbox.Select(static item => item.Store)];
            }
        }
    }

    public IReadOnlyList<InMemoryOutboxStore> OutboxStores
    {
        get
        {
            lock (_lock)
            {
                return [.. _outbox.Select(static item => item.Store)];
            }
        }
    }

    public IInboxStore InboxStore(TenantKey key) => Provider.GetRequiredKeyedService<IInboxStore>(key);

    public IOutboxStore OutboxStore(TenantKey key) => Provider.GetRequiredKeyedService<IOutboxStore>(key);

    public InMemoryInboxStore InboxOf(TenantKey key)
    {
        lock (_lock)
        {
            return _inbox.Find(item => item.Key == key).Store ?? Added(_inbox, key, new InMemoryInboxStore());
        }
    }

    public InMemoryOutboxStore OutboxOf(TenantKey key)
    {
        lock (_lock)
        {
            return _outbox.Find(item => item.Key == key).Store ?? Added(_outbox, key, new InMemoryOutboxStore());
        }
    }

    private static TStore Added<TStore>(List<(TenantKey Key, TStore Store)> stores, TenantKey key, TStore store)
    {
        stores.Add((key, store));
        return store;
    }
}

/// <summary>The tenant source of <see cref="TenantTestStores"/>.</summary>
public sealed class TestTenantSource(TenantTestStores stores) : ITenantSource
{
    public ValueTask<FailureOr<IReadOnlyList<TenantId>>> GetTenantsAsync(CancellationToken ct) =>
        ValueTask.FromResult(stores.TenantsError is { } error ? error : FailureOr<IReadOnlyList<TenantId>>.ForValue(stores.Tenants));
}
