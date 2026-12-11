using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Inbox;
using MsgHatch.Tests.Unit.TestTypes;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace MsgHatch.Tests.Unit.Traffic;

/// <summary>
/// The traffic wrapper of the inbox dispatch store (D343), which <c>UseTrafficMonitoring</c> adds: each member gives the
/// result of the inner store with no change, and an exception of the inner store passes through. The counts are in the
/// tests of the monitor.
/// </summary>
public sealed class TrafficInboxDispatchStoreUnitTests
{
    private static readonly DateTime _now = TestHost.Start.UtcDateTime;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CompleteAsync_InnerError_ReturnsTheSameError(bool enableLogging)
    {
        // Arrange
        var expected = new Failure(FailureTypes.Unavailable);
        var inner = Substitute.For<IEachInboxRole>();
        var message = TrafficMessages.AReceivedMessage();
        inner.CompleteAsync(message, _now, Ct).Returns(expected);
        await using var provider = BuildWith(inner, enableLogging);

        // Act
        var error = await provider.GetRequiredService<IInboxDispatchStore>().CompleteAsync(message, _now, Ct);

        // Assert
        Assert.Same(expected, error);
        _ = inner.Received(1).CompleteAsync(message, _now, Ct);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FailAsync_InnerError_ReturnsTheSameError(bool enableLogging)
    {
        // Arrange
        var expected = new Failure(FailureTypes.Unavailable);
        var inner = Substitute.For<IEachInboxRole>();
        var message = TrafficMessages.AReceivedMessage();
        inner.FailAsync(message, "boom", _now, _now, Ct).Returns(expected);
        await using var provider = BuildWith(inner, enableLogging);

        // Act
        var error = await provider.GetRequiredService<IInboxDispatchStore>().FailAsync(message, "boom", _now, _now, Ct);

        // Assert
        Assert.Same(expected, error);
        _ = inner.Received(1).FailAsync(message, "boom", _now, _now, Ct);
    }

    [Fact]
    public async Task CompleteAsync_InnerThrows_PassesTheExceptionThrough()
    {
        // Arrange
        var inner = Substitute.For<IEachInboxRole>();
        var expected = new InvalidOperationException("store");
        inner.CompleteAsync(default!, default, Ct).ThrowsAsyncForAnyArgs(expected);
        await using var provider = BuildWith(inner, enableLogging: false);

        // Act
        var error = await Record.ExceptionAsync(async () =>
            await provider.GetRequiredService<IInboxDispatchStore>().CompleteAsync(TrafficMessages.AReceivedMessage(), _now, Ct));

        // Assert
        Assert.Same(expected, error);
    }

    [Fact]
    public async Task OtherMembers_InnerResults_ReturnTheSameResults()
    {
        // Arrange
        var inner = Substitute.For<IEachInboxRole>();
        var claimed = new ClaimResult<ReceivedMessage>([TrafficMessages.AReceivedMessage()], NextDueAtUtc: null);
        inner.ClaimDueAsync(5, _now, TimeSpan.FromSeconds(30), Ct).Returns(claimed);
        inner.DeleteTestDataAsync(Ct).Returns(2);
        inner.PurgeAsync(_now, 10, Ct).Returns(3);
        await using var provider = BuildWith(inner, enableLogging: false);
        var store = provider.GetRequiredService<IInboxDispatchStore>();
        var housekeeping = provider.GetRequiredService<IInboxHousekeepingStore>();

        // Act
        var results = (
            (await store.ClaimDueAsync(5, _now, TimeSpan.FromSeconds(30), Ct)).Value,
            (await housekeeping.DeleteTestDataAsync(Ct)).Value,
            (await housekeeping.PurgeAsync(_now, 10, Ct)).Value);

        // Assert
        Assert.Equal((claimed, 2, 3), results);
    }

    [Fact]
    public async Task ReleaseAsync_InnerCount_ReturnsTheSameCountAndCountsNoTraffic_D457()
    {
        // Arrange
        var inner = Substitute.For<IEachInboxRole>();
        ReceivedMessage[] messages = [TrafficMessages.AReceivedMessage(), TrafficMessages.AReceivedMessage()];
        inner.ReleaseAsync(messages, _now, Ct).Returns(2);
        await using var host = TrafficMonitorHost.Start(inbox: inner);
        await using var watch = host.Watch("north");

        // Act
        var released = await host.Inbox.ReleaseAsync(messages, _now, Ct);

        // Assert
        var seconds = await host.AdvanceAsync(watch, 2);
        Assert.Equal((2, 0), (released.Value, seconds[1].Received.Count));
        _ = inner.Received(1).ReleaseAsync(messages, _now, Ct);
    }

    [Fact]
    public async Task CheckHealthAsync_InnerError_ReturnsTheSameError()
    {
        // Arrange
        var expected = new Failure(FailureTypes.Unavailable);
        var inner = Substitute.For<IEachInboxRole>();
        inner.CheckHealthAsync(Ct).Returns(expected);
        await using var provider = BuildWith(inner, enableLogging: false);

        // Act
        var error = await ((IStoreHealthCheck)provider.GetRequiredService<IInboxDispatchStore>()).CheckHealthAsync(Ct);

        // Assert
        Assert.Same(expected, error);
        _ = inner.Received(1).CheckHealthAsync(Ct);
    }

    private static ServiceProvider BuildWith(IInboxDispatchStore inner, bool enableLogging)
    {
        var services = TestHost.CreateServices();
        services.AddMsgHatch(o => o.EnableLogging = enableLogging).UseTrafficMonitoring().UseInboxDispatchStore(_ => inner);
        return services.Build();
    }
}
