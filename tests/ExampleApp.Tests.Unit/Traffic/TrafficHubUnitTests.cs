using System.Net;
using ExampleApp.Tests.Unit.TestTypes;
using ExampleApp.Traffic;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Data.Sqlite.Tests.Unit.TestTypes;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Tests.Unit.TestTypes;
using MsgHatch.Domain.Traffic;
using static ExampleApp.Tests.Unit.TestTypes.ExampleTokens;

namespace ExampleApp.Tests.Unit.Traffic;

/// <summary>
/// The traffic hub of the library in the web app (D349), with the rules of <see cref="TrafficAccess"/> (D339), and the hub
/// of the simulator (D340), on a test server with SignalR clients that send the token in the header. A closed second
/// arrives about two seconds after its counts.
/// </summary>
public sealed class TrafficHubUnitTests : IDisposable
{
    private const double _startRate = 3;
    private static readonly string _companyAdminOfAcme = TokenWithClaims("1", [TrafficAccess.CompanyAdmin], "north", "100");
    private static readonly string _tenantAdminOfNorth = TokenWithClaims("1", [TrafficAccess.TenantAdmin], "north", null);
    private static readonly string _operator = TokenOf("1", ExampleApplication.DeliveryAdmin);
    private readonly Dictionary<string, string?> _configuration = TestDatabases.NewSection().WithBearerSettings();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _configuration.Delete();

    public static TheoryData<string, string, string?, string?, string?> WatchRows => new()
    {
        { "a company admin, its company", _companyAdminOfAcme, "north", "100", null },
        { "a company admin, another company", _companyAdminOfAcme, "north", "200", "Rejected" },
        { "a company admin, its company id in another tenant", _companyAdminOfAcme, "south", "100", "Rejected" },
        { "a company admin, the whole tenant", _companyAdminOfAcme, "north", null, "Rejected" },
        { "a company admin, a tenant that is not valid", _companyAdminOfAcme, "", null, "ValidationFailed" },
        { "a tenant admin, its tenant", _tenantAdminOfNorth, "north", null, null },
        { "a tenant admin, another tenant", _tenantAdminOfNorth, "south", null, "Rejected" },
        { "the operator, the traffic with no tenant", _operator, null, null, null },
    };

    [Theory]
    [MemberData(nameof(WatchRows))]
    public async Task Watch_Caller_GivesTheResultOfTheRules(string row, string token, string? tenant, string? company, string? expected)
    {
        // Arrange
        await using var example = await StartAsync();
        await using var client = await TrafficHubClient.ConnectAsync(example, token, Ct);

        // Act
        var (second, errorType) = await client.FirstSecondAsync(tenant, company, static _ => true, Ct);

        // Assert
        Assert.Equal(
            (row, expected, expected is null ? (tenant, company) : (null, null)),
            (row, errorType, (second?.Tenant, second?.Company)));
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
        var (second, errorType) = await client.FirstSecondAsync(
            "north", null, static second => second.Received.Count > 0 && second.Outgoing.Count > 0, Ct);

        // Assert
        Assert.Equal(((string?)null, "north"), (errorType, second?.Tenant));
        Assert.Contains(second!.Outgoing, static row => row.Outcome == PublishOutcome.Succeeded && !row.Test);
    }

    [Fact]
    public async Task GetScopes_CompanyAdminAndOperator_GiveOnlyTheScopesOfTheirRights()
    {
        // Arrange
        await using var example = await StartAsync();
        var queries = example.App.Services.GetRequiredService<ITrafficQueries>();
        await using var acme = new TrafficWatch(queries, "north", "100");
        await using var globex = new TrafficWatch(queries, "north", "200");
        await using var southAcme = new TrafficWatch(queries, "south", "100");
        await using var noTenant = new TrafficWatch(queries, null, null);
        _ = (acme.NextAsync(), globex.NextAsync(), southAcme.NextAsync(), noTenant.NextAsync());
        await using var companyAdmin = await TrafficHubClient.ConnectAsync(example, _companyAdminOfAcme, Ct);
        await using var operatorClient = await TrafficHubClient.ConnectAsync(example, _operator, Ct);

        // Act
        var companyScopes = await companyAdmin.GetScopesAsync(Ct);
        var operatorScopes = await operatorClient.GetScopesAsync(Ct);

        // Assert
        Assert.Equal([("north", false, "100")], Flat(companyScopes));
        Assert.Equal([("north", true, "100,200"), ("south", true, "100"), (null, true, "")], Flat(operatorScopes));
    }

