using System.Text.Json;
using MsgHatch.Domain.Traffic;
using MsgHatch.Tests.Shared;

namespace MsgHatch.Api.Contracts.Tests.Unit;

/// <summary>The examples of the README of the package run as tests, and the README check compares them (D311). It has no options.</summary>
public sealed class ReadmeUnitTests
{
    [Fact]
    public void Readme_Snippets_EqualTheirSources() => ReadmeCheck.AssertSnippets();

    [Fact]
    public void Readme_OptionsTables_NameEachOption() => ReadmeCheck.AssertOptionsTables();

    [Fact]
    public void Serialize_ReadmeTraffic_WritesTheSecondWithCamelCaseNames()
    {
        // Arrange
        var second = new TrafficSecond
        {
            Tenant = "north",
            Company = null,
            SecondUtc = new DateTime(2030, 1, 1, 0, 0, 5, DateTimeKind.Utc),
            Received = [],
            Outgoing = [],
        };

        // Act
        #region readme:traffic
        var json = JsonSerializer.Serialize(second, TrafficHubJson.Default.TrafficSecond);
        #endregion

        // Assert
        Assert.StartsWith("""{"tenant":"north","company":null,"secondUtc":"2030-01-01T00:00:05Z""", json, StringComparison.Ordinal);
    }
}
