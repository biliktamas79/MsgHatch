using ExampleApp.Traffic;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Inbox;
using Microsoft.Extensions.Time.Testing;
using MsgHatch.Domain.Tests.Unit.TestTypes;
using NSubstitute;
using static ExampleApp.Tests.Unit.TestTypes.ExampleHost;
using static ExampleApp.Tests.Unit.TestTypes.TrafficMessages;

namespace ExampleApp.Tests.Unit.Traffic;

/// <summary>The traffic wrapper of the inbox dispatch store (D337): an event counts after the inner store completes or fails it.</summary>
public sealed class TrafficInboxDispatchStoreUnitTests
{
    private static readonly DateTime _now = new(2030, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private readonly IInboxDispatchStore _inner = Substitute.For<IInboxDispatchStore>();
    private static readonly long _second = TestHost.Start.ToUnixTimeSeconds();
    private readonly TrafficCounter _counter = new(new FakeTimeProvider(TestHost.Start));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CompleteAsync_InnerCompletes_CountsOneProcessedEvent(bool test)
    {
        // Arrange
        var message = AReceivedMessage(South, "B", test ? MessageFlags.Test : MessageFlags.None);
        _inner.CompleteAsync(message, _now, Ct).Returns((Error?)null);
        var store = new TrafficInboxDispatchStore(_inner, _counter);

        // Act
        var error = await store.CompleteAsync(message, _now, Ct);

        // Assert
        Assert.Null(error);
        Assert.Equal([(new ReceivedKey(TenantKey.For(South), "B", test), 1L, 0L)], Received(_counter.Take(_second)));
        await _inner.Received(1).CompleteAsync(message, _now, Ct);
    }

    [Fact]
    public async Task CompleteAsync_InnerGivesAnError_GivesTheErrorAndCountsNothing()
    {
        // Arrange
        var message = AReceivedMessage();
        var failed = new Error(Errors.Unavailable, "down");
        _inner.CompleteAsync(message, _now, Ct).Returns(failed);
        var store = new TrafficInboxDispatchStore(_inner, _counter);

        // Act
        var error = await store.CompleteAsync(message, _now, Ct);

        // Assert
        Assert.Same(failed, error);
        Assert.Empty(Received(_counter.Take(_second)));
    }

    [Fact]
    public async Task FailAsync_InnerRecordsTheFailure_CountsOneFailedTry()
    {
        // Arrange
        var message = AReceivedMessage();
        var next = _now.AddMinutes(1);
        _inner.FailAsync(message, "boom", _now, next, Ct).Returns((Error?)null);
        var store = new TrafficInboxDispatchStore(_inner, _counter);

        // Act
        var error = await store.FailAsync(message, "boom", _now, next, Ct);

        // Assert
        Assert.Null(error);
        Assert.Equal([(new ReceivedKey(TenantKey.For(North), "A", false), 0L, 1L)], Received(_counter.Take(_second)));
        await _inner.Received(1).FailAsync(message, "boom", _now, next, Ct);
    }

    [Fact]
    public async Task FailAsync_InnerGivesAnError_GivesTheErrorAndCountsNothing()
    {
        // Arrange
        var message = AReceivedMessage();
        var failed = new Error(Errors.Unavailable, "down");
        _inner.FailAsync(message, "boom", _now, null, Ct).Returns(failed);
        var store = new TrafficInboxDispatchStore(_inner, _counter);

        // Act
        var error = await store.FailAsync(message, "boom", _now, null, Ct);

        // Assert
        Assert.Same(failed, error);
        Assert.Empty(Received(_counter.Take(_second)));
    }

    [Fact]
    public async Task CompleteAsync_InnerThrows_ThrowsAndCountsNothing()
    {
        // Arrange
        var message = AReceivedMessage();
        _inner.CompleteAsync(message, _now, Ct).Returns<ValueTask<Error?>>(_ => throw new InvalidOperationException("store"));
        var store = new TrafficInboxDispatchStore(_inner, _counter);

        // Act
        var exception = await Record.ExceptionAsync(async () => await store.CompleteAsync(message, _now, Ct));

        // Assert
        Assert.Equal((typeof(InvalidOperationException), 0), (exception?.GetType(), Received(_counter.Take(_second)).Count));
    }

    [Fact]
    public async Task ClaimDueAsync_AnyCall_GivesTheResultOfTheInnerStore()
    {
        // Arrange
        var claimed = new ClaimResult<ReceivedMessage>([AReceivedMessage()], NextDueAtUtc: null);
        _inner.ClaimDueAsync(5, _now, TimeSpan.FromSeconds(30), Ct).Returns(claimed);
        var store = new TrafficInboxDispatchStore(_inner, _counter);

        // Act
        var result = await store.ClaimDueAsync(5, _now, TimeSpan.FromSeconds(30), Ct);

        // Assert
        Assert.Same(claimed, result.Value);
    }

    [Fact]
    public async Task DeleteTestDataAsync_AnyCall_GivesTheResultOfTheInnerStore()
    {
        // Arrange
        _inner.DeleteTestDataAsync(Ct).Returns(2);
        var store = new TrafficInboxDispatchStore(_inner, _counter);

        // Act
        var result = await store.DeleteTestDataAsync(Ct);

        // Assert
        Assert.Equal(2, result.Value);
    }

    [Fact]
    public async Task PurgeAsync_AnyCall_GivesTheResultOfTheInnerStore()
    {
        // Arrange
        _inner.PurgeAsync(_now, 50, Ct).Returns(4);
        var store = new TrafficInboxDispatchStore(_inner, _counter);

        // Act
        var result = await store.PurgeAsync(_now, 50, Ct);

        // Assert
        Assert.Equal(4, result.Value);
    }

    private static List<(ReceivedKey Key, long Processed, long FailedTries)> Received(TrafficSnapshot snapshot) =>
        [.. snapshot.Received.Select(static count => (count.Key, count.Processed, count.FailedTries))];
}
