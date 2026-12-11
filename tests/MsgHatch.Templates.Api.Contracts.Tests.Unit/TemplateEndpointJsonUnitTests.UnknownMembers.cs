using System.Text.Json;
using MsgHatch.Templates.Api.Contracts;
using MsgHatch.Tests.Shared;

namespace MsgHatch.Templates.Api.Contracts.Tests.Unit;

/// <summary>Each object type of the request context refuses an unknown member, and each object type of the response context reads it (D477, D549).</summary>
public sealed partial class TemplateEndpointJsonUnitTests
{
    public static TheoryData<string, string> RequestWithAnUnknownMemberRows { get; } = new()
    {
        { "TemplateSaveRequest", """{"text":"t","version":"1","unknown":1}""" },
        { "TemplateCheckRequest", """{"text":"t","unknown":1}""" },
        { "TemplatePreviewRequest", """{"text":"t","unknown":1}""" },
    };

    [Theory]
    [MemberData(nameof(RequestWithAnUnknownMemberRows))]
    public void Deserialize_RequestWithAnUnknownMember_Throws_D477(string record, string json)
    {
        // Act
        var exception = Record.Exception(() => Read(record, json)); // the record has no member unknown

        // Assert
        Assert.Equal((record, typeof(JsonException)), (record, exception?.GetType()));
    }

    [Fact]
    public void TemplateRequestJson_EachObjectTypeOfABody_RefusesAnUnknownMember_D549()
    {
        // Act
        var types = ContractBodyTypes.UnknownMembersOf(TemplateRequestJson.Default);

        // Assert
        Assert.Equal(
            ["TemplateCheckRequest refuses an unknown member", "TemplatePreviewRequest refuses an unknown member", "TemplateSaveRequest refuses an unknown member"],
            types);
    }

    [Fact]
    public void TemplateResponseJson_EachObjectTypeOfABody_ReadsAnUnknownMember_D549()
    {
        // Act
        var types = ContractBodyTypes.UnknownMembersOf(TemplateResponseJson.Default);

        // Assert
        Assert.Equal(
            [
                "TemplateEntryResponse reads an unknown member", "TemplateIssueResponse reads an unknown member", "TemplatePartResponse reads an unknown member",
                "TemplatePreviewResponse reads an unknown member", "TemplateResponse reads an unknown member",
            ],
            types);
    }

    private static object? Read(string record, string json) => record switch
    {
        "TemplateSaveRequest" => JsonSerializer.Deserialize(json, TemplateRequestJson.Default.TemplateSaveRequest),
        "TemplateCheckRequest" => JsonSerializer.Deserialize(json, TemplateRequestJson.Default.TemplateCheckRequest),
        "TemplatePreviewRequest" => JsonSerializer.Deserialize(json, TemplateRequestJson.Default.TemplatePreviewRequest),
        _ => throw new ArgumentOutOfRangeException(nameof(record), record, "The test has no request record with this name."),
    };
}
