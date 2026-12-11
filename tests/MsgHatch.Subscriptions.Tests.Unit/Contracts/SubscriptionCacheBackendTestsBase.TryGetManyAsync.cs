using MsgHatch.Domain.Failures;
using MsgHatch.Subscriptions.Caching;
using MsgHatch.Subscriptions.Tests.Unit.TestTypes;

namespace MsgHatch.Subscriptions.Tests.Unit.Contracts;

public abstract partial class SubscriptionCacheBackendTestsBase<TBackend>
{
    [Fact]
    public async Task TryGetManyAsync_Miss_GivesNullAndNoError()
    {
        // Arrange
        string[] keys = ["msghatch:sub:t:t1:A:u:3"];
        var found = new IReadOnlyList<Subscription>?[1];

        // Act
        var failure = await Backend.TryGetManyAsync(keys, found, Ct);

        // Assert
        Assert.Equal(((Failure?)null, (IReadOnlyList<Subscription>?)null), (failure, found[0]));
    }

    [Fact]
    public async Task TryGetManyAsync_Miss_StoresNoEntry()
    {
        // Arrange
        const string key = "msghatch:sub:t:t1:A:u:4";

        // Act
        await ReadAsync(key);

        // Assert
        Assert.False(await TestData.ContainsAsync(key, Ct));
    }

    [Fact]
    public async Task TryGetManyAsync_HitsAndMisses_GivesEachOneAtThePositionOfItsKey()
    {
        // Arrange
        string[] keys = [.. Enumerable.Range(1, 20).Select(static user => $"msghatch:sub:t:t1:A:u:{user}")];
        await Backend.SetManyAsync(
            [.. keys.Where(static (_, index) => index % 3 == 0).Select(static key => new SubscriptionCacheEntry(key, TwoSubscriptions, [TenantTag]))],
            Expiration, Ct);
        var found = new IReadOnlyList<Subscription>?[keys.Length];

        // Act
        var failure = await Backend.TryGetManyAsync(keys, found, Ct);

        // Assert
        Assert.Null(failure);
        Assert.Equal(
            [.. Enumerable.Range(0, 20).Select(static index => index % 3 == 0 ? 2 : (int?)null)],
            found.Select(static subscriptions => subscriptions?.Count));
    }

    [Fact]
    public async Task TryGetManyAsync_NoKey_GivesNoFailure()
    {
        // Act
        var failure = await Backend.TryGetManyAsync(ReadOnlyMemory<string>.Empty, Memory<IReadOnlyList<Subscription>?>.Empty, Ct);

        // Assert
        Assert.Null(failure);
    }

    [Fact]
    public async Task TryGetManyAsync_FoundShorterThanKeys_ThrowsArgumentException()
    {
        // Arrange
        string[] keys = ["msghatch:sub:t:t1:A:u:1", "msghatch:sub:t:t1:A:u:2"];
        var found = new IReadOnlyList<Subscription>?[1]; // one position for two keys

        // Act
        var exception = await Record.ExceptionAsync(async () => await Backend.TryGetManyAsync(keys, found, Ct));

        // Assert
        Assert.IsType<ArgumentException>(exception);
    }

    [Fact]
    public async Task TryGetManyAsync_CancelOfTheCaller_GivesOperationCancelledAfterEachStartedReadEnds()
    {
        // Arrange
        using var hang = new CancellationTokenSource(TestHost.HangGuard, TimeProvider.System);
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(Ct, hang.Token);
        var gate = new CacheReadGate();
        var backend = TestData.WithGatedReads(gate);
        string[] keys = ["msghatch:sub:t:t1:A:d", "msghatch:sub:t:t1:A:c:100", "msghatch:sub:t:t1:A:u:1"];
        var found = new IReadOnlyList<Subscription>?[keys.Length];

        // Act
        var read = Task.Run(() => backend.TryGetManyAsync(keys, found, caller.Token).AsTask(), Ct);
        await gate.WaitForStartsAsync(keys.Length, hang.Token);
        await caller.CancelAsync();
        gate.EndNext();
        var completedAfterTheFirstEnd = read.IsCompleted;
        gate.EndNext();
        gate.EndNext();
        var failure = await read.WaitAsync(hang.Token);

        // Assert
        Assert.Equal((false, 3, (int?)FailureTypes.OperationCancelled.Code), (completedAfterTheFirstEnd, gate.Ended, failure?.Type.Code));
    }
}
