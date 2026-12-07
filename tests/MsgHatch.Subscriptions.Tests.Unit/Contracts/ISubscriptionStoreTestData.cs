namespace MsgHatch.Subscriptions.Tests.Unit.Contracts;

/// <summary>
/// What the subscription store interface cannot do: reset the storage of all tenant keys. Test data that owns its storage
/// implements <see cref="IAsyncDisposable"/>, and the contract class disposes it at the end of a test in place of the last
/// reset.
/// </summary>
public interface ISubscriptionStoreTestData
{
    ValueTask ResetAsync(CancellationToken ct);
}
