using System.Text.Json;
using MsgHatch.Templates.Api.Contracts;
using MsgHatch.Tests.Shared;

namespace MsgHatch.Templates.Api.Contracts.Tests.Unit;

/// <summary>Each request body refuses an unknown member, and each response body reads it (D477).</summary>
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
    public void TemplateEndpointJson_EachObjectTypeOfABody_RefusesAnUnknownMemberOnlyAsARequest_D477()
    {
        // Act
        var types = ContractBodyTypes.UnknownMembersOf(TemplateEndpointJson.Default);

        // Assert
        Assert.Equal(
            [
                "TemplateCheckRequest refuses an unknown member", "TemplateEntryResponse reads an unknown member", "TemplateIssueResponse reads an unknown member",
                "TemplatePartResponse reads an unknown member", "TemplatePreviewRequest refuses an unknown member", "TemplatePreviewResponse reads an unknown member",
                "TemplateResponse reads an unknown member", "TemplateSaveRequest refuses an unknown member",
            ],
            types);
    }

    private static object? Read(string record, string json) => record switch
    {
        "TemplateSaveRequest" => JsonSerializer.Deserialize(json, TemplateEndpointJson.Default.TemplateSaveRequest),
        "TemplateCheckRequest" => JsonSerializer.Deserialize(json, TemplateEndpointJson.Default.TemplateCheckRequest),
        "TemplatePreviewRequest" => JsonSerializer.Deserialize(json, TemplateEndpointJson.Default.TemplatePreviewRequest),
        _ => throw new ArgumentOutOfRangeException(nameof(record), record, "The test has no request record with this name."),
    };
}
