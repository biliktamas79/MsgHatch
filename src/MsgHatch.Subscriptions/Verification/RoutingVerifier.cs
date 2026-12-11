using Microsoft.Extensions.Options;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Pipeline;
using MsgHatch.Domain.Routing;
using MsgHatch.Subscriptions.DependencyInjection;

namespace MsgHatch.Subscriptions.Verification;

/// <summary>
/// The routing verifier on the subscription store and the recipient directory of its key (D85, D116, D126). For each
/// variation, it runs the routing procedure of the subscription router with a test profile, and the routing reads the store
/// with the scope of the test event, as for a real event (D489). It composes the routes with
/// <see cref="INotificationService.PreviewAsync{TEvent}"/>, so it stores nothing and sends nothing (D100, section 4.18). It
/// runs <see cref="RoutingVerificationRules"/> first (D248), and then the limit of 1,000 variations (D489).
/// </summary>
internal sealed class RoutingVerifier(
    ISubscriptionStore store,
    IRecipientDirectory directory,
    IMessageRegistry registry,
    IEnumerable<ISubscriptionMessage> messages,
    INotificationService notifications,
    TimeProvider time,
    IOptions<MsgHatchOptions> options,
    TenantKey key,
    IServiceProvider services)
    : IRoutingVerifier
{
    private const int _maxVariations = 1000;

    public async ValueTask<FailureOr<RoutingVerificationReport>> VerifyAsync(RoutingVerificationRequest request, CancellationToken ct)
    {
        if (RoutingVerificationRules.Check(request) is { } invalid)
        {
            return invalid;
        }

        List<(MessageType Type, ISubscriptionMessage Message)> scoped = [.. ScopedMessageTypes(request.Type)];
        if (TooManyVariations(request, scoped) is { } tooMany)
        {
            return tooMany;
        }

        var profiles = await directory.GetUsersAsync(request.TestUsers, ct);
        if (profiles.IsFailure)
        {
            return profiles.Failure;
        }

        var run = new VerificationRun(request, store, profiles.Value);
        foreach (var (type, message) in scoped)
        {
            if (message.TestCaseCount == 0)
            {
                run.SkipMessageTypeWithNoTestEvent(type);
                continue;
            }

            run.StartMessageType(type);
            var error = await message.VerifyAsync(this, run, type, ct);
            if (error is not null)
            {
                return error;
            }
        }

        return run.Report();
    }

    /// <summary>
    /// The sum, for each verified message type, of its test cases times the test users times the languages, above the limit
    /// of 1,000 gives <see cref="FailureTypes.ValidationFailed"/> before a read of the store or the directory (D489).
    /// </summary>
    private static Failure? TooManyVariations(RoutingVerificationRequest request, List<(MessageType Type, ISubscriptionMessage Message)> scoped)
    {
        var count = scoped.Sum(static item => (long)item.Message.TestCaseCount) * request.TestUsers.Count * request.Languages.Count;
        return count > _maxVariations
            ? new Failure(
                FailureTypes.ValidationFailed,
                $"A verification must have at most {_maxVariations} variations of a test case, a test user, and a language. It has {count}. "
                + "Use fewer test users or languages, or verify one message type.")
            : null;
    }

    /// <summary>
    /// Checks each test case, test user, and language of one message type, and gives back only an error of a read of the
    /// store (D495) or a cancellation.
    /// </summary>
    public async ValueTask<Failure?> VerifyTestCasesAsync<TEvent>(
        SubscriptionMessage<TEvent> message, MessageType type, VerificationRun run, CancellationToken ct)
    {
        foreach (var (testCase, create) in message.TestCases)
        {
            foreach (var user in run.Request.TestUsers)
            {
                foreach (var language in run.Request.Languages)
                {
                    var variation = new Variation(type, testCase, language);
                    var error = run.ProfileOf(user) is { } profile
                        ? await CheckAsync(message, variation, create(user), profile with { UiLanguage = language }, run, ct)
                        : run.Fail(variation, new Failure(FailureTypes.NotFound, "The recipient directory has no profile for the test user of this check. Each test user must be a user of the directory."));
                    if (error is not null)
                    {
                        return error;
                    }
                }
            }
        }

        return null;
    }

    private async ValueTask<Failure?> CheckAsync<TEvent>(
        SubscriptionMessage<TEvent> message, Variation variation, TEvent domainEvent, UserProfile testProfile, VerificationRun run,
        CancellationToken ct)
    {
        var router = new SubscriptionRouter<TEvent>(
            run.Store, new TestProfileDirectory(directory, testProfile), registry, options, message,
            SubscriptionLoggers.For<SubscriptionRouter<TEvent>>(services));
        var context = new MessageContext(Guid.CreateVersion7(time.GetUtcNow()), key.Tenant, MessageFlags.Test);
        var resolution = await router.ResolveAsync(domainEvent, variation.Type, context, ct);
        if (resolution.IsFailure)
        {
            return run.Fail(variation, resolution.Failure);
        }

        var results = await notifications.PreviewAsync(domainEvent, context, resolution.Value.Deliveries, ct);
        if (results.IsFailure)
        {
            return run.Fail(variation, results.Failure);
        }

        run.Add(variation, resolution.Value, results.Value);
        return null;
    }

    private IEnumerable<(MessageType Type, ISubscriptionMessage Message)> ScopedMessageTypes(MessageType? only)
    {
        foreach (var descriptor in registry.MessageTypes)
        {
            if ((only is null || descriptor.Type == only)
                && messages.FirstOrDefault(message => message.HasScope && message.EventType == descriptor.EventType) is { } scoped)
            {
                yield return (descriptor.Type, scoped);
            }
        }
    }
}
