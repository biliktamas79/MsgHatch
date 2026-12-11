using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using NSubstitute;
using NSubstitute.Core;

namespace MsgHatch.Subscriptions.Tests.Unit.TestTypes;

/// <summary>
/// Substitutes for the subscription store and the recipient directory that answer from given data, and the calls that
/// they received in the form <c>FindForDeliveryAsync(A; c:100; u:1,2)</c>. <c>FindForDeliveryAsync</c> of the store gives
/// the default subscriptions and the subscriptions of the given companies and users, as a real store does.
/// <c>QueryAsync</c> of the store reads only the message type filter and the page of the query.
/// </summary>
public static class ScenarioDoubles
{
    public static ISubscriptionStore AStore(IReadOnlyList<Subscription> subscriptions)
    {
        var store = Substitute.For<ISubscriptionStore>();
        store.FindForDeliveryAsync(default, default!, default!, default).ReturnsForAnyArgs(call => ValueTask.FromResult(
            FailureOr<IReadOnlyList<Subscription>>.ForValue(ForDelivery(
                subscriptions, call.ArgAt<MessageType>(0), call.ArgAt<IReadOnlyList<CompanyId>>(1), call.ArgAt<IReadOnlyList<UserId>>(2)))));
        store.QueryAsync(default!, default).ReturnsForAnyArgs(call => ValueTask.FromResult(FailureOr<SubscriptionPage>.ForValue(SubscriptionPage.Of(
            call.ArgAt<SubscriptionQuery>(0).Type is { } type ? Scenario.SubscriptionsOf(type.Name, subscriptions) : subscriptions,
            call.ArgAt<SubscriptionQuery>(0)))));
        return store;
    }

    public static IRecipientDirectory ADirectory(IReadOnlyList<UserProfile> users, IReadOnlyList<CompanyProfile> companies)
    {
        var directory = Substitute.For<IRecipientDirectory>();
        directory.GetUsersAsync(default!, default).ReturnsForAnyArgs(call => ValueTask.FromResult(
            FailureOr<IReadOnlyList<UserProfile>>.ForValue([.. users.Where(user => call.ArgAt<IReadOnlyList<UserId>>(0).Contains(user.Id))])));
        directory.GetCompanyUsersAsync(default, default).ReturnsForAnyArgs(call => ValueTask.FromResult(
            FailureOr<IReadOnlyList<UserProfile>>.ForValue([.. users.Where(user => user.Company == call.ArgAt<CompanyId>(0))])));
        directory.GetCompaniesAsync(default!, default).ReturnsForAnyArgs(call => ValueTask.FromResult(
            FailureOr<IReadOnlyList<CompanyProfile>>.ForValue([.. companies.Where(company => call.ArgAt<IReadOnlyList<CompanyId>?>(0)?.Contains(company.Id) == true)])));
        return directory;
    }

    public static IRecipientDirectory AScenarioDirectory() => ADirectory(Scenario.Users, Scenario.Companies);

    public static ISubscriptionStore AScenarioStore() => AStore(Scenario.Subscriptions);

    private static IReadOnlyList<Subscription> ForDelivery(
        IReadOnlyList<Subscription> subscriptions, MessageType type, IReadOnlyList<CompanyId> companies, IReadOnlyList<UserId> users) =>
        [.. subscriptions.Where(subscription => subscription.Type == type && subscription.Owner.Level switch
        {
            SubscriptionLevel.Default => true,
            SubscriptionLevel.Company => companies.Contains(subscription.Owner.Company!.Value),
            _ => users.Contains(subscription.Owner.User!.Value),
        })];

    public static string[] Calls(object substitute) =>
        [.. substitute.ReceivedCalls().Select(static call => $"{call.GetMethodInfo().Name}({string.Join("; ", Arguments(call))})")];

    private static IEnumerable<string> Arguments(ICall call) =>
        call.GetArguments().Where(static argument => argument is not CancellationToken).Select(static argument => argument switch
        {
            MessageType type => type.Name,
            CompanyId company => $"c:{company.Value}",
            IReadOnlyList<CompanyId> companies => $"c:{string.Join(',', companies.Select(static company => company.Value))}",
            IReadOnlyList<UserId> users => $"u:{string.Join(',', users.Select(static user => user.Value))}",
            _ => argument?.ToString() ?? "null",
        });
}
