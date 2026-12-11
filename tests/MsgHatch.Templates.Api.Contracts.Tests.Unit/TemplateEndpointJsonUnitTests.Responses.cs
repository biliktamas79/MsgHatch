using System.Text.Json;
using MsgHatch.Templates.Api.Contracts.Tests.Unit.TestTypes;
using MsgHatch.Tests.Shared;

namespace MsgHatch.Templates.Api.Contracts.Tests.Unit;

/// <summary>
/// The response context is tolerant (D549): an unknown member is left out, and an unknown name of an enum gives -1. An
/// integer for an enum stays invalid JSON.
/// </summary>
public sealed partial class TemplateEndpointJsonUnitTests
{
    [Fact]
    public void DeserializeResponse_UnknownMember_IgnoresIt()
    {
        // Arrange
        var (record, json) = ContractSamples.TemplateIssueResponse();
        var withAnUnknownMember = json.Insert(1, "\"unknown\":{\"list\":[1]},"); // the record has no member unknown

        // Act
        var read = JsonSerializer.Deserialize(withAnUnknownMember, TemplateResponseJson.Default.TemplateIssueResponse);

        // Assert
        Assert.Equal(record, read);
    }

    [Fact]
    public void DeserializeResponse_UnknownNameOfAnEnum_GivesTheValueMinus1()
    {
        // Arrange
        var json = ContractSamples.TemplateEntryResponse().Json.Replace("\"kind\":\"Html\"", "\"kind\":\"Markdown\"", StringComparison.Ordinal); // TemplatePartKind has no Markdown

        // Act
        var read = JsonSerializer.Deserialize(json, TemplateResponseJson.Default.TemplateEntryResponse);

        // Assert
        Assert.Equal((TemplatePartKind)(-1), read!.Kind);
    }

    [Fact]
    public void ToEntry_UnknownKindInTheResponse_GivesTheKindMinus1()
    {
        // Arrange
        var json = ContractSamples.TemplateEntryResponse().Json.Replace("\"kind\":\"Html\"", "\"kind\":\"Markdown\"", StringComparison.Ordinal); // TemplatePartKind has no Markdown
        var response = JsonSerializer.Deserialize(json, TemplateResponseJson.Default.TemplateEntryResponse)!;

        // Act
        var entry = response.ToEntry();

        // Assert
        Assert.Equal((TemplatePartKind)(-1), entry.Value.Lookup.Kind);
    }

    [Fact]
    public void DeserializeResponse_IntegerForAnEnum_GivesAJsonException()
    {
        // Arrange
        var json = ContractSamples.TemplateEntryResponse().Json.Replace("\"kind\":\"Html\"", "\"kind\":1", StringComparison.Ordinal); // an integer for the kind

        // Act
        var exception = Record.Exception(() => JsonSerializer.Deserialize(json, TemplateResponseJson.Default.TemplateEntryResponse));

        // Assert
        Assert.IsType<JsonException>(exception);
    }

    [Fact]
    public void ContractEnums_EachEnumOfAContract_HasNoValueMinus1()
    {
        // Act
        var enums = ContractBodyTypes.ValueMinus1Of(TemplateRequestJson.Default, TemplateResponseJson.Default);

        // Assert
        Assert.Equal(["TemplatePartKind has no value -1"], enums);
    }
}
