using ExampleApp.Traffic;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;
using MsgHatch.Domain.Outbox;
using MsgHatch.Domain.Routing;
using Microsoft.Extensions.Time.Testing;
using MsgHatch.Domain.Tests.Unit.TestTypes;
using NSubstitute;
using static ExampleApp.Tests.Unit.TestTypes.ExampleHost;
using static ExampleApp.Tests.Unit.TestTypes.TrafficMessages;

namespace ExampleApp.Tests.Unit.Traffic;

/// <summary>The traffic wrapper of the outbox dispatch store (D337): a try counts after the inner store records it.</summary>
public sealed class TrafficOutboxDispatchStoreUnitTests
{
    private static readonly DateTime _now = new(2030, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly ChannelId _channel = new("SignalR");
    private readonly IOutboxDispatchStore _inner = Substitute.For<IOutboxDispatchStore>();
    private static readonly long _second = TestHost.Start.ToUnixTimeSeconds();
    private readonly TrafficCounter _counter = new(new FakeTimeProvider(TestHost.Start));

    [Theory]
    [InlineData(PublishOutcome.Succeeded, false)]
    [InlineData(PublishOutcome.Suppressed, true)]
    [InlineData(PublishOutcome.TransientError, false)]
    public async Task RecordTryAsync_InnerRecords_CountsOneTryWithTheTargetAndTheOutcome(PublishOutcome outcome, bool test)
    {
        // Arrange
        var message = AnOutgoingMessage(kind: DeliveryTargetKind.Company, targetId: "100", type: "C", flags: test ? MessageFlags.Test : MessageFlags.None);
        var publishTry = ATry(outcome);
        _inner.RecordTryAsync(message, publishTry, null, Ct).Returns((Error?)null);
        var store = new TrafficOutboxDispatchStore(_inner, _counter);

        // Act
        var error = await store.RecordTryAsync(message, publishTry, null, Ct);

        // Assert
        var expected = new TryKey(TenantKey.For(North), new DeliveryTarget(DeliveryTargetKind.Company, "100"), "C", "SignalR", outcome, test);
        Assert.Null(error);
        Assert.Equal([(expected, 1L)], Tries(_counter.Take(_second)));
        await _inner.Received(1).RecordTryAsync(message, publishTry, null, Ct);
    }

    [Fact]
    public async Task RecordTryAsync_InnerGivesAnError_GivesTheErrorAndCountsNothing()
    {
        // Arrange
        var message = AnOutgoingMessage();
        var publishTry = ATry();
        var failed = new Error(Errors.Unavailable, "down");
        _inner.RecordTryAsync(message, publishTry, null, Ct).Returns(failed);
        var store = new TrafficOutboxDispatchStore(_inner, _counter);

        // Act
        var error = await store.RecordTryAsync(message, publishTry, null, Ct);

        // Assert
        Assert.Same(failed, error);
        Assert.Empty(Tries(_counter.Take(_second)));
    }

    [Fact]
    public async Task RecordTryAsync_InnerThrows_ThrowsAndCountsNothing()
    {
        // Arrange
        var message = AnOutgoingMessage();
        var publishTry = ATry();
        _inner.RecordTryAsync(message, publishTry, null, Ct).Returns<ValueTask<Error?>>(_ => throw new InvalidOperationException("store"));
        var store = new TrafficOutboxDispatchStore(_inner, _counter);

        // Act
        var exception = await Record.ExceptionAsync(async () => await store.RecordTryAsync(message, publishTry, null, Ct));

        // Assert
        Assert.Equal((typeof(InvalidOperationException), 0), (exception?.GetType(), Tries(_counter.Take(_second)).Count));
    }

    [Fact]
    public async Task ClaimDueAsync_AnyCall_GivesTheResultOfTheInnerStore()
    {
        // Arrange
        var claimed = new ClaimResult<OutgoingMessage>([AnOutgoingMessage()], NextDueAtUtc: _now);
        _inner.ClaimDueAsync(_channel, 10, _now, TimeSpan.FromSeconds(30), Ct).Returns(claimed);
        var store = new TrafficOutboxDispatchStore(_inner, _counter);

        // Act
        var result = await store.ClaimDueAsync(_channel, 10, _now, TimeSpan.FromSeconds(30), Ct);

        // Assert
        Assert.Same(claimed, result.Value);
    }

    [Fact]
    public async Task DeleteTestDataAsync_AnyCall_GivesTheResultOfTheInnerStore()
    {
        // Arrange
        _inner.DeleteTestDataAsync(Ct).Returns(3);
        var store = new TrafficOutboxDispatchStore(_inner, _counter);

        // Act
        var result = await store.DeleteTestDataAsync(Ct);

        // Assert
        Assert.Equal(3, result.Value);
    }

    [Fact]
    public async Task CountAsync_AnyCall_GivesTheResultOfTheInnerStore()
    {
        // Arrange
        var query = new TrafficQuery(IncludeTest: true);
        IReadOnlyList<MessageCount> counts = [];
        _inner.CountAsync(query, Ct).Returns(ErrorOr<IReadOnlyList<MessageCount>>.ForValue(counts));
        var store = new TrafficOutboxDispatchStore(_inner, _counter);

        // Act
        var result = await store.CountAsync(query, Ct);

        // Assert
        Assert.Same(counts, result.Value);
    }

    [Fact]
    public async Task PurgeAsync_AnyCall_GivesTheResultOfTheInnerStore()
    {
        // Arrange
        _inner.PurgeAsync(_now, 100, Ct).Returns(7);
        var store = new TrafficOutboxDispatchStore(_inner, _counter);

        // Act
        var result = await store.PurgeAsync(_now, 100, Ct);

        // Assert
        Assert.Equal(7, result.Value);
    }

    [Fact]
    public async Task GetDownChannelsAsync_AnyCall_GivesTheResultOfTheInnerStore()
    {
        // Arrange
        IReadOnlyList<ChannelDown> down = [ADown()];
        _inner.GetDownChannelsAsync(Ct).Returns(ErrorOr<IReadOnlyList<ChannelDown>>.ForValue(down));
        var store = new TrafficOutboxDispatchStore(_inner, _counter);

        // Act
        var result = await store.GetDownChannelsAsync(Ct);

        // Assert
        Assert.Same(down, result.Value);
    }

    [Fact]
    public async Task SetChannelDownAsync_AnyCall_GivesTheResultOfTheInnerStore()
    {
        // Arrange
        var down = ADown();
        _inner.SetChannelDownAsync(down, Ct).Returns(true);
        var store = new TrafficOutboxDispatchStore(_inner, _counter);

        // Act
        var result = await store.SetChannelDownAsync(down, Ct);

        // Assert
        Assert.True(result.Value);
    }

    [Fact]
    public async Task SetChannelUpAsync_AnyCall_GivesTheResultOfTheInnerStore()
    {
        // Arrange
        _inner.SetChannelUpAsync(_channel, ChannelDownReason.Operator, _now, Ct).Returns(true);
        var store = new TrafficOutboxDispatchStore(_inner, _counter);

        // Act
        var result = await store.SetChannelUpAsync(_channel, ChannelDownReason.Operator, _now, Ct);

        // Assert
        Assert.True(result.Value);
    }

    [Fact]
    public async Task GetChannelStatesAsync_AnyCall_GivesTheResultOfTheInnerStore()
    {
        // Arrange
        var failed = new Error(Errors.Unavailable, "down");
        _inner.GetChannelStatesAsync(_now, Ct).Returns(failed);
        var store = new TrafficOutboxDispatchStore(_inner, _counter);

        // Act
        var result = await store.GetChannelStatesAsync(_now, Ct);

        // Assert
        Assert.Same(failed, result.Error);
    }

    [Fact]
    public async Task TryStartChannelCheckAsync_AnyCall_GivesTheResultOfTheInnerStore()
    {
        // Arrange
        var next = _now.AddMinutes(1);
        _inner.TryStartChannelCheckAsync(_channel, _now, next, Ct).Returns(true);
        var store = new TrafficOutboxDispatchStore(_inner, _counter);

        // Act
        var result = await store.TryStartChannelCheckAsync(_channel, _now, next, Ct);

        // Assert
        Assert.True(result.Value);
    }

    private static ChannelDown ADown() =>
        new(_channel, ChannelDownReason.Operator, _now, NextCheckAtUtc: null, ErrorCode: null, ErrorName: null, Note: "pause");

    private static List<(TryKey Key, long Tries)> Tries(TrafficSnapshot snapshot) => [.. snapshot.Tries.Select(static count => (count.Key, count.Tries))];
}