    [Theory]
    [InlineData("the minimum", 0.1, null, 0.1)]
    [InlineData("below the minimum", 0.09, "ValidationFailed", _startRate)]
    [InlineData("the maximum", 100, null, 100)]
    [InlineData("above the maximum", 100.5, "ValidationFailed", _startRate)]
    public async Task SetEventsPerSecond_Operator_SetsOnlyARateOfTheRange(string row, double rate, string? expectedError, double expectedRate)
    {
        // Arrange
        _configuration["TrafficSimulator:EventsPerSecond"] = "3";
        await using var example = await StartAsync();
        await using var client = await TrafficHubClient.ConnectAsync(example, _operator, Ct, TrafficSimulatorNames.HubRoute);

        // Act
        var error = await client.SetEventsPerSecondAsync(rate, Ct);

        // Assert
        var simulator = example.App.Services.GetRequiredService<TrafficSimulator>();
        Assert.Equal((row, expectedError, expectedRate), (row, error, simulator.EventsPerSecond));
    }

    [Fact]
    public async Task SetEventsPerSecond_CompanyAdmin_GivesRejectedAndKeepsTheRate()
    {
        // Arrange
        _configuration["TrafficSimulator:EventsPerSecond"] = "3";
        await using var example = await StartAsync();
        await using var client = await TrafficHubClient.ConnectAsync(example, _companyAdminOfAcme, Ct, TrafficSimulatorNames.HubRoute);

        // Act
        var error = await client.SetEventsPerSecondAsync(10, Ct);

        // Assert
        var simulator = example.App.Services.GetRequiredService<TrafficSimulator>();
        Assert.Equal((TrafficSimulatorNames.Rejected, _startRate), (error, simulator.EventsPerSecond));
    }

    [Fact]
    public async Task GetSimulator_OperatorAndCompanyAdmin_GiveTheRateAndTheRightOfEach()
    {
        // Arrange
        _configuration["TrafficSimulator:EventsPerSecond"] = "3";
        await using var example = await StartAsync();
        await using var operatorClient = await TrafficHubClient.ConnectAsync(example, _operator, Ct, TrafficSimulatorNames.HubRoute);
        await using var companyAdmin = await TrafficHubClient.ConnectAsync(example, _companyAdminOfAcme, Ct, TrafficSimulatorNames.HubRoute);

        // Act
        var ofOperator = await operatorClient.GetSimulatorAsync(Ct);
        var ofCompanyAdmin = await companyAdmin.GetSimulatorAsync(Ct);

        // Assert
        Assert.Equal(new TrafficSimulatorState(Enabled: false, CanSetEventsPerSecond: true, _startRate), ofOperator);
        Assert.Equal(new TrafficSimulatorState(Enabled: false, CanSetEventsPerSecond: false, _startRate), ofCompanyAdmin);
    }

    [Theory]
    [InlineData(TrafficHubClient.TrafficHubRoute)]
    [InlineData(TrafficSimulatorNames.HubRoute)]
    public async Task Negotiate_NoToken_Gives401(string route)
    {
        // Arrange
        await using var example = await StartAsync();
        using var client = example.App.GetTestServer().CreateClient();

        // Act
        using var response = await client.PostAsync($"{route}/negotiate?negotiateVersion=1", content: null, Ct);

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private async Task<ExampleWebApp> StartAsync()
    {
        var example = ExampleWebApp.Build(_configuration);
        await example.App.StartAsync(Ct);
        return example;
    }

    private static List<(string? Tenant, bool CanWatchTenant, string Companies)> Flat(IReadOnlyList<TrafficScope> scopes) =>
        [.. scopes.Select(static scope => (scope.Tenant, scope.CanWatchTenant, string.Join(',', scope.Companies)))];
}
