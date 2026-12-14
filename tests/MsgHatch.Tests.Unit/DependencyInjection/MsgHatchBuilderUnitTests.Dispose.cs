using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Domain.Caching;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Inbox;
using MsgHatch.Domain.Management;
using MsgHatch.Domain.Outbox;
using MsgHatch.Domain.Persistence;
using MsgHatch.Domain.Routing;
using MsgHatch.Domain.Traffic;
using MsgHatch.Tests.Unit.TestTypes;
using NSubstitute;

namespace MsgHatch.Tests.Unit.DependencyInjection;

/// <summary>
/// The dispose of an object of a host through the logging, caching, and traffic wrappers and the tellers of the stores of
/// each tenant (D597): the container disposes the object of a host as often as with no wrapper.
/// </summary>
public sealed partial class MsgHatchBuilderUnitTests
{
    public static TheoryData<string, bool, int> HostObjectDisposeRows => new()
    {
        { "UseTransport", true, 1 },
        { "UseTransport", false, 1 },
        { "UseInboxStore", true, 2 },
        { "UseInboxStore", false, 2 },
        { "UseOutboxStore", true, 2 },
        { "UseOutboxStore", false, 2 },
        { "UseInboxDispatchStore with traffic monitoring", true, 1 },
        { "UseInboxDispatchStore with traffic monitoring", false, 1 },
        { "UseOutboxDispatchStore with traffic monitoring", true, 1 },
        { "UseOutboxDispatchStore with traffic monitoring", false, 1 },
        { "UseStorageForEachTenant", true, 2 },
        { "UseStorageForEachTenant", false, 2 },
        { "UseRegistrySettingsStore", true, 1 },
        { "UseRegistrySettingsStore", false, 1 },
        { "UseTenantRegistryStore with its cache", true, 1 },
        { "UseTenantRegistryStore with its cache", false, 1 },
        { "UseTenantSource", true, 1 },
        { "UseTenantSource", false, 1 },
        { "UseRegistryQueries", true, 2 },
        { "UseRegistryQueries", false, 2 },
        { "UseRegistryCommands", true, 2 },
        { "UseRegistryCommands", false, 2 },
        { "UseDeliveryQueries", true, 2 },
        { "UseDeliveryQueries", false, 2 },
        { "UseDeliveryCommands", true, 2 },
        { "UseDeliveryCommands", false, 2 },
        { "UseTenantQueries", true, 2 },
        { "UseTenantQueries", false, 2 },
        { "UseTenantCommands", true, 2 },
        { "UseTenantCommands", false, 2 },
        { "UseTrafficQueries", true, 2 },
        { "UseTrafficQueries", false, 2 },
        { "UseStorageForEachTenant with the outbox store", true, 2 },
        { "UseStorageForEachTenant with the outbox store", false, 2 },
    };

    [Theory]
    [MemberData(nameof(HostObjectDisposeRows))]
    public async Task Dispose_ObjectOfTheHostWithLoggingOn_GetsTheDisposesOfLoggingOff_D597(string row, bool enableLogging, int expectedDisposes)
    {
        // Arrange
        var services = TestHost.CreateServices();
        var builder = services.AddMsgHatch(o => o.EnableLogging = enableLogging);
        var (host, resolve) = RegisterAHostObject(builder, row);
        var provider = services.Build();
        var scope = provider.CreateAsyncScope();
        _ = resolve(scope.ServiceProvider);

        // Act
        await scope.DisposeAsync();
        await provider.DisposeAsync();

        // Assert
        Assert.Equal((row, enableLogging, expectedDisposes), (row, enableLogging, DisposesOf(host)));
    }

