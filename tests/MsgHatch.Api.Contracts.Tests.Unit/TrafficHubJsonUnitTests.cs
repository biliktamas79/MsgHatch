using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using MsgHatch.Api.Contracts.Tests.Unit.TestTypes;
using MsgHatch.Domain.Delivery;

namespace MsgHatch.Api.Contracts.Tests.Unit;

/// <summary>
/// The JSON of the messages of the traffic hub (D347, D550): camelCase names and an outcome as text. The read is tolerant
/// (D549), also in the options of a JSON protocol of SignalR that has the context first in its resolver chain (D564).
/// </summary>
public sealed class TrafficHubJsonUnitTests
{
    private const string _unknownOutcome = "Teleported";

    [Fact]
    public void Deserialize_UnknownOutcome_GivesTheOutcomeMinus1()
    {
        // Arrange
        var json = ContractSamples.TrafficSecondResponse().Json.Replace("\"Suppressed\"", $"\"{_unknownOutcome}\"", StringComparison.Ordinal); // PublishOutcome has no such name

        // Act
        var second = JsonSerializer.Deserialize(json, TrafficHubJson.Default.TrafficSecondResponse);

        // Assert
        Assert.Equal((PublishOutcome)(-1), Assert.Single(second!.Outgoing).Outcome);
    }

    [Fact]
    public void Deserialize_ContextFirstInTheResolverChainOfOtherOptions_ReadsAnUnknownOutcomeAsMinus1_D564()
    {
        // Arrange
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.TypeInfoResolverChain.Insert(0, TrafficHubJson.Default);
        var json = ContractSamples.TrafficSecondResponse().Json.Replace("\"Suppressed\"", $"\"{_unknownOutcome}\"", StringComparison.Ordinal); // PublishOutcome has no such name

        // Act
        var second = JsonSerializer.Deserialize(json, (JsonTypeInfo<TrafficSecondResponse>)options.GetTypeInfo(typeof(TrafficSecondResponse)));

        // Assert
        Assert.Equal((PublishOutcome)(-1), Assert.Single(second!.Outgoing).Outcome);
    }

    [Fact]
    public void Serialize_ContextFirstInTheResolverChainOfOtherOptions_WritesTheOutcomeAsText_D564()
    {
        // Arrange
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.TypeInfoResolverChain.Insert(0, TrafficHubJson.Default);
        var (second, json) = ContractSamples.TrafficSecondResponse();

        // Act
        var written = JsonSerializer.Serialize(second, (JsonTypeInfo<TrafficSecondResponse>)options.GetTypeInfo(typeof(TrafficSecondResponse)));

        // Assert
        Assert.Equal(json, written);
    }

    [Fact]
    public void Deserialize_OutcomeAsANumber_GivesAJsonException()
    {
        // Arrange
        var json = ContractSamples.TrafficSecondResponse().Json.Replace("\"Suppressed\"", "4", StringComparison.Ordinal); // an integer for the outcome

        // Act
        var exception = Record.Exception(() => JsonSerializer.Deserialize(json, TrafficHubJson.Default.TrafficSecondResponse));

        // Assert
        Assert.IsType<JsonException>(exception);
    }
}
