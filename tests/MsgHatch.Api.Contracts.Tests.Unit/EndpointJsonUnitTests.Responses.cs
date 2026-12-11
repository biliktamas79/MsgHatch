using System.Text.Json;
using MsgHatch.Api.Contracts.Tests.Unit.TestTypes;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Routing;
using MsgHatch.Tests.Shared;

namespace MsgHatch.Api.Contracts.Tests.Unit;

/// <summary>
/// The response contexts are tolerant (D549): an unknown member is left out, an unknown name of an enum gives -1, and an
/// unknown name in a flags value is left out. An integer for an enum stays invalid JSON.
/// </summary>
public sealed partial class EndpointJsonUnitTests
{
    public static TheoryData<string> ResponseContextRows => ["DeliveryResponseJson", "RegistryResponseJson", "TenantResponseJson", "ApiErrorJson", "TrafficHubJson"];

    public static TheoryData<string> UnknownEnumNameRows => ["DeliveryStatus", "DeliveryTargetKind", "ChannelDownReason", "ChannelStateKind", "PublishOutcome"];

    public static TheoryData<string, long> UnknownFlagRows => new()
    {
        { "ChannelFeatures", (long)ChannelFeatures.Languages },
        { "MessageFlags", (long)MessageFlags.Test },
    };

    public static TheoryData<string> IntegerForAnEnumRows => ["DeliveryStatus", "ChannelStateKind", "nullable ChannelStateKind"];

    [Theory]
    [MemberData(nameof(ResponseContextRows))]
    public void DeserializeResponse_UnknownMember_IgnoresIt(string context)
    {
        // Arrange
        var (record, json) = SampleOf(context);
        var withAnUnknownMember = json.Insert(1, "\"unknown\":{\"list\":[1]},"); // the record has no member unknown

        // Act
        var read = ReadResponse(context, withAnUnknownMember);

        // Assert
        Assert.Equal((context, record), (context, read));
    }

    [Fact]
    public void DeserializeResponse_UnknownNameOfAnEnum_GivesTheValueMinus1()
    {
        // Arrange
        var json = ContractSamples.MessageCountResponse().Json.Replace("\"Pending\"", "\"Archived\"", StringComparison.Ordinal); // DeliveryStatus has no Archived

        // Act
        var read = JsonSerializer.Deserialize(json, DeliveryResponseJson.Default.MessageCountResponse);

        // Assert
        Assert.Equal((DeliveryStatus)(-1), read!.Status);
    }

    [Theory]
    [MemberData(nameof(UnknownFlagRows))]
    public void DeserializeResponse_UnknownNameOfAFlagsEnum_KeepsTheKnownFlags(string row, long expected)
    {
        // Act
        var flags = KnownFlagsOf(row);

        // Assert
        Assert.Equal((row, expected), (row, flags));
    }

    [Theory]
    [MemberData(nameof(UnknownEnumNameRows))]
    public void ToDomainType_UnknownNameOfAnEnumInTheResponse_GivesTheValueMinus1(string row)
    {
        // Act
        var value = DomainValueOfAnUnknownName(row);

        // Assert
        Assert.Equal((row, -1L), (row, value));
    }

    [Theory]
    [MemberData(nameof(IntegerForAnEnumRows))]
    public void DeserializeResponse_IntegerForAnEnum_GivesAJsonException(string row)
    {
        // Act
        var exception = Record.Exception(() => ReadWithAnInteger(row));

        // Assert
        Assert.Equal((row, typeof(JsonException)), (row, exception?.GetType()));
    }

    [Fact]
    public void ContractEnums_EachEnumOfAContract_HasNoValueMinus1()
    {
        // Act
        var enums = ContractBodyTypes.ValueMinus1Of(
            DeliveryRequestJson.Default, DeliveryResponseJson.Default, RegistryRequestJson.Default, RegistryResponseJson.Default, TenantRequestJson.Default,
            TenantResponseJson.Default, ApiErrorJson.Default, TrafficHubJson.Default);

        // Assert
        Assert.Equal(
            [
                "ChannelDownReason has no value -1", "ChannelFeatures has no value -1", "ChannelStateKind has no value -1", "DeliveryStatus has no value -1",
                "DeliveryTargetKind has no value -1", "MessageFlags has no value -1", "PublishOutcome has no value -1",
            ],
            enums);
    }

    private static (object Record, string Json) SampleOf(string context) => context switch
    {
        "DeliveryResponseJson" => ContractSamples.MessageCountResponse(),
        "RegistryResponseJson" => ContractSamples.ChannelCheckResponse(),
        "TenantResponseJson" => ContractSamples.TenantEntryResponse(),
        "ApiErrorJson" => ContractSamples.FailureTypeBody(),
        "TrafficHubJson" => ContractSamples.TrafficSecondResponse(),
        _ => throw new ArgumentOutOfRangeException(nameof(context), context, "The test has no response context with this name."),
    };

