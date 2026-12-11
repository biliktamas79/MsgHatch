using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;
using MsgHatch.Domain.Outbox;
using MsgHatch.Tests.Unit.TestTypes;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace MsgHatch.Tests.Unit.Traffic;

/// <summary>
/// The traffic wrapper of the outbox dispatch store (D343), which <c>UseTrafficMonitoring</c> adds: each member gives the
/// result of the inner store with no change, and an exception of the inner store passes through. The counts are in the
/// tests of the monitor.
/// </summary>
public sealed class TrafficOutboxDispatchStoreUnitTests
{
    private static readonly ChannelId _channel = new("Test");
    private static readonly DateTime _now = TestHost.Start.UtcDateTime;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RecordTryAsync_InnerError_ReturnsTheSameError(bool enableLogging)
    {
        // Arrange
        var expected = new Failure(FailureTypes.Unavailable);
        var inner = Substitute.For<IEachOutboxRole>();
        var message = TestMessages.AnOutgoingMessage();
        var publishTry = TrafficMessages.ATry(message);
        inner.RecordTryAsync(message, publishTry, null, Ct).Returns(expected);
        await using var provider = BuildWith(inner, enableLogging);

        // Act
        var error = await provider.GetRequiredService<IOutboxDispatchStore>().RecordTryAsync(message, publishTry, null, Ct);

        // Assert
        Assert.Same(expected, error);
        _ = inner.Received(1).RecordTryAsync(message, publishTry, null, Ct);
    }

    [Fact]
    public async Task RecordTryAsync_InnerThrows_PassesTheExceptionThrough()
    {
        // Arrange
        var inner = Substitute.For<IEachOutboxRole>();
        var expected = new InvalidOperationException("store");
        var message = TestMessages.AnOutgoingMessage();
        inner.RecordTryAsync(default!, default!, default, Ct).ThrowsAsyncForAnyArgs(expected);
        await using var provider = BuildWith(inner, enableLogging: false);

        // Act
        var error = await Record.ExceptionAsync(async () =>
            await provider.GetRequiredService<IOutboxDispatchStore>().RecordTryAsync(message, TrafficMessages.ATry(message), null, Ct));

        // Assert
        Assert.Same(expected, error);
    }

    [Fact]
    public async Task ClaimDueAsync_InnerResult_ReturnsTheSameResult()
    {
        // Arrange
        var inner = Substitute.For<IEachOutboxRole>();
        var expected = new ClaimResult<OutgoingMessage>([TestMessages.AnOutgoingMessage()], NextDueAtUtc: null);
        inner.ClaimDueAsync(_channel, 5, _now, TimeSpan.FromSeconds(30), Ct).Returns(expected);
        await using var provider = BuildWith(inner, enableLogging: false);

        // Act
        var result = await provider.GetRequiredService<IOutboxDispatchStore>().ClaimDueAsync(_channel, 5, _now, TimeSpan.FromSeconds(30), Ct);

        // Assert
        Assert.Same(expected, result.Value);
    }

    [Fact]
    public async Task ManagementMembers_InnerResults_ReturnTheSameResults()
    {
        // Arrange
        var inner = Substitute.For<IEachOutboxRole>();
        var query = new TrafficQuery {  };
        IReadOnlyList<MessageCount> counts = [];
        IReadOnlyList<ChannelDown> downs = [];
        IReadOnlyList<ChannelState> states = [];
        var down = new ChannelDown
        {
            Channel = _channel,
            Reason = ChannelDownReason.Errors,
            SinceUtc = _now,
            NextCheckAtUtc = null,
            ErrorCode = null,
            ErrorName = null,
            Note = null,
        };
        inner.DeleteTestDataAsync(Ct).Returns(2);
        inner.CountAsync(query, Ct).Returns(FailureOr<IReadOnlyList<MessageCount>>.ForValue(counts));
        inner.PurgeAsync(_now, 10, Ct).Returns(3);
        inner.GetDownChannelsAsync(Ct).Returns(FailureOr<IReadOnlyList<ChannelDown>>.ForValue(downs));
        inner.SetChannelDownAsync(down, Ct).Returns(true);
        inner.SetChannelUpAsync(_channel, ChannelDownReason.Errors, _now, Ct).Returns(false);
        inner.GetChannelStatesAsync(_now, Ct).Returns(FailureOr<IReadOnlyList<ChannelState>>.ForValue(states));
        inner.TryStartChannelCheckAsync(_channel, _now, _now, Ct).Returns(true);
        await using var provider = BuildWith(inner, enableLogging: false);
        var housekeeping = provider.GetRequiredService<IOutboxHousekeepingStore>();
        var channelStates = provider.GetRequiredService<IChannelStateStore>();

        // Act
        var results = (
            (await housekeeping.DeleteTestDataAsync(Ct)).Value,
            (await channelStates.CountAsync(query, Ct)).Value,
            (await housekeeping.PurgeAsync(_now, 10, Ct)).Value,
            (await channelStates.GetDownChannelsAsync(Ct)).Value,
            (await channelStates.SetChannelDownAsync(down, Ct)).Value,
            (await channelStates.SetChannelUpAsync(_channel, ChannelDownReason.Errors, _now, Ct)).Value,
            (await channelStates.GetChannelStatesAsync(_now, Ct)).Value,
            (await channelStates.TryStartChannelCheckAsync(_channel, _now, _now, Ct)).Value);

        // Assert
        Assert.Equal((2, counts, 3, downs, true, false, states, true), results);
    }

    [Fact]
    public async Task ReleaseAsync_InnerCount_ReturnsTheSameCountAndCountsNoTraffic_D457()
    {
        // Arrange
        var inner = Substitute.For<IEachOutboxRole>();
        OutgoingMessage[] messages = [TrafficMessages.AnOutgoingMessage(), TrafficMessages.AnOutgoingMessage()];
        inner.ReleaseAsync(messages, _now, Ct).Returns(2);
        await using var host = TrafficMonitorHost.Start(outbox: inner);
        await using var watch = host.Watch("north");

        // Act
        var released = await host.Outbox.ReleaseAsync(messages, _now, Ct);

        // Assert
        var seconds = await host.AdvanceAsync(watch, 2);
        Assert.Equal((2, 0), (released.Value, seconds[1].Outgoing.Count));
        _ = inner.Received(1).ReleaseAsync(messages, _now, Ct);
    }

    [Fact]
    public async Task CheckHealthAsync_InnerError_ReturnsTheSameError()
    {
        // Arrange
        var expected = new Failure(FailureTypes.Unavailable);
        var inner = Substitute.For<IEachOutboxRole>();
        inner.CheckHealthAsync(Ct).Returns(expected);
        await using var provider = BuildWith(inner, enableLogging: false);

        // Act
        var error = await ((IStoreHealthCheck)provider.GetRequiredService<IOutboxDispatchStore>()).CheckHealthAsync(Ct);

        // Assert
        Assert.Same(expected, error);
        _ = inner.Received(1).CheckHealthAsync(Ct);
    }

    private static ServiceProvider BuildWith(IOutboxDispatchStore inner, bool enableLogging)
    {
        var services = TestHost.CreateServices();
        services.AddMsgHatch(o => o.EnableLogging = enableLogging).UseTrafficMonitoring().UseOutboxDispatchStore(_ => inner);
        return services.Build();
    }
}
