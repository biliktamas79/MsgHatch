using MsgHatch.Channels.SignalR;
using MsgHatch.Domain.Identity;
using MsgHatch.Subscriptions.Tests.Unit.TestTypes;

namespace MsgHatch.Subscriptions.Tests.Unit.Contracts;

public abstract partial class SubscriptionStoreTestsBase<TStore>
{
    [Theory]
    [MemberData(nameof(SubscriptionStoreTestRows.CountRows), MemberType = typeof(SubscriptionStoreTestRows))]
    public async Task CountAsync_ScenarioAndFilters_GivesTheCountOfEachMessageTypeAndLevel(
        string row, string? type, string? company, SubscriptionLevel? level, int limit, int? after, string expected)
    {
        // Arrange
        var query = new SubscriptionQuery
        {
            Type = type is null ? null : new MessageType(type),
            Company = company is null ? null : new CompanyId(company),
            Level = level,
            Limit = limit,
            After = after is { } label ? Scenario.LabelId(label) : null,
        };

        // Act
        var counts = await SeededStore.CountAsync(query, Ct);

        // Assert
        Assert.Equal((row, expected), (row, CountsOf(counts)));
    }

    [Fact]
    public async Task CountAsync_ChannelFilter_CountsOnlyThatChannel()
    {
        // Act
        var counts = await SeededStore.CountAsync(new SubscriptionQuery { Channel = SignalRChannel.Id }, Ct);

        // Assert
        Assert.Equal("C Default 1, D Company 1", CountsOf(counts));
    }
}