    private static object? ReadResponse(string context, string json) => context switch
    {
        "DeliveryResponseJson" => JsonSerializer.Deserialize(json, DeliveryResponseJson.Default.MessageCountResponse),
        "RegistryResponseJson" => JsonSerializer.Deserialize(json, RegistryResponseJson.Default.ChannelCheckResponse),
        "TenantResponseJson" => JsonSerializer.Deserialize(json, TenantResponseJson.Default.TenantEntryResponse),
        "ApiErrorJson" => JsonSerializer.Deserialize(json, ApiErrorJson.Default.FailureTypeBody),
        "TrafficHubJson" => JsonSerializer.Deserialize(json, TrafficHubJson.Default.TrafficSecondResponse),
        _ => throw new ArgumentOutOfRangeException(nameof(context), context, "The test has no response context with this name."),
    };

    private static long KnownFlagsOf(string row) => row switch
    {
        "ChannelFeatures" => (long)JsonSerializer.Deserialize(
            ContractSamples.ChannelStatusResponse().Json.Replace("\"Languages, RichText\"", "\"Languages, Teleport\"", StringComparison.Ordinal),
            DeliveryResponseJson.Default.ChannelStatusResponse)!.Features,
        "MessageFlags" => (long)JsonSerializer.Deserialize(
            ContractSamples.ReceivedMessageSummaryResponse().Json.Replace("\"flags\":\"Test\"", "\"flags\":\"Test, Archived\"", StringComparison.Ordinal),
            DeliveryResponseJson.Default.ReceivedMessageSummaryResponse)!.Flags,
        _ => throw new ArgumentOutOfRangeException(nameof(row), row, "The test has no flags enum with this name."),
    };

    private static long DomainValueOfAnUnknownName(string row) => row switch
    {
        "DeliveryStatus" => (long)JsonSerializer.Deserialize(
            ContractSamples.ReceivedMessageSummaryResponse().Json.Replace("\"status\":\"Failed\"", "\"status\":\"Archived\"", StringComparison.Ordinal),
            DeliveryResponseJson.Default.ReceivedMessageSummaryResponse)!.ToSummary().Value.Delivery.Status,
        "DeliveryTargetKind" => (long)JsonSerializer.Deserialize(
            ContractSamples.OutgoingMessageSummaryResponse().Json.Replace("\"kind\":\"User\"", "\"kind\":\"Team\"", StringComparison.Ordinal),
            DeliveryResponseJson.Default.OutgoingMessageSummaryResponse)!.ToSummary().Value.Target.Kind,
        "ChannelDownReason" => (long)JsonSerializer.Deserialize(
            ContractSamples.ChannelStateResponse().Json.Replace("\"reason\":\"Errors\"", "\"reason\":\"Maintenance\"", StringComparison.Ordinal),
            RegistryResponseJson.Default.ChannelStateResponse)!.ToState().Value.Reason!,
        "ChannelStateKind" => (long)JsonSerializer.Deserialize(
            ContractSamples.ChannelStateResponse().Json.Replace("\"previousKind\":\"Up\"", "\"previousKind\":\"Draining\"", StringComparison.Ordinal),
            RegistryResponseJson.Default.ChannelStateResponse)!.ToState().Value.PreviousKind!,
        "PublishOutcome" => (long)JsonSerializer.Deserialize(
            ContractSamples.OutgoingMessageDetailResponse().Json.Replace("\"outcome\":\"Succeeded\"", "\"outcome\":\"Bounced\"", StringComparison.Ordinal),
            DeliveryResponseJson.Default.OutgoingMessageDetailResponse)!.ToDetail().Value.Tries[0].Outcome,
        _ => throw new ArgumentOutOfRangeException(nameof(row), row, "The test has no enum with this name."),
    };

    private static object? ReadWithAnInteger(string row) => row switch
    {
        "DeliveryStatus" => JsonSerializer.Deserialize(
            ContractSamples.MessageCountResponse().Json.Replace("\"status\":\"Pending\"", "\"status\":0", StringComparison.Ordinal),
            DeliveryResponseJson.Default.MessageCountResponse),
        "ChannelStateKind" => JsonSerializer.Deserialize(
            ContractSamples.ChannelStateResponse().Json.Replace("\"kind\":\"Down\"", "\"kind\":1", StringComparison.Ordinal),
            RegistryResponseJson.Default.ChannelStateResponse),
        "nullable ChannelStateKind" => JsonSerializer.Deserialize(
            ContractSamples.ChannelStateResponse().Json.Replace("\"previousKind\":\"Up\"", "\"previousKind\":0", StringComparison.Ordinal),
            RegistryResponseJson.Default.ChannelStateResponse),
        _ => throw new ArgumentOutOfRangeException(nameof(row), row, "The test has no enum with this name."),
    };
}
