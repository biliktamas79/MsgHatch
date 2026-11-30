using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ExampleApp.Tests.Unit.TestTypes;
using ExampleApp.Traffic;
using Microsoft.AspNetCore.TestHost;
using MsgHatch.Data.Sqlite.Tests.Unit.TestTypes;
using static ExampleApp.Tests.Unit.TestTypes.ExampleHost;
using static ExampleApp.Tests.Unit.TestTypes.ExampleTokens;

namespace ExampleApp.Tests.Unit.Traffic;

/// <summary>The interval API of the live traffic (D339) on a test server.</summary>
public sealed class TrafficEndpointsUnitTests : IDisposable
{
    private static readonly string _operator = TokenOf("1", ExampleApplication.DeliveryAdmin);
    private static readonly string _tenantAdminOfNorth = TokenWithClaims("1", [TrafficAccess.TenantAdmin], "north", company: null);
    private static readonly string _companyAdminOfAcme = TokenWithClaims("1", [TrafficAccess.CompanyAdmin], "north", "100");
    private readonly Dictionary<string, string?> _configuration = TestDatabases.NewSection().WithBearerSettings();

    public void Dispose() => _configuration.Delete();

    [Theory]
    [InlineData(0)]
    [InlineData(11)]
    public async Task Put_SecondsOutsideOneToTen_Gives400WithValidationFailed(int seconds)
    {
        // Arrange
        await using var example = await StartAsync();
        using var client = example.App.GetTestServer().CreateClient();

        // Act
        using var response = await SendAsync(client, HttpMethod.Put, "north", _operator, new TrafficInterval(seconds));

        // Assert
        Assert.Equal((HttpStatusCode.BadRequest, "ValidationFailed"), (response.StatusCode, await ErrorTypeOf(response)));
    }

    [Fact]
    public async Task PutAndGet_TenantAdminOfNorth_SetsAndReadsTheIntervalOfNorth()
    {
        // Arrange
        await using var example = await StartAsync();
        using var client = example.App.GetTestServer().CreateClient();

        // Act
        using var put = await SendAsync(client, HttpMethod.Put, "north", _tenantAdminOfNorth, new TrafficInterval(3));
        using var get = await SendAsync(client, HttpMethod.Get, "north", _tenantAdminOfNorth, body: null);

        // Assert
        Assert.Equal(
            (HttpStatusCode.NoContent, HttpStatusCode.OK, 3),
            (put.StatusCode, get.StatusCode, (await get.Content.ReadFromJsonAsync<TrafficInterval>(Ct))!.Seconds));
    }

    [Theory]
    [InlineData("company admin, PUT", "PUT", "north", HttpStatusCode.Forbidden)]
    [InlineData("company admin, GET of its tenant", "GET", "north", HttpStatusCode.OK)]
    [InlineData("company admin, GET of another tenant", "GET", "south", HttpStatusCode.Forbidden)]
    public async Task Send_CompanyAdminOfAcme_GivesTheStatusOfItsRights(string row, string method, string tenant, HttpStatusCode expected)
    {
        // Arrange
        await using var example = await StartAsync();
        using var client = example.App.GetTestServer().CreateClient();

        // Act
        using var response = await SendAsync(client, new HttpMethod(method), tenant, _companyAdminOfAcme, new TrafficInterval(3));

        // Assert
        Assert.Equal((row, expected), (row, response.StatusCode));
    }

    [Fact]
    public async Task Get_NoToken_Gives401()
    {
        // Arrange
        await using var example = await StartAsync();
        using var client = example.App.GetTestServer().CreateClient();

        // Act
        using var response = await client.GetAsync($"{TrafficNames.IntervalRoute}?tenant=north", Ct);

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Put_TwoSecondsForNorth_GivesTheNextWindowOfNorthTheIntervalTwo()
    {
        // Arrange
        await using var example = await StartAsync();
        using var client = example.App.GetTestServer().CreateClient();
        await using var hub = await TrafficHubClient.ConnectAsync(example, _operator, Ct);
        Assert.Null(await hub.WatchAsync("north", company: null, Ct));

        // Act
        using var response = await SendAsync(client, HttpMethod.Put, "north", _operator, new TrafficInterval(2));

        // Assert
        var window = await hub.WaitForWindowAsync(static stats => stats.IntervalSeconds == 2, Ct);
        Assert.Equal((HttpStatusCode.NoContent, "north", 2), (response.StatusCode, window.Tenant, window.IntervalSeconds));
    }

    private async Task<ExampleWebApp> StartAsync()
    {
        var example = ExampleWebApp.Build(_configuration);
        await example.App.StartAsync(Ct);
        return example;
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string tenant, string token, TrafficInterval? body)
    {
        using var request = new HttpRequestMessage(method, $"{TrafficNames.IntervalRoute}?tenant={tenant}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (method == HttpMethod.Put)
        {
            request.Content = JsonContent.Create(body);
        }

        return await client.SendAsync(request, Ct);
    }

    private static async Task<string?> ErrorTypeOf(HttpResponseMessage response)
    {
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        return problem.RootElement.GetProperty("errorType").GetString();
    }
}
