using System.Net;
using ExampleApp.Tests.Unit.TestTypes;
using ExampleApp.Traffic;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Data.Sqlite.Tests.Unit.TestTypes;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Routing;
using static ExampleApp.Tests.Unit.TestTypes.ExampleHost;
using static ExampleApp.Tests.Unit.TestTypes.ExampleTokens;
using static ExampleApp.Tests.Unit.TestTypes.TrafficMessages;

namespace ExampleApp.Tests.Unit.Traffic;

/// <summary>
/// The traffic hub of the web app on a test server (D339), with SignalR clients that send the token in the header. The
/// interval of the stats is 1 s, so a window arrives about one second after the counts.
/// </summary>
public sealed class TrafficHubUnitTests : IDisposable
{
    private static readonly string _companyAdminOfAcme = TokenWithClaims("1", [TrafficAccess.CompanyAdmin], "north", "100");
    private static readonly string _operator = TokenOf("1", ExampleApplication.DeliveryAdmin);
    private readonly Dictionary<string, string?> _configuration = TestDatabases.NewSection().WithBearerSettings();

    public TrafficHubUnitTests()
    {
        _configuration["TrafficStats:DefaultIntervalSeconds"] = "1";
    }

    public void Dispose() => _configuration.Delete();

    [Theory]
    [InlineData("its company", "north", "100", null)]
    [InlineData("another company", "north", "200", TrafficNames.Forbidden)]
    [InlineData("its company id in another tenant", "south", "100", TrafficNames.Forbidden)]
    [InlineData("the whole tenant", "north", null, TrafficNames.Forbidden)]
    [InlineData("a tenant that is not valid", "", null, "ValidationFailed")]
    public async Task Watch_CompanyAdminOfAcme_GivesTheResultOfTheRules(string row, string? tenant, string? company, string? expected)
    {
        // Arrange
        await using var example = await StartAsync();
        await using var client = await TrafficHubClient.ConnectAsync(example, _companyAdminOfAcme, Ct);

        // Act
        var error = await client.WatchAsync(tenant, company, Ct);

        // Assert
        Assert.Equal((row, expected), (row, error));
    }

    [Fact]
    public async Task Watch_CompanyAdminOfAcme_GetsOnlyTheOutgoingRowsOfAcme()
    {
        // Arrange
        await using var example = await StartAsync();
        await using var client = await TrafficHubClient.ConnectAsync(example, _companyAdminOfAcme, Ct);
        Assert.Null(await client.WatchAsync("north", "100", Ct));
        var counter = example.App.Services.GetRequiredService<TrafficCounter>();

        // Act
        counter.AddTry(AnOutgoingMessage(North, DeliveryTargetKind.Company, "100", type: "A"), PublishOutcome.Succeeded);
        counter.AddTry(AnOutgoingMessage(North, DeliveryTargetKind.Company, "200", type: "C"), PublishOutcome.Succeeded);
        counter.AddTry(AnOutgoingMessage(South, DeliveryTargetKind.Company, "100", type: "F"), PublishOutcome.Succeeded);

        // Assert
        var window = await client.WaitForWindowAsync(static stats => stats.Outgoing.Count > 0, Ct);
        Assert.Equal(("north", "100"), (window.Tenant, window.Company));
        Assert.Equal([new OutgoingTraffic("A", "SignalR", "Succeeded", false, 1)], window.Outgoing);
    }

    [Fact]
    public async Task Watch_SimulatorEnabled_GetsTheProcessedEventsAndTheTriesOfNorth()
    {
        // Arrange
        _configuration["TrafficSimulator:Enabled"] = "true";
        _configuration["TrafficSimulator:EventsPerSecond"] = "20";
        _configuration["TrafficSimulator:TestShare"] = "0";
        await using var example = await StartAsync();
        await using var client = await TrafficHubClient.ConnectAsync(example, _operator, Ct);

        // Act
        var error = await client.WatchAsync("north", company: null, Ct);

        // Assert
        var window = await client.WaitForWindowAsync(static stats => stats.Received.Count > 0 && stats.Outgoing.Count > 0, Ct);
        Assert.Equal((null, "north"), (error, window.Tenant));
        Assert.Contains(window.Outgoing, static row => row.Outcome == "Succeeded" && !row.Test);
    }

    [Fact]
    public async Task GetScopes_CompanyAdminAndOperator_GiveOnlyTheScopesOfTheirRights()
    {
        // Arrange
        await using var example = await StartAsync();
        var publisher = example.App.Services.GetRequiredService<TrafficStatsPublisher>();
        publisher.Track(TenantKey.For(North), "200");
        publisher.Track(TenantKey.For(South), "100");
        publisher.Track(TenantKey.None, company: null);
        await using var companyAdmin = await TrafficHubClient.ConnectAsync(example, _companyAdminOfAcme, Ct);
        await using var operatorClient = await TrafficHubClient.ConnectAsync(example, _operator, Ct);

        // Act
        var companyScopes = await companyAdmin.GetScopesAsync(Ct);
        var operatorScopes = await operatorClient.GetScopesAsync(Ct);

        // Assert
        Assert.Equal([("north", false, "100", false)], Flat(companyScopes));
        Assert.Equal([("north", true, "100,200", true), ("south", true, "100", true), (null, true, "", true)], Flat(operatorScopes));
    }

    [Fact]
    public async Task Negotiate_NoToken_Gives401()
    {
        // Arrange
        await using var example = await StartAsync();
        using var client = example.App.GetTestServer().CreateClient();

        // Act
        using var response = await client.PostAsync($"{TrafficNames.HubRoute}/negotiate?negotiateVersion=1", content: null, Ct);

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private async Task<ExampleWebApp> StartAsync()
    {
        var example = ExampleWebApp.Build(_configuration);
        await example.App.StartAsync(Ct);
        return example;
    }

    private static List<(string? Tenant, bool CanWatchTenant, string Companies, bool CanSetInterval)> Flat(IReadOnlyList<TrafficScope> scopes) =>
        [.. scopes.Select(static scope => (scope.Tenant, scope.CanWatchTenant, string.Join(',', scope.Companies), scope.CanSetInterval))];
}
