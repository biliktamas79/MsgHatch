using System.Text.Json;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Templates.Api.Contracts;
using MsgHatch.Templates.Management;

namespace MsgHatch.Templates.Api.Contracts.Tests.Unit;

/// <summary>The mappings of the template bodies in both directions (D228), and the HTTP concerns of the contracts package.</summary>
public sealed class TemplateBodiesUnitTests
{
    private static readonly TemplateLookup _lookup = new(new MessageType("OrderShipped"), "hu", "acme-1", "subject", TemplatePartKind.PlainText);

    public static TheoryData<string, string, string?, string> InvalidLookupRows => new()
    {
        { "a message type that is not a name", "1Order", null, "subject" },
        { "an empty company id", "OrderShipped", "", "subject" },
        { "a company id with a control character", "OrderShipped", "acme\u0001", "subject" },
        { "a part with a dot", "OrderShipped", null, "sub.ject" },
    };

    [Fact]
    public void TemplateEntryResponse_Serialize_WritesTheVersionAsAString_D374()
    {
        // Arrange
        var response = new TemplateEntryResponse
        {
            MessageType = "OrderShipped", Language = "hu", CompanyId = null, Part = "subject", Kind = TemplatePartKind.PlainText, Version = 638_000_000_000_000_001,
        };

        // Act
        var json = JsonSerializer.Serialize(response, TemplateResponseJson.Default.TemplateEntryResponse);

        // Assert
        Assert.Equal(
            """{"messageType":"OrderShipped","language":"hu","companyId":null,"part":"subject","kind":"PlainText","version":"638000000000000001","versionText":null}""",
            json);
    }

