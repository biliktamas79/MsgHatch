using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Subscriptions.Caching;
using MsgHatch.Subscriptions.DependencyInjection;
using MsgHatch.Subscriptions.Management;
using MsgHatch.Subscriptions.Verification;
using MsgHatch.Subscriptions.Tests.Unit.TestTypes;
using NSubstitute;

namespace MsgHatch.Subscriptions.Tests.Unit.DependencyInjection;

/// <summary>The dispose of a subscription store of a host through the logging and caching wrappers (D597).</summary>
public sealed partial class SubscriptionExtensionsUnitTests
{
    public static TheoryData<string, bool, bool, int> HostStoreDisposeRows => new()
    {
        { "no cache", true, false, 2 },
        { "no cache", false, false, 2 },
        { "with its cache", true, true, 2 },
        { "with its cache", false, true, 2 },
    };

    [Theory]
    [MemberData(nameof(HostStoreDisposeRows))]
    public async Task UseSubscriptionStore_StoreOfTheHostWithLoggingOn_GetsTheDisposesOfLoggingOff_D597(
        string row, bool enableLogging, bool withCache, int expectedDisposes)
    {
        // Arrange
        var store = (ISubscriptionStore)Substitute.For([typeof(ISubscriptionStore), typeof(IDisposable)], []);
        var services = TestHost.CreateServices();
        var builder = services.AddMsgHatch(o => o.EnableLogging = enableLogging).UseSubscriptionStore((_, _) => store);
        _ = withCache ? builder.UseSubscriptionCache(static _ => Substitute.For<ISubscriptionCacheBackend>()) : builder;
        var provider = services.Build();
        _ = provider.GetRequiredService<ISubscriptionStore>();

        // Act
        await provider.DisposeAsync();

        // Assert
        Assert.Equal((row, enableLogging, expectedDisposes), (row, enableLogging, DisposesOf(store)));
    }

    public static TheoryData<string, bool, int> HostManagementDisposeRows => new()
    {
        { "UseSubscriptionQueries", true, 2 },
        { "UseSubscriptionQueries", false, 2 },
        { "UseSubscriptionCommands", true, 2 },
        { "UseSubscriptionCommands", false, 2 },
        { "UseRoutingVerifier", true, 2 },
        { "UseRoutingVerifier", false, 2 },
    };

    [Theory]
    [MemberData(nameof(HostManagementDisposeRows))]
    public async Task Dispose_ManagementServiceOfTheHostWithLoggingOn_GetsTheDisposesOfLoggingOff_D597(string row, bool enableLogging, int expectedDisposes)
    {
        // Arrange
        var services = TestHost.CreateServices();
        var builder = services.AddMsgHatch(o => o.EnableLogging = enableLogging);
        var (host, resolve) = RegisterAManagementService(builder, row);
        var provider = services.Build();
        var scope = provider.CreateAsyncScope();
        _ = resolve(scope.ServiceProvider);

        // Act
        await scope.DisposeAsync();
        await provider.DisposeAsync();

        // Assert
        Assert.Equal((row, enableLogging, expectedDisposes), (row, enableLogging, DisposesOf(host)));
    }

    private static (object Host, Func<IServiceProvider, object> Resolve) RegisterAManagementService(MsgHatchBuilder builder, string row) => row switch
    {
        "UseSubscriptionQueries" => Registered(DisposableHost<ISubscriptionQueries>(), host => builder.UseSubscriptionQueries((_, _) => host), static p => p.GetRequiredService<ISubscriptionQueries>()),
        "UseSubscriptionCommands" => Registered(DisposableHost<ISubscriptionCommands>(), host => builder.UseSubscriptionCommands((_, _) => host), static p => p.GetRequiredService<ISubscriptionCommands>()),
        "UseRoutingVerifier" => Registered(DisposableHost<IRoutingVerifier>(), host => builder.UseRoutingVerifier((_, _) => host), static p => p.GetRequiredService<IRoutingVerifier>()),
        _ => throw new ArgumentOutOfRangeException(nameof(row), row, "The row has no registration."),
    };

    private static (object Host, Func<IServiceProvider, object> Resolve) Registered<T>(T host, Action<T> register, Func<IServiceProvider, object> resolve)
        where T : class
    {
        register(host);
        return (host, resolve);
    }

    private static T DisposableHost<T>()
        where T : class =>
        (T)Substitute.For([typeof(T), typeof(IDisposable)], []);

    private static int DisposesOf(object host) =>
        host.ReceivedCalls().Count(static call => call.GetMethodInfo().Name == nameof(IDisposable.Dispose));
}
