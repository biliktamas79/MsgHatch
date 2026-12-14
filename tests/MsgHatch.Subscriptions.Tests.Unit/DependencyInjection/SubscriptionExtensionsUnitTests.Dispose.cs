using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Subscriptions.Caching;
using MsgHatch.Subscriptions.DependencyInjection;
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

    private static int DisposesOf(object host) =>
        host.ReceivedCalls().Count(static call => call.GetMethodInfo().Name == nameof(IDisposable.Dispose));
}
