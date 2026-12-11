using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Routing;
using MsgHatch.Domain.Traffic;
using MsgHatch.Subscriptions.DependencyInjection;
using MsgHatch.Subscriptions.Management;
using MsgHatch.Subscriptions.Tests.Unit.TestTypes;
using MsgHatch.Tests.Shared;

namespace MsgHatch.Subscriptions.Tests.Unit;

/// <summary>The examples of the README of the package run as tests, and the README check compares them (D311).</summary>
public sealed class ReadmeUnitTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void Readme_Snippets_EqualTheirSources() => ReadmeCheck.AssertSnippets();

    [Fact]
    public void Readme_OptionsTables_NameEachOption() => ReadmeCheck.AssertOptionsTables();

    [Fact]
    public async Task UseSubscriptions_ReadmeSetup_ResolvesTheSubscriptionQueries()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseInMemoryStores();

        // Act
        #region readme:setup
        services.AddMsgHatch()
            .UseSubscriptions()
            .UseRecipientDirectory<ShopRecipients>()
            .UseInMemorySubscriptionStore();
        #endregion
        await using var provider = services.Build();

        // Assert
        await using var scope = provider.CreateAsyncScope();
        var subscriptions = await scope.ServiceProvider.GetRequiredService<ISubscriptionQueries>().GetSubscriptionsAsync(new SubscriptionQuery {  }, Ct);
        Assert.Empty(subscriptions.Value.Items);
    }

    [Fact]
    public async Task UseSubscriptions_ReadmeTraffic_ReadsTheCompanyOfAUserFromTheDirectory()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseInMemoryStores().UseInMemorySubscriptionStore();

        // Act
        #region readme:traffic
        services.AddMsgHatch()
            .UseTrafficMonitoring()
            .UseSubscriptions()
            .UseRecipientDirectory<ShopRecipients>();
        #endregion
        await using var provider = services.Build();

        // Assert
        var companies = await provider.GetRequiredService<ITrafficScopeResolver>()
            .CompaniesOfAsync(TenantKey.None, [new DeliveryTarget(DeliveryTargetKind.User, "1")], Ct);
        Assert.Equal(["100"], companies);
    }

    private sealed class ShopRecipients : IRecipientDirectory
    {
        public ValueTask<FailureOr<IReadOnlyList<UserProfile>>> GetUsersAsync(IReadOnlyList<UserId> users, CancellationToken ct) =>
            ValueTask.FromResult(FailureOr<IReadOnlyList<UserProfile>>.ForValue([.. users.Select(static user => TestSubscriptions.AUser(user.Value, company: "100"))]));

        public ValueTask<FailureOr<IReadOnlyList<UserProfile>>> GetCompanyUsersAsync(CompanyId company, CancellationToken ct) =>
            ValueTask.FromResult(FailureOr<IReadOnlyList<UserProfile>>.ForValue([]));

        public ValueTask<FailureOr<IReadOnlyList<CompanyProfile>>> GetCompaniesAsync(IReadOnlyList<CompanyId> companies, CancellationToken ct) =>
            ValueTask.FromResult(FailureOr<IReadOnlyList<CompanyProfile>>.ForValue([]));
    }
}
