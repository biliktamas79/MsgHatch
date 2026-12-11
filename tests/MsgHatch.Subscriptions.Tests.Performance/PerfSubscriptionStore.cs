using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Subscriptions.Tests.Performance;

/// <summary>
/// The subscription store of the benchmarks. A delivery read gives the subscriptions that it holds, from a result that
/// it made one time, so the store allocates nothing. The other members are not used.
/// </summary>
public sealed class PerfSubscriptionStore : ISubscriptionStore
{
    private static readonly ValueTask<FailureOr<IReadOnlyList<Subscription>>> _subscriptions =
        ValueTask.FromResult(FailureOr<IReadOnlyList<Subscription>>.ForValue(PerfSubscriptions.Subscriptions));

    public ValueTask<FailureOr<IReadOnlyList<Subscription>>> FindForDeliveryAsync(
        MessageType type, IReadOnlyList<CompanyId> companies, IReadOnlyList<UserId> users, CancellationToken ct) => _subscriptions;

    public ValueTask<FailureOr<SubscriptionPage>> QueryAsync(SubscriptionQuery query, CancellationToken ct) =>
        ValueTask.FromResult(FailureOr<SubscriptionPage>.ForValue(new SubscriptionPage(PerfSubscriptions.Subscriptions, Next: null)));

    public ValueTask<FailureOr<IReadOnlyList<SubscriptionCount>>> CountAsync(SubscriptionQuery query, CancellationToken ct) =>
        ValueTask.FromResult(FailureOr<IReadOnlyList<SubscriptionCount>>.ForValue([]));

    public ValueTask<FailureOr<Subscription?>> GetAsync(Guid id, CancellationToken ct) => ValueTask.FromResult(FailureOr<Subscription?>.ForValue(null));

    public ValueTask<Failure?> AddAsync(Subscription subscription, CancellationToken ct) => ValueTask.FromResult<Failure?>(null);

    public ValueTask<Failure?> UpdateAsync(Subscription subscription, int expectedRevision, CancellationToken ct) => ValueTask.FromResult<Failure?>(null);

    public ValueTask<Failure?> DeleteAsync(Guid id, CancellationToken ct) => ValueTask.FromResult<Failure?>(null);
}
