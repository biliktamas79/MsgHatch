using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Subscriptions.Management;

namespace MsgHatch.Subscriptions.Tests.Unit.Management;

/// <summary>The rules of a subscription query that need no state: a filter is not the default of its id type (B-13, D385).</summary>
public sealed class SubscriptionQueryRulesUnitTests
{
    public static TheoryData<string, SubscriptionQuery, int?> QueryRows => new()
    {
        { "filters of each id", new SubscriptionQuery { Type = new MessageType("A"), Company = new CompanyId("100"), User = new UserId("1") }, null },
        { "no filter", new SubscriptionQuery {  }, null },
        { "B-13: the default message type", new SubscriptionQuery { Type = default(MessageType) }, 400 },
        { "B-13: the default company", new SubscriptionQuery { Company = default(CompanyId) }, 400 },
        { "B-13: the default user", new SubscriptionQuery { User = default(UserId) }, 400 },
        { "D560: a kind, a channel, and the mandatory flag", new SubscriptionQuery { Kind = SubscriptionKind.OptOut, Channel = new ChannelId("Email"), Mandatory = false }, null },
        { "D560: a kind that the enum does not define", new SubscriptionQuery { Kind = (SubscriptionKind)99 }, 400 },
        { "D560: the default channel, which has no name", new SubscriptionQuery { Channel = default(ChannelId) }, 400 },
    };

    [Theory]
    [MemberData(nameof(QueryRows))]
    public void Check_Query_GivesTheCodeOfTheRule(string row, SubscriptionQuery query, int? expected)
    {
        // Act
        var error = SubscriptionQueryRules.Check(query);

        // Assert
        Assert.Equal((row, expected), (row, error?.Type.Code));
    }
}
