using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Routing;
using MsgHatch.Tests.Unit.TestTypes;

namespace MsgHatch.Tests.Unit.Routing;

public sealed class RouteGroupingUnitTests
{
    private static readonly ChannelId _email = new("Email");
    private static readonly ChannelId _signalR = new("SignalR");

    [Fact]
    public void ByChannel_RoutesOfTwoChannels_SplitsThemByChannelInTheOrderOfTheRouter()
    {
        // Arrange
        MessageRoute[] routes = [TestRoutes.ARoute("u1", _email), TestRoutes.ARoute("u2", _signalR), TestRoutes.ARoute("u3", _email)];

        // Act
        var groups = RouteGrouping.ByChannel(routes);

        // Assert
        Assert.Equal(["Email: u1,u3 @ 0,2", "SignalR: u2 @ 1"], Describe(groups, static key => key.Name));
    }

    [Fact]
    public void ByLanguageAndScope_EmailRoutes_GroupsThemByLanguageAndTemplateScope()
    {
        // Arrange
        MessageRoute[] routes =
        [
            TestRoutes.ARoute("u1", _email, language: "en"),
            TestRoutes.ARoute("u2", _email, language: "hu"),
            TestRoutes.ARoute("u3", _email, language: "en", templateScope: "acme"),
            TestRoutes.ARoute("u4", _email, language: "en"),
        ];

        // Act
        var groups = RouteGrouping.ByLanguageAndScope(routes);

        // Assert
        Assert.Equal(
            ["en/: u1,u4 @ 0,3", "hu/: u2 @ 1", "en/acme: u3 @ 2"],
            Describe(groups, static key => $"{key.Language}/{key.TemplateScope}"));
    }

    [Fact]
    public void ByLanguageAndScope_LanguagesThatDifferOnlyInCase_AreTwoGroups_D576()
    {
        // Arrange
        MessageRoute[] routes = [TestRoutes.ARoute("u1", _email, language: "hu-hu"), TestRoutes.ARoute("u2", _email, language: "hu-HU")];

        // Act
        var groups = RouteGrouping.ByLanguageAndScope(routes);

        // Assert
        Assert.Equal(["hu-hu/: u1 @ 0", "hu-HU/: u2 @ 1"], Describe(groups, static key => $"{key.Language}/{key.TemplateScope}"));
    }

    [Fact]
    public void ByChannel_EmptyRouteList_GivesNoGroups()
    {
        // Act
        var groups = RouteGrouping.ByChannel(ReadOnlyMemory<MessageRoute>.Empty);

        // Assert
        Assert.Empty(groups);
    }

    [Fact]
    public void ByLanguageAndScope_EmptyRouteList_GivesNoGroups()
    {
        // Act
        var groups = RouteGrouping.ByLanguageAndScope(ReadOnlyMemory<MessageRoute>.Empty);

        // Assert
        Assert.Empty(groups);
    }

    private static string[] Describe<TKey>(IReadOnlyList<RouteGroup<TKey>> groups, Func<TKey, string> describeKey) =>
        [.. groups.Select(group =>
            $"{describeKey(group.Key)}: {string.Join(',', group.Routes.ToArray().Select(static r => r.Target.Id))}" +
            $" @ {string.Join(',', group.Positions.ToArray())}")];
}
