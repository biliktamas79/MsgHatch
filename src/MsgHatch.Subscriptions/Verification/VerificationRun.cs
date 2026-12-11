using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Pipeline;
using MsgHatch.Subscriptions.Resolution;

namespace MsgHatch.Subscriptions.Verification;

/// <summary>One variation of a routing verification: a message type, a test case, and a language (section 4.18).</summary>
internal readonly record struct Variation(MessageType Type, string TestCase, string Language);

/// <summary>
/// The state of one call of <see cref="IRoutingVerifier.VerifyAsync"/>: the store that keeps each subscription that a read
/// gave, the profiles of the test users, the rows, and the subscriptions that a variation used (section 4.18, D489).
/// </summary>
internal sealed class VerificationRun(
    RoutingVerificationRequest request, ISubscriptionStore store, IReadOnlyList<UserProfile> testProfiles)
{
    private readonly List<RoutingCheck> _checks = [];
    private readonly HashSet<Guid> _used = [];
    private readonly HashSet<MessageType> _verifiedTypes = [];

    public RoutingVerificationRequest Request => request;

    /// <summary>The store of the routing procedure: the store of the verifier, which keeps each subscription that a read gave.</summary>
    public RecordingSubscriptionStore Store { get; } = new(store);

    public UserProfile? ProfileOf(UserId user) => testProfiles.FirstOrDefault(profile => profile.Id == user);

    public void SkipMessageTypeWithNoTestEvent(MessageType type) =>
        _checks.Add(new RoutingCheck(type, null, null, null, null, null, RoutingCheckOutcome.Skipped, null, null, null));

    public void StartMessageType(MessageType type) => _verifiedTypes.Add(type);

    /// <summary>
    /// Adds a failed row for the error of one variation (D160, D161). Gives back an error of a read of the store (D495) or a
    /// cancellation, which ends the verification.
    /// </summary>
    public Failure? Fail(Variation variation, Failure error)
    {
        if (Store.ReadError is { } storeError)
        {
            return storeError;
        }

        if (error.Type == FailureTypes.OperationCancelled)
        {
            return error;
        }

        _checks.Add(new RoutingCheck(
            variation.Type, variation.TestCase, null, null, null, variation.Language, RoutingCheckOutcome.Failed, error.Type.Code,
            error.Type.Name, null));
        return null;
    }

    public void Add(Variation variation, SubscriptionResolution resolution, IReadOnlyList<RouteResult> results)
    {
        foreach (var decision in resolution.OptOuts)
        {
            Use(decision.OptOut, decision.Skipped);
        }

        if (results.Count == 0)
        {
            AddNoDelivery(variation, resolution.OptOuts);
            return;
        }

        foreach (var result in results)
        {
            var trace = (ResolutionTrace)result.Route.Trace!;
            Use(trace.Applied, trace.Skipped);
            _checks.Add(new RoutingCheck(
                variation.Type, variation.TestCase, trace.Applied.Owner, result.Route.Target, result.Route.Channel, result.Route.Language,
                result.Message is null ? RoutingCheckOutcome.Failed : RoutingCheckOutcome.Passed, result.Failure?.Type.Code,
                result.Failure?.Type.Name, trace));
        }
    }

    /// <summary>
    /// Gives the report, with a skipped row for each kept subscription of a verified message type that no variation used. A
    /// subscription outside the scopes of the test events has no row, because no read gave it (D489).
    /// </summary>
    public RoutingVerificationReport Report()
    {
        foreach (var subscription in Store.Kept)
        {
            if (_verifiedTypes.Contains(subscription.Type) && !_used.Contains(subscription.Id))
            {
                _checks.Add(new RoutingCheck(
                    subscription.Type, null, subscription.Owner, null, subscription.Channel, null, RoutingCheckOutcome.Skipped, null, null, null));
            }
        }

        return new RoutingVerificationReport(_checks);
    }

    private void AddNoDelivery(Variation variation, IReadOnlyList<OptOutDecision> optOuts) =>
        _checks.Add(new RoutingCheck(
            variation.Type, variation.TestCase, optOuts.Count == 0 ? null : optOuts[0].OptOut.Owner, null, null, variation.Language,
            RoutingCheckOutcome.Passed, null, null, null));

    private void Use(SubscriptionSource applied, IReadOnlyList<SkippedSubscription> skipped)
    {
        _used.Add(applied.Id);
        foreach (var subscription in skipped)
        {
            _used.Add(subscription.Subscription.Id);
        }
    }
}
