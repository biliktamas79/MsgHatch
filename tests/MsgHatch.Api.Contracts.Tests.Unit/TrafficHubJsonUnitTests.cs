using System.Text.Json;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Traffic;

namespace MsgHatch.Api.Contracts.Tests.Unit;

/// <summary>The JSON of the messages of the traffic hub (D347): camelCase names, an outcome as text, and an outcome as a number.</summary>
public sealed class TrafficHubJsonUnitTests
{
    private static readonly DateTime _second = new(2030, 1, 1, 0, 0, 5, DateTimeKind.Utc);

    [Fact]
    public void Serialize_Second_WritesCamelCaseNamesAndTheOutcomeAsText()
    {
        // Arrange
        var second = new TrafficSecond
        {
            Tenant = "north",
            Company = "100",
            SecondUtc = _second,
            Received = [new ReceivedTraffic { MessageType = "A", Test = false, Processed = 2, FailedTries = 1 }],
            Outgoing = [new OutgoingTraffic { MessageType = "A", Channel = "Email", Outcome = PublishOutcome.Suppressed, Test = true, Tries = 3 }],
        };

        // Act
        var json = JsonSerializer.Serialize(second, TrafficHubJson.Default.TrafficSecond);

        // Assert
        Assert.Equal(
            """{"tenant":"north","company":"100","secondUtc":"2030-01-01T00:00:05Z","received":[{"messageType":"A","test":false,"processed":2,"failedTries":1}],"outgoing":[{"messageType":"A","channel":"Email","outcome":"Suppressed","test":true,"tries":3}]}""",
            json);
    }

    [Theory]
    [InlineData("\"Suppressed\"")]
    [InlineData("4")]
    public void Deserialize_OutcomeAsTextOrNumber_GivesTheOutcome(string outcome)
    {
        // Arrange
        var json = $$"""{"tenant":null,"company":null,"secondUtc":"2030-01-01T00:00:05Z","received":[],"outgoing":[{"messageType":"A","channel":"Email","outcome":{{outcome}},"test":false,"tries":1}]}""";

        // Act
        var second = JsonSerializer.Deserialize(json, TrafficHubJson.Default.TrafficSecond);

        // Assert
        Assert.Equal(PublishOutcome.Suppressed, Assert.Single(second!.Outgoing).Outcome);
    }
}
