using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Subscriptions.Tests.Unit.TestTypes;

namespace MsgHatch.Subscriptions.Tests.Unit.Contracts;

public abstract partial class SubscriptionStoreTestsBase<TStore>
{
    [Theory]
    [MemberData(nameof(SubscriptionStoreTestRows.QueryRows), MemberType = typeof(SubscriptionStoreTestRows))]
    public async Task QueryAsync_ScenarioAndFilters_GivesTheSubscriptionsThatMatchAllFilters(
        string row, string? type, string? company, string? user, SubscriptionLevel? level, string expected)
    {
        // Arrange
        var query = new SubscriptionQuery
        {
            Type = type is null ? null : new MessageType(type),
            Company = company is null ? null : new CompanyId(company),
            User = user is null ? null : new UserId(user),
            Level = level,
        };

        // Act
        var subscriptions = await SeededStore.QueryAsync(query, Ct);

        // Assert
        Assert.Equal((row, expected), (row, Labels(subscriptions)));
    }

    [Theory]
    [MemberData(nameof(SubscriptionStoreTestRows.LimitRows), MemberType = typeof(SubscriptionStoreTestRows))]
    public async Task QueryAsync_Limit_GivesTheFirstSubscriptionsInTheOrderOfTheIdAndACursorForAFullPage(string row, int limit, string expected)
    {
        // Arrange
        var query = new SubscriptionQuery { Limit = limit };

        // Act
        var page = await SeededStore.QueryAsync(query, Ct);

        // Assert
        Assert.Equal((row, expected), (row, PageOf(page, Scenario.Label)));
    }

    [Theory]
    [MemberData(nameof(SubscriptionStoreTestRows.AfterRows), MemberType = typeof(SubscriptionStoreTestRows))]
    public async Task QueryAsync_Cursor_GivesTheSubscriptionsAfterTheCursor(string row, string? type, int after, int limit, string expected)
    {
        // Arrange
        var query = new SubscriptionQuery { Type = type is null ? null : new MessageType(type), Limit = limit, After = Scenario.LabelId(after) };

        // Act
        var page = await SeededStore.QueryAsync(query, Ct);

        // Assert
        Assert.Equal((row, expected), (row, PageOf(page, Scenario.Label)));
    }

    [Fact]
    public async Task QueryAsync_IdsWhoseTextOrderDiffersFromTheirByteOrder_GivesThePagesInTheOrderOfTheText_S16()
    {
        // Arrange
        Failure?[] added =
        [
            await Store.AddAsync(Scenario.S6 with { Id = new Guid("01000000-0000-0000-0000-000000000000") }, Ct),
            await Store.AddAsync(Scenario.S6 with { Id = new Guid("00000001-0000-0000-0000-000000000000"), Owner = SubscriptionOwner.ForUser(new UserId("2")) }, Ct),
            await Store.AddAsync(Scenario.S6 with { Id = new Guid("00000000-0000-0000-0000-000000000001"), Owner = SubscriptionOwner.ForUser(new UserId("3")) }, Ct),
        ];

        // Act
        var first = await Store.QueryAsync(new SubscriptionQuery { Limit = 2 }, Ct);
        var second = await Store.QueryAsync(new SubscriptionQuery { Limit = 2, After = first.Value.Next }, Ct);

        // Assert
        Assert.Equal(
            (0, "[00000000 00000001] next 00000001", "[01000000] next none"),
            (added.Count(static error => error is not null), PageOf(first, static id => id.ToString("D")[..8]), PageOf(second, static id => id.ToString("D")[..8])));
    }
}
