using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Subscriptions.Tests.Unit.TestTypes;

namespace MsgHatch.Subscriptions.Tests.Unit.Contracts;

/// <summary>
/// The parallel writes of the EF Core subscription store (D385, D523): the serializable transaction of a write ends one of
/// two parallel writes with a database error, and the store tries it again, so a correct request never gives
/// <see cref="FailureTypes.Unavailable"/>. The class is not a contract of <see cref="ISubscriptionStore"/>, because another store
/// has no such transaction. It has one subclass on SQLite and one on each server of the provider packages. Each test resets
/// the data before and after it.
/// </summary>
/// <typeparam name="TStore">The store type.</typeparam>
public abstract class ParallelSubscriptionWritesTestsBase<TStore> : IAsyncLifetime
    where TStore : class, ISubscriptionStore
{
    private const int _callers = 8;

    private readonly TStore _store;
    private readonly ISubscriptionStoreTestData _testData;

    protected ParallelSubscriptionWritesTestsBase(TStore store, ISubscriptionStoreTestData testData)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(testData);
        _store = store;
        _testData = testData;
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync() => _testData.ResetAsync(Ct);

    public ValueTask DisposeAsync()
    {
        GC.SuppressFinalize(this);
        return _testData is IAsyncDisposable ownedStorage ? ownedStorage.DisposeAsync() : _testData.ResetAsync(Ct);
    }

    [Theory]
    [InlineData(8)]
    [InlineData(32)]
    public async Task AddAsync_ParallelAddsOfDifferentOwners_StoresEachOne(int callers)
    {
        // Arrange
        var subscriptions = OfOwners(callers);

        // Act
        var errors = await AddInParallelAsync(subscriptions);

        // Assert
        var stored = await _store.FindForDeliveryAsync(Scenario.S6.Type, [], [.. subscriptions.Select(static s => s.Owner.User!.Value)], Ct);
        Assert.Equal(Enumerable.Repeat((int?)null, callers), errors.Select(static error => error?.Type.Code));
        Assert.Equal(subscriptions.Select(static s => s.Id).Order(), stored.Value.Select(static s => s.Id).Order());
    }

    [Fact]
    public async Task AddAsync_8ParallelAddsOfOneOwner_GivesOneSuccessAndConflictForEachOther()
    {
        // Arrange
        var subscriptions = OfOneOwner(_callers);

        // Act
        var errors = await AddInParallelAsync(subscriptions);

        // Assert
        Assert.Equal(
            [null, .. Enumerable.Repeat((int?)409, _callers - 1)],
            errors.Select(static error => error?.Type.Code).Order());
    }

    /// <summary>One subscription for each owner: the same type and channel, and a user id of its own.</summary>
    protected static Subscription[] OfOwners(int count) =>
        [.. Enumerable.Range(1, count).Select(number => Scenario.S6 with { Id = Guid.NewGuid(), Owner = SubscriptionOwner.ForUser(new UserId($"u{number}")) })];

    /// <summary>One subscription for each caller with the owner key of <see cref="Scenario.S6"/> and an id of its own.</summary>
    protected static Subscription[] OfOneOwner(int count) =>
        [.. Enumerable.Range(1, count).Select(static _ => Scenario.S6 with { Id = Guid.NewGuid() })];

    /// <summary>
    /// Adds each subscription from its own thread of the pool, so the calls run at the same time also on SQLite, whose async
    /// calls complete in the calling thread. An exception of a call ends the test. A hang ends it after
    /// <see cref="TestHost.HangGuard"/>.
    /// </summary>
    protected async Task<Failure?[]> AddInParallelAsync(IReadOnlyList<Subscription> subscriptions)
    {
        using var hang = new CancellationTokenSource(TestHost.HangGuard, TimeProvider.System);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(Ct, hang.Token);
        var token = linked.Token;
        return await Task.WhenAll(subscriptions.Select(subscription => Task.Run(async () => await _store.AddAsync(subscription, token), token)));
    }
}
