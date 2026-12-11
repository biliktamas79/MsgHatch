using Bunit;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.AdminUI.Blazor;
using MsgHatch.AdminUI.Blazor.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;
using MsgHatch.Subscriptions.AdminUI.Blazor.Tests.Unit.TestTypes;
using NSubstitute;
using static MsgHatch.Subscriptions.AdminUI.Blazor.Tests.Unit.TestTypes.SubscriptionTestData;

namespace MsgHatch.Subscriptions.AdminUI.Blazor.Tests.Unit;

/// <summary>The column "Subscriptions" of the message types page of the core admin UI (D276).</summary>
public sealed class SubscriptionCountColumnUnitTests : SubscriptionPageContext
{
    private readonly IRegistryQueries _registry = Substitute.For<IRegistryQueries>();

    public SubscriptionCountColumnUnitTests()
    {
        _registry.GetMessageTypesAsync(Arg.Any<CancellationToken>()).Returns(Ok<IReadOnlyList<RegistryMessageType>>(
        [
            new RegistryMessageType
            {
                Type = Requests,
                DisplayName = null,
                Description = null,
                Channels = [Fax],
                Enabled = true,
                DisabledChannels = [],
                Revision = 0,
            },
            new RegistryMessageType
            {
                Type = Notices,
                DisplayName = null,
                Description = null,
                Channels = [Fax],
                Enabled = true,
                DisabledChannels = [],
                Revision = 0,
            },
        ]));
        Services.AddKeyedSingleton(TenantKey.None, _registry);
        Services.AddMsgHatchAdminUI();
    }

    [Fact]
    public void Render_StoredSubscriptions_ShowsTheCountOfEachLevelAlsoForZero()
    {
        // Arrange
        GivenCounts(new SubscriptionCount(Requests, SubscriptionLevel.Company, 2), new SubscriptionCount(Requests, SubscriptionLevel.User, 1));

        // Act
        var cut = Render<MessageTypeListPage>();

        // Assert
        Assert.Equal(
            ["Default 0|Company 2|User 1", "Default 0|Company 0|User 0"],
            cut.FindAll("tr[data-row]").Select(static row => string.Join('|', row.QuerySelectorAll("td[data-column=Subscriptions] [data-item]").Select(static item => item.TextContent))));
        Queries.Received(1).CountSubscriptionsAsync(new SubscriptionQuery {  }, Arg.Any<CancellationToken>());
        Queries.DidNotReceiveWithAnyArgs().GetSubscriptionsAsync(default!, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Render_Counts_LinkEachCountToTheSubscriptionListWithItsMessageTypeAndLevel()
    {
        // Arrange
        GivenCounts();

        // Act
        var cut = Render<MessageTypeListPage>();

        // Assert
        Assert.Equal(
            [
                "msghatch/subscriptions?type=Requests&level=Default",
                "msghatch/subscriptions?type=Requests&level=Company",
                "msghatch/subscriptions?type=Requests&level=User",
            ],
            cut.FindAll("tr[data-row]")[0].QuerySelectorAll("td[data-column=Subscriptions] a[data-item]").Select(static link => link.GetAttribute("href")));
        Queries.Received(1).CountSubscriptionsAsync(new SubscriptionQuery {  }, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Render_SubscriptionsUnavailable_ShowsTheErrorOfTheColumnAboveTheList()
    {
        // Arrange
        Queries.CountSubscriptionsAsync(Arg.Any<SubscriptionQuery>(), Arg.Any<CancellationToken>()).Returns(Fail<IReadOnlyList<SubscriptionCount>>(FailureTypes.Unavailable));

        // Act
        var cut = Render<MessageTypeListPage>();

        // Assert
        Assert.Equal(
            ($"Subscriptions: {AdminErrors.UnavailableText}", 2),
            (cut.Find("[data-column-error=Subscriptions]").TextContent, cut.FindAll("tr[data-row]").Count));
        Queries.Received(1).CountSubscriptionsAsync(new SubscriptionQuery {  }, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Render_RegisteredMessageTypesThatTheColumnCannotRead_ShowsTheErrorOfTheColumn()
    {
        // Arrange
        GivenCounts();
        _registry.GetMessageTypesAsync(Arg.Any<CancellationToken>()).Returns(
            Ok<IReadOnlyList<RegistryMessageType>>([new RegistryMessageType
            {
                Type = Requests,
                DisplayName = null,
                Description = null,
                Channels = [Fax],
                Enabled = true,
                DisabledChannels = [],
                Revision = 0,
            }]),
            Fail<IReadOnlyList<RegistryMessageType>>(FailureTypes.Rejected));

        // Act
        var cut = Render<MessageTypeListPage>();

        // Assert
        Assert.Equal($"Subscriptions: {AdminErrors.RejectedText}", cut.Find("[data-column-error=Subscriptions]").TextContent);
        _registry.Received(2).GetMessageTypesAsync(Arg.Any<CancellationToken>());
        Queries.DidNotReceiveWithAnyArgs().CountSubscriptionsAsync(default!, Arg.Any<CancellationToken>());
    }

    private void GivenCounts(params SubscriptionCount[] counts) =>
        Queries.CountSubscriptionsAsync(Arg.Any<SubscriptionQuery>(), Arg.Any<CancellationToken>()).Returns(Ok<IReadOnlyList<SubscriptionCount>>(counts));
}
