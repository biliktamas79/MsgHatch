using System.Text.Json;
using MsgHatch.Templates.Api.Contracts.Tests.Unit.TestTypes;

namespace MsgHatch.Templates.Api.Contracts.Tests.Unit;

/// <summary>The literal JSON of each request and response record of the package (D549).</summary>
public sealed partial class TemplateEndpointJsonUnitTests
{
    [Fact]
    public void Serialize_TemplateSaveRequest_GivesTheLiteralJson()
    {
        // Arrange
        var (record, json) = ContractSamples.TemplateSaveRequest();

        // Act
        var written = JsonSerializer.Serialize(record, TemplateRequestJson.Default.TemplateSaveRequest);

        // Assert
        Assert.Equal(json, written);
    }

    [Fact]
    public void Deserialize_TheLiteralJsonOfTemplateSaveRequest_GivesTheRecord()
    {
        // Arrange
        var (record, json) = ContractSamples.TemplateSaveRequest();

        // Act
        var read = JsonSerializer.Deserialize(json, TemplateRequestJson.Default.TemplateSaveRequest);

        // Assert
        Assert.Equal(record, read);
    }

    [Fact]
    public void Serialize_TemplateCheckRequest_GivesTheLiteralJson()
    {
        // Arrange
        var (record, json) = ContractSamples.TemplateCheckRequest();

        // Act
        var written = JsonSerializer.Serialize(record, TemplateRequestJson.Default.TemplateCheckRequest);

        // Assert
        Assert.Equal(json, written);
    }

    [Fact]
    public void Deserialize_TheLiteralJsonOfTemplateCheckRequest_GivesTheRecord()
    {
        // Arrange
        var (record, json) = ContractSamples.TemplateCheckRequest();

        // Act
        var read = JsonSerializer.Deserialize(json, TemplateRequestJson.Default.TemplateCheckRequest);

        // Assert
        Assert.Equal(record, read);
    }

    [Fact]
    public void Serialize_TemplatePreviewRequest_GivesTheLiteralJson()
    {
        // Arrange
        var (record, json) = ContractSamples.TemplatePreviewRequest();

        // Act
        var written = JsonSerializer.Serialize(record, TemplateRequestJson.Default.TemplatePreviewRequest);

        // Assert
        Assert.Equal(json, written);
    }

    [Fact]
    public void Deserialize_TheLiteralJsonOfTemplatePreviewRequest_GivesTheRecord()
    {
        // Arrange
        var (record, json) = ContractSamples.TemplatePreviewRequest();

        // Act
        var read = JsonSerializer.Deserialize(json, TemplateRequestJson.Default.TemplatePreviewRequest);

        // Assert
        Assert.Equal(record, read);
    }

    [Fact]
    public void Serialize_TemplateEntryResponse_GivesTheLiteralJson()
    {
        // Arrange
        var (record, json) = ContractSamples.TemplateEntryResponse();

        // Act
        var written = JsonSerializer.Serialize(record, TemplateResponseJson.Default.TemplateEntryResponse);

        // Assert
        Assert.Equal(json, written);
    }

    [Fact]
    public void Deserialize_TheLiteralJsonOfTemplateEntryResponse_GivesTheRecord()
    {
        // Arrange
        var (record, json) = ContractSamples.TemplateEntryResponse();

        // Act
        var read = JsonSerializer.Deserialize(json, TemplateResponseJson.Default.TemplateEntryResponse);

        // Assert
        Assert.Equal(record, read);
    }

    [Fact]
    public void Serialize_TemplateResponse_GivesTheLiteralJson()
    {
        // Arrange
        var (record, json) = ContractSamples.TemplateResponse();

        // Act
        var written = JsonSerializer.Serialize(record, TemplateResponseJson.Default.TemplateResponse);

        // Assert
        Assert.Equal(json, written);
    }

    [Fact]
    public void Deserialize_TheLiteralJsonOfTemplateResponse_GivesTheRecord()
    {
        // Arrange
        var (record, json) = ContractSamples.TemplateResponse();

        // Act
        var read = JsonSerializer.Deserialize(json, TemplateResponseJson.Default.TemplateResponse);

        // Assert
        Assert.Equal(record, read);
    }

    [Fact]
    public void Serialize_TemplateIssueResponse_GivesTheLiteralJson()
    {
        // Arrange
        var (record, json) = ContractSamples.TemplateIssueResponse();

        // Act
        var written = JsonSerializer.Serialize(record, TemplateResponseJson.Default.TemplateIssueResponse);

        // Assert
        Assert.Equal(json, written);
    }

    [Fact]
    public void Deserialize_TheLiteralJsonOfTemplateIssueResponse_GivesTheRecord()
    {
        // Arrange
        var (record, json) = ContractSamples.TemplateIssueResponse();

        // Act
        var read = JsonSerializer.Deserialize(json, TemplateResponseJson.Default.TemplateIssueResponse);

        // Assert
        Assert.Equal(record, read);
    }

    [Fact]
    public void Serialize_TemplatePartResponse_GivesTheLiteralJson()
    {
        // Arrange
        var (record, json) = ContractSamples.TemplatePartResponse();

        // Act
        var written = JsonSerializer.Serialize(record, TemplateResponseJson.Default.TemplatePartResponse);

        // Assert
        Assert.Equal(json, written);
    }

    [Fact]
    public void Deserialize_TheLiteralJsonOfTemplatePartResponse_GivesTheRecord()
    {
        // Arrange
        var (record, json) = ContractSamples.TemplatePartResponse();

        // Act
        var read = JsonSerializer.Deserialize(json, TemplateResponseJson.Default.TemplatePartResponse);

        // Assert
        Assert.Equal(record, read);
    }

    [Fact]
    public void Serialize_TemplatePreviewResponse_GivesTheLiteralJson()
    {
        // Arrange
        var (record, json) = ContractSamples.TemplatePreviewResponse();

        // Act
        var written = JsonSerializer.Serialize(record, TemplateResponseJson.Default.TemplatePreviewResponse);

        // Assert
        Assert.Equal(json, written);
    }

    [Fact]
    public void Deserialize_TheLiteralJsonOfTemplatePreviewResponse_GivesTheRecord()
    {
        // Arrange
        var (record, json) = ContractSamples.TemplatePreviewResponse();

        // Act
        var read = JsonSerializer.Deserialize(json, TemplateResponseJson.Default.TemplatePreviewResponse);

        // Assert
        Assert.Equal(record, read);
    }
}