    private static (object Host, Func<IServiceProvider, object> Resolve) RegisterAHostObject(MsgHatchBuilder builder, string row) => row switch
    {
        "UseTransport" => Registered(DisposableHost<ITransport>(), host => builder.UseTransport(_ => host), static p => p.GetRequiredService<ITransport>()),
        "UseInboxStore" => Registered(DisposableHost<IInboxStore>(), host => builder.UseInboxStore((_, _) => host), static p => p.GetRequiredService<IInboxStore>()),
        "UseOutboxStore" => Registered(DisposableHost<IOutboxStore>(), host => builder.UseOutboxStore((_, _) => host), static p => p.GetRequiredService<IOutboxStore>()),
        "UseInboxDispatchStore with traffic monitoring" => Registered(
            DisposableHost<IInboxDispatchStore>(typeof(IInboxHousekeepingStore), typeof(IStoreHealthCheck)),
            host => builder.UseTrafficMonitoring().UseInboxDispatchStore(_ => host),
            static p => p.GetRequiredService<IInboxDispatchStore>()),
        "UseOutboxDispatchStore with traffic monitoring" => Registered(
            DisposableHost<IOutboxDispatchStore>(typeof(IOutboxHousekeepingStore), typeof(IChannelStateStore), typeof(IStoreHealthCheck)),
            host => builder.UseTrafficMonitoring().UseOutboxDispatchStore(_ => host),
            static p => p.GetRequiredService<IOutboxDispatchStore>()),
        "UseStorageForEachTenant" => Registered(
            DisposableHost<IInboxStore>(),
            host => builder.UseStorageForEachTenant(
                static _ => Substitute.For<ITenantSource>(),
                (_, _) => host,
                static (_, _) => DisposableHost<IInboxDispatchStore>(typeof(IInboxHousekeepingStore), typeof(IStoreHealthCheck)),
                static (_, _) => DisposableHost<IOutboxStore>(),
                static (_, _) => DisposableHost<IOutboxDispatchStore>(typeof(IOutboxHousekeepingStore), typeof(IChannelStateStore), typeof(IStoreHealthCheck))),
            static p => p.GetRequiredService<IInboxStore>()),
        "UseRegistrySettingsStore" => Registered(
            DisposableHost<IRegistrySettingsStore>(), host => builder.UseRegistrySettingsStore(_ => host), static p => p.GetRequiredService<IRegistrySettingsStore>()),
        "UseTenantRegistryStore with its cache" => Registered(
            DisposableHost<ITenantRegistryStore>(),
            host => builder.UseTenantRegistryStore(_ => host).UseTenantCache(static _ => Substitute.For<ITenantCacheBackend>()),
            static p => p.GetRequiredService<ITenantRegistryStore>()),
        "UseTenantSource" => Registered(DisposableHost<ITenantSource>(), host => builder.UseTenantSource(_ => host), static p => p.GetRequiredService<ITenantSource>()),
        "UseStorageForEachTenant with the outbox store" => Registered(
            DisposableHost<IOutboxStore>(),
            host => builder.UseStorageForEachTenant(
                static _ => Substitute.For<ITenantSource>(),
                static (_, _) => DisposableHost<IInboxStore>(),
                static (_, _) => DisposableHost<IInboxDispatchStore>(typeof(IInboxHousekeepingStore), typeof(IStoreHealthCheck)),
                (_, _) => host,
                static (_, _) => DisposableHost<IOutboxDispatchStore>(typeof(IOutboxHousekeepingStore), typeof(IChannelStateStore), typeof(IStoreHealthCheck))),
            static p => p.GetRequiredService<IOutboxStore>()),
        "UseRegistryQueries" => Registered(DisposableHost<IRegistryQueries>(), host => builder.UseRegistryQueries((_, _) => host), static p => p.GetRequiredService<IRegistryQueries>()),
        "UseRegistryCommands" => Registered(DisposableHost<IRegistryCommands>(), host => builder.UseRegistryCommands((_, _) => host), static p => p.GetRequiredService<IRegistryCommands>()),
        "UseDeliveryQueries" => Registered(DisposableHost<IDeliveryQueries>(), host => builder.UseDeliveryQueries((_, _) => host), static p => p.GetRequiredService<IDeliveryQueries>()),
        "UseDeliveryCommands" => Registered(DisposableHost<IDeliveryCommands>(), host => builder.UseDeliveryCommands((_, _) => host), static p => p.GetRequiredService<IDeliveryCommands>()),
        "UseTenantQueries" => Registered(DisposableHost<ITenantQueries>(), host => builder.UseTenantQueries((_, _) => host), static p => p.GetRequiredService<ITenantQueries>()),
        "UseTenantCommands" => Registered(DisposableHost<ITenantCommands>(), host => builder.UseTenantCommands((_, _) => host), static p => p.GetRequiredService<ITenantCommands>()),
        "UseTrafficQueries" => Registered(DisposableHost<ITrafficQueries>(), host => builder.UseTrafficQueries((_, _) => host), static p => p.GetRequiredService<ITrafficQueries>()),
        _ => throw new ArgumentOutOfRangeException(nameof(row), row, "The row has no registration."),
    };

    private static (object Host, Func<IServiceProvider, object> Resolve) Registered<T>(T host, Action<T> register, Func<IServiceProvider, object> resolve)
        where T : class
    {
        register(host);
        return (host, resolve);
    }

    /// <summary>An object of a host for the service and its roles, with only <see cref="IDisposable"/>, so the container calls its <c>Dispose</c>.</summary>
    private static T DisposableHost<T>(params Type[] roles)
        where T : class =>
        (T)Substitute.For([typeof(T), .. roles, typeof(IDisposable)], []);

    private static int DisposesOf(object host) =>
        host.ReceivedCalls().Count(static call => call.GetMethodInfo().Name == nameof(IDisposable.Dispose));
}