    [Fact]
    public void TemplateResponse_Serialize_WritesTheVersionAsAString_D374()
    {
        // Arrange
        var response = new TemplateResponse
        {
            MessageType = "OrderShipped", Language = "hu", CompanyId = null, Part = "subject", Kind = TemplatePartKind.PlainText, Version = 638_000_000_000_000_001,
            Text = "Text",
        };

        // Act
        var json = JsonSerializer.Serialize(response, TemplateResponseJson.Default.TemplateResponse);

        // Assert
        Assert.Contains("\"version\":\"638000000000000001\"", json, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"text":"a","version":"638000000000000001"}""")]
    [InlineData("""{"text":"a","version":638000000000000001}""")]
    public void TemplateSaveRequest_Deserialize_StringOrNumber_ReadsTheSameVersion_D374(string json)
    {
        // Act
        var request = JsonSerializer.Deserialize(json, TemplateRequestJson.Default.TemplateSaveRequest);

        // Assert
        Assert.Equal(638_000_000_000_000_001, request?.Version);
    }

    [Fact]
    public void ToEntry_ResponseOfAnEntry_GivesAnEqualEntry()
    {
        // Arrange
        var entry = new TemplateEntry(_lookup, 638_000_000_000_000_000) { VersionText = "2022-09-28 22:13:20 UTC" };

        // Act
        var roundTrip = TemplateEntryResponse.From(entry).ToEntry();

        // Assert
        Assert.Equal(entry, roundTrip.Value);
    }

    [Theory]
    [MemberData(nameof(InvalidLookupRows))]
    public void ToEntry_ValueThatIsNotValid_GivesSerializationFailed(string row, string messageType, string? companyId, string part)
    {
        // Arrange
        var response = new TemplateEntryResponse { MessageType = messageType, Language = "hu", CompanyId = companyId, Part = part, Kind = TemplatePartKind.PlainText, Version = 5 };

        // Act
        var entry = response.ToEntry();

        // Assert
        Assert.Equal((row, FailureTypes.SerializationFailed.Code), (row, entry.Failure?.Type.Code));
    }

    [Fact]
    public void ToSource_ResponseOfASource_GivesTheLookupTheVersionTheTextAndAStableIdOfTheLookup()
    {
        // Arrange
        const string hostFolder = @"C:\host";
        var source = new TemplateSource(new TemplateKey($@"{hostFolder}\templates\acme-1\OrderShipped.hu.subject.txt", 5), "Rendelés {{ Name }}") { VersionText = "Version five" };

        // Act
        var response = TemplateResponse.From(_lookup, source);
        var first = response.ToSource();
        var second = response.ToSource();

        // Assert
        Assert.Equal(
            (_lookup, source.Key.Version, source.Text, first.Value.Key.Id, false, source.VersionText),
            (response.ToLookup().Value, first.Value.Key.Version, first.Value.Text, second.Value.Key.Id, first.Value.Key.Id.Contains(hostFolder, StringComparison.Ordinal),
                first.Value.VersionText));
    }

    [Fact]
    public void ToSource_TwoLookupsOfOtherCompanies_GiveTwoIds()
    {
        // Arrange
        var acme = new TemplateResponse { MessageType = "OrderShipped", Language = "hu", CompanyId = "acme-1", Part = "subject", Kind = TemplatePartKind.PlainText, Version = 5, Text = "A" };
        var globex = acme with { CompanyId = "globex" };
        var shared = acme with { CompanyId = null };

        // Act
        string[] ids = [acme.ToSource().Value.Key.Id, globex.ToSource().Value.Key.Id, shared.ToSource().Value.Key.Id];

        // Assert
        Assert.Equal(3, ids.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void ToIssue_ResponseOfAnIssue_GivesAnEqualIssue()
    {
        // Arrange
        var issue = new TemplateIssue("An identifier was expected.", 3, 13);

        // Act
        var roundTrip = TemplateIssueResponse.From(issue).ToIssue();

        // Assert
        Assert.Equal(issue, roundTrip.Value);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 0)]
    public void ToIssue_PositionBelow1_GivesSerializationFailed(int line, int column)
    {
        // Act
        var issue = new TemplateIssueResponse { Message = "An issue.", Line = line, Column = column }.ToIssue();

        // Assert
        Assert.Equal(FailureTypes.SerializationFailed.Code, issue.Failure?.Type.Code);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ToPartInfo_ResponseOfADeclaredPart_GivesTheSameValues(bool hasSample)
    {
        // Arrange
        var info = new TemplatePartInfo(new MessageType("OrderShipped"), new TemplatePart("body", TemplatePartKind.Html), ["placeholder", "liquid"], hasSample);

        // Act
        var roundTrip = TemplatePartResponse.From(info).ToPartInfo().Value;

        // Assert
        Assert.Equal(
            (info.Type, info.Part, "placeholder, liquid", hasSample),
            (roundTrip.Type, roundTrip.Part, string.Join(", ", roundTrip.Engines), roundTrip.HasSample));
    }

    [Fact]
    public void ToPreview_ResponseOfAPreview_GivesTheSameValues()
    {
        // Arrange
        var preview = new TemplatePreview("Email:OrderShipped", "<p>Ödön</p>");

        // Act
        var roundTrip = TemplatePreviewResponse.From(preview).ToPreview().Value;

        // Assert
        Assert.Equal(preview, roundTrip);
    }

    [Theory]
    [InlineData(" ", "Text")]
    [InlineData("Email:OrderShipped", null)]
    public void ToPreview_EmptyRegistrationOrNullText_GivesSerializationFailed(string registration, string? text)
    {
        // Act
        var preview = new TemplatePreviewResponse { Registration = registration, Text = text! }.ToPreview();

        // Assert
        Assert.Equal(FailureTypes.SerializationFailed.Code, preview.Failure?.Type.Code);
    }

    [Theory]
    [InlineData("1Order", "body")]
    [InlineData("OrderShipped", "bo dy")]
    public void ToPartInfo_NameThatIsNotValid_GivesSerializationFailed(string messageType, string part)
    {
        // Act
        var info = new TemplatePartResponse { MessageType = messageType, Part = part, Kind = TemplatePartKind.Html, Engines = ["liquid"], HasSample = false }.ToPartInfo();

        // Assert
        Assert.Equal(FailureTypes.SerializationFailed.Code, info.Failure?.Type.Code);
    }

    [Fact]
    public void ContractsAssembly_ReferencesAndPublicTypes_HaveNoHttpConcernAndNoException()
    {
        // Arrange
        var assembly = typeof(TemplateEntryResponse).Assembly;

        // Act
        string[] httpReferences =
        [
            .. assembly.GetReferencedAssemblies().Select(static reference => reference.Name!)
                .Where(static name => name.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal) || name == "System.Net.Http"),
        ];
        string[] exceptions = [.. assembly.GetExportedTypes().Where(static type => typeof(Exception).IsAssignableFrom(type)).Select(static type => type.Name)];

        // Assert
        Assert.Equal((0, 0, true), (httpReferences.Length, exceptions.Length, assembly.GetExportedTypes().Length > 0));
    }
}
