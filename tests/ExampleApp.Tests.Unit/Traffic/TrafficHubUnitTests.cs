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
/// The traffic hub of the web app on a test server (D339), with SignalR clients that send the token in the header. A
/// closed second arrives about two seconds after its counts.
/// </summary>
public sealed class TrafficHubUnitTests : IDisposable
{
    private const double _startRate = 3;
    private static readonly string _companyAdminOfAcme = TokenWithClaims("1", [TrafficAccess.CompanyAdmin], "north", "100");
    private static readonly string _operator = TokenOf("1", ExampleApplication.DeliveryAdmin);
    private readonly Dictionary<string, string?> _configuration = TestDatabases.NewSection().WithBearerSettings();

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
        var watch = await client.WatchAsync(tenant, company, Ct);

        // Assert
        Assert.Equal((row, expected), (row, watch.ErrorType));
    }

    [Fact]
    public async Task Watch_CompanyAdminOfAcme_GetsOnlyTheOutgoingRowsOfAcme()
    {
        // Arrange
        await using var example = await StartAsync();
        await using var client = await TrafficHubClient.ConnectAsync(example, _companyAdminOfAcme, Ct);
        Assert.Null((await client.WatchAsync("north", "100", Ct)).ErrorType);
        var counter = example.App.Services.GetRequiredService<TrafficCounter>();

        // Act
        counter.AddTry(AnOutgoingMessage(North, DeliveryTargetKind.Company, "100", type: "A"), PublishOutcome.Succeeded);
        counter.AddTry(AnOutgoingMessage(North, DeliveryTargetKind.Company, "200", type: "C"), PublishOutcome.Succeeded);
        counter.AddTry(AnOutgoingMessage(South, DeliveryTargetKind.Company, "100", type: "F"), PublishOutcome.Succeeded);

        // Assert
        var second = await client.WaitForSecondAsync(static second => second.Outgoing.Count > 0, Ct);
        Assert.Equal(("north", "100"), (second.Tenant, second.Company));
        Assert.Equal([new OutgoingTraffic("A", "SignalR", "Succeeded", false, 1)], second.Outgoing);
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
        var watch = await client.WatchAsync("north", company: null, Ct);

        // Assert
        var second = await client.WaitForSecondAsync(static second => second.Received.Count > 0 && second.Outgoing.Count > 0, Ct);
        Assert.Equal((null, 600, "north"), (watch.ErrorType, watch.HistorySeconds, second.Tenant));
        Assert.Contains(second.Outgoing, static row => row.Outcome == "Succeeded" && !row.Test);
    }

    [Fact]
    public async Task Watch_SecondClientAfterTraffic_GetsTheKeptSecondsWithTheTraffic()
    {
        // Arrange
        await using var example = await StartAsync();
        await using var first = await TrafficHubClient.ConnectAsync(example, _operator, Ct);
        await first.WatchAsync("north", company: null, Ct);
        example.App.Services.GetRequiredService<TrafficCounter>().AddTry(AnOutgoingMessage(North, type: "A"), PublishOutcome.Succeeded);
        var sent = await first.WaitForSecondAsync(static second => second.Outgoing.Count > 0, Ct);
        await using var later = await TrafficHubClient.ConnectAsync(example, _operator, Ct);

        // Act
        var watch = await later.WatchAsync("north", company: null, Ct);

        // Assert
        Assert.Equal(sent, watch.Seconds.Single(second => second.SecondUtc == sent.SecondUtc), TrafficSecondComparer.Instance);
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
        await using var client = await TrafficHubClient.ConnectAsync(example, _operator, Ct);

        // Act
        var error = await client.SetEventsPerSecondAsync(rate, Ct);

        // Assert
        var simulator = example.App.Services.GetRequiredService<TrafficSimulator>();
        Assert.Equal((row, expectedError, expectedRate), (row, error, simulator.EventsPerSecond));
    }

    [Fact]
    public async Task SetEventsPerSecond_CompanyAdmin_GivesForbiddenAndKeepsTheRate()
    {
        // Arrange
        _configuration["TrafficSimulator:EventsPerSecond"] = "3";
        await using var example = await StartAsync();
        await using var client = await TrafficHubClient.ConnectAsync(example, _companyAdminOfAcme, Ct);

        // Act
        var error = await client.SetEventsPerSecondAsync(10, Ct);

        // Assert
        var simulator = example.App.Services.GetRequiredService<TrafficSimulator>();
        Assert.Equal((TrafficNames.Forbidden, _startRate), (error, simulator.EventsPerSecond));
    }

    [Fact]
    public async Task GetSimulator_OperatorAndCompanyAdmin_GiveTheRateAndTheRightOfEach()
    {
        // Arrange
        _configuration["TrafficSimulator:EventsPerSecond"] = "3";
        await using var example = await StartAsync();
        await using var operatorClient = await TrafficHubClient.ConnectAsync(example, _operator, Ct);
        await using var companyAdmin = await TrafficHubClient.ConnectAsync(example, _companyAdminOfAcme, Ct);

        // Act
        var ofOperator = await operatorClient.GetSimulatorAsync(Ct);
        var ofCompanyAdmin = await companyAdmin.GetSimulatorAsync(Ct);

        // Assert
        Assert.Equal(new TrafficSimulatorState(Enabled: false, CanSetEventsPerSecond: true, _startRate), ofOperator);
        Assert.Equal(new TrafficSimulatorState(Enabled: false, CanSetEventsPerSecond: false, _startRate), ofCompanyAdmin);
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

    private static List<(string? Tenant, bool CanWatchTenant, string Companies)> Flat(IReadOnlyList<TrafficScope> scopes) =>
        [.. scopes.Select(static scope => (scope.Tenant, scope.CanWatchTenant, string.Join(',', scope.Companies)))];

    /// <summary>Compares two closed seconds by their values, because a record compares its lists by reference.</summary>
    private sealed class TrafficSecondComparer : IEqualityComparer<TrafficSecond>
    {
        public static TrafficSecondComparer Instance { get; } = new();

        public bool Equals(TrafficSecond? x, TrafficSecond? y) =>
            x is not null && y is not null && (x.Tenant, x.Company, x.SecondUtc) == (y.Tenant, y.Company, y.SecondUtc)
            && x.Received.SequenceEqual(y.Received) && x.Outgoing.SequenceEqual(y.Outgoing);

        public int GetHashCode(TrafficSecond obj) => obj.SecondUtc.GetHashCode();
    }
}
