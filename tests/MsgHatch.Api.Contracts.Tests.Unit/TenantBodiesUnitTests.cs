using System.Text.Json;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;
using MsgHatch.Domain.Persistence;

namespace MsgHatch.Api.Contracts.Tests.Unit;

/// <summary>The bodies of the tenant endpoints and their mappings (D228, D394).</summary>
public sealed class TenantBodiesUnitTests
{
    private static readonly DateTime _now = new(2030, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void ToEntry_BodyOfAnEntry_GivesTheSameEntry()
    {
        // Arrange
        var entry = new TenantEntry
        {
            Tenant = new TenantId("Zürich"),
            DisplayName = "Zürich shops",
            Description = "The shops of the city",
            Revision = 3,
            LastModifiedAtUtc = _now,
        };

        // Act
        var mapped = TenantEntryResponse.From(entry).ToEntry();

        // Assert
        Assert.Equal(entry, mapped.Value);
    }

    [Fact]
    public void ToEntry_TenantIdThatIsNotValid_GivesSerializationFailed()
    {
        // Arrange
        var body = AnEntryResponse(""); // an empty tenant id

        // Act
        var entry = body.ToEntry();

        // Assert
        Assert.Equal(FailureTypes.SerializationFailed, entry.Failure?.Type);
    }

    [Fact]
    public void ToPage_BodyOfAPage_GivesTheSamePage()
    {
        // Arrange
        var page = new TenantPage([new TenantEntry
        {
            Tenant = new TenantId("a"),
            DisplayName = null,
            Description = null,
            Revision = 1,
            LastModifiedAtUtc = _now,
        }, new TenantEntry
        {
            Tenant = new TenantId("b"),
            DisplayName = "B",
            Description = null,
            Revision = 2,
            LastModifiedAtUtc = _now,
        }], new TenantId("b"));

        // Act
        var mapped = TenantPageResponse.From(page).ToPage();

        // Assert
        Assert.Equal(page, mapped.Value);
    }

    public static TheoryData<string, TenantPageResponse> InvalidPageRows => new()
    {
        { "no list", new TenantPageResponse { Items = null!, Next = null } },
        { "an item with an empty tenant id", new TenantPageResponse { Items = [AnEntryResponse("")], Next = null } },
        { "an empty cursor", new TenantPageResponse { Items = [], Next = "" } },
    };

    [Theory]
    [MemberData(nameof(InvalidPageRows))]
    public void ToPage_BodyThatIsNotValid_GivesSerializationFailed(string row, TenantPageResponse body)
    {
        // Arrange

        // Act
        var page = body.ToPage();

        // Assert
        Assert.Equal((row, FailureTypes.SerializationFailed), (row, page.Failure?.Type));
    }

    [Fact]
    public void From_EntryWithTheExpectedRevision_GivesTheBodyOfThePutWithCamelCaseNames()
    {
        // Arrange
        var entry = new TenantEntry
        {
            Tenant = new TenantId("north"),
            DisplayName = "North",
            Description = null,
            Revision = 2,
            LastModifiedAtUtc = _now,
        };

        // Act
        var json = JsonSerializer.Serialize(TenantEntryRequest.From(entry), TenantRequestJson.Default.TenantEntryRequest);

        // Assert
        Assert.Equal("""{"revision":2,"displayName":"North","description":null}""", json);
    }

    [Fact]
    public void Deserialize_RequestWithNoRevision_ThrowsJsonException_D385()
    {
        // Arrange
        const string json = """{ "displayName": "North" }"""; // no revision

        // Act
        var exception = Record.Exception(() => JsonSerializer.Deserialize(json, TenantRequestJson.Default.TenantEntryRequest));

        // Assert
        Assert.IsType<JsonException>(exception);
    }

    private static TenantEntryResponse AnEntryResponse(string tenant) =>
        new() { Tenant = tenant, DisplayName = null, Description = null, Revision = 1, LastModifiedAtUtc = _now };
}
