using System.Text.Json;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Subscriptions.Api.Contracts.Tests.Unit.TestTypes;
using MsgHatch.Subscriptions.Tests.Unit.TestTypes;

namespace MsgHatch.Subscriptions.Api.Contracts.Tests.Unit;

/// <summary>The mappings of a page and of the counts of the subscriptions in both directions (D228, D377).</summary>
public sealed class SubscriptionPageAndCountResponseUnitTests(ScenarioRegistry scenario) : IClassFixture<ScenarioRegistry>
{
    public static TheoryData<string, SubscriptionPageResponse> InvalidPageRows => new()
    {
        { "no list of items", new SubscriptionPageResponse { Items = null!, Next = null } },
        { "a null item", new SubscriptionPageResponse { Items = [null!], Next = null } },
    };

    public static TheoryData<string, SubscriptionCountResponse> InvalidCountRows => new()
    {
        { "a message type that is not a name", new SubscriptionCountResponse { MessageType = "1B", Level = SubscriptionLevel.User, Count = 1 } },
        { "an unknown level", new SubscriptionCountResponse { MessageType = "B", Level = (SubscriptionLevel)9, Count = 1 } },
        { "a count of 0", new SubscriptionCountResponse { MessageType = "B", Level = SubscriptionLevel.User, Count = 0 } },
    };

    [Fact]
    public void ToPage_ResponseOfAPage_GivesAnEqualPage()
    {
        // Arrange
        var page = new SubscriptionPage([Scenario.S6], Scenario.S6.Id);

        // Act
        var roundTrip = SubscriptionPageResponse.From(page, scenario.Registry).ToPage(scenario.Registry).Value;

        // Assert
        Assert.Equal((page.Items[0], page.Next), (Assert.Single(roundTrip.Items), roundTrip.Next));
    }

    [Theory]
    [MemberData(nameof(InvalidPageRows))]
    public void ToPage_BodyThatTheContractDoesNotAllow_GivesSerializationFailed(string row, SubscriptionPageResponse response)
    {
        // Act
        var page = response.ToPage(scenario.Registry);

        // Assert
        Assert.Equal((row, FailureTypes.SerializationFailed), (row, page.Failure?.Type));
    }

    [Fact]
    public void ToCount_ResponseOfACount_GivesAnEqualCount()
    {
        // Arrange
        var count = new SubscriptionCount(new MessageType("B"), SubscriptionLevel.Company, 2);

        // Act
        var roundTrip = SubscriptionCountResponse.From(count).ToCount();

        // Assert
        Assert.Equal(count, roundTrip.Value);
    }

    [Theory]
    [MemberData(nameof(InvalidCountRows))]
    public void ToCount_ValueThatIsNotValid_GivesSerializationFailed(string row, SubscriptionCountResponse response)
    {
        // Act
        var count = response.ToCount();

        // Assert
        Assert.Equal((row, FailureTypes.SerializationFailed), (row, count.Failure?.Type));
    }
}
