using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Subscriptions.Verification;

/// <summary>
/// The store of the routing procedure of one routing verification (D489). It gives each <see cref="FindForDeliveryAsync"/>
/// call to the store of the verifier, as the routing of a real event does, and keeps each subscription that a result with no
/// error gives, in the order of the first read. It also keeps the first error of a read, which ends the verification (D495).
/// The routing calls no other member, so each other member throws.
/// </summary>
internal sealed class RecordingSubscriptionStore(ISubscriptionStore store) : ISubscriptionStore
{
    private readonly List<Subscription> _kept = [];
    private readonly HashSet<Guid> _keptIds = [];

    /// <summary>Each subscription that a read gave, once.</summary>
    public IReadOnlyList<Subscription> Kept => _kept;

    /// <summary>The first error that a read gave, or null.</summary>
    public Failure? ReadError { get; private set; }

    public async ValueTask<FailureOr<IReadOnlyList<Subscription>>> FindForDeliveryAsync(
        MessageType type, IReadOnlyList<CompanyId> companies, IReadOnlyList<UserId> users, CancellationToken ct)
    {
        var found = await store.FindForDeliveryAsync(type, companies, users, ct);
        if (found.IsFailure)
        {
            ReadError ??= found.Failure;
            return found;
        }

        foreach (var subscription in found.Value)
        {
            if (_keptIds.Add(subscription.Id))
            {
                _kept.Add(subscription);
            }
        }

        return found;
    }

    public ValueTask<FailureOr<SubscriptionPage>> QueryAsync(SubscriptionQuery query, CancellationToken ct) => throw NotRouting();

    public ValueTask<FailureOr<IReadOnlyList<SubscriptionCount>>> CountAsync(SubscriptionQuery query, CancellationToken ct) => throw NotRouting();

    public ValueTask<FailureOr<Subscription?>> GetAsync(Guid id, CancellationToken ct) => throw NotRouting();

    public ValueTask<Failure?> AddAsync(Subscription subscription, CancellationToken ct) => throw NotRouting();

    public ValueTask<Failure?> UpdateAsync(Subscription subscription, int expectedRevision, CancellationToken ct) => throw NotRouting();

    public ValueTask<Failure?> DeleteAsync(Guid id, CancellationToken ct) => throw NotRouting();

    private static NotSupportedException NotRouting() =>
        new("The store of a routing verification serves only FindForDeliveryAsync, because the routing procedure calls only this member.");
}
