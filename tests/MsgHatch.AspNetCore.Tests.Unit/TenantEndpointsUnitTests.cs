using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Api.Contracts;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Persistence;
using MsgHatch.Tests.Unit.TestTypes;
using MsgHatch.Tests.Shared;

namespace MsgHatch.AspNetCore.Tests.Unit;

/// <summary>
/// The routes of <c>MapMsgHatchTenants</c> (D394) with the in-memory tenant registry store, on Kestrel at a free port of the
/// loopback address. The test server sets no raw target of a request, and Kestrel does, so the tests of an escaped tenant id
/// need Kestrel (checked fact of phase 66). Each request has a signed-in caller of the test sign-in (D474).
/// </summary>
public sealed partial class TenantEndpointsUnitTests : IAsyncLifetime
{
    private WebApplication _app = null!;
    private HttpClient _client = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ITenantRegistryStore Store => _app.Services.GetRequiredService<ITenantRegistryStore>();

    public static TheoryData<string, string> EscapedIdRows => new()
    {
        { "slash", "a/b" },
        { "percent", "50%" },
        { "escaped slash as text", "a%2Fb" },
        { "accented letter", "Zürich" },
        { "space and plus", "a b+c" },
        { "question mark and hash", "a?b#c" },
    };

    public async ValueTask InitializeAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        TenantTestHost.AddTenants(builder.Services);
        builder.Services.AddMsgHatch(static o => o.Roles = MsgHatchRoles.Consumer);
        builder.Services.AddTestSignIn();
        _app = builder.Build();
        _app.MapMsgHatchTenants();
        await _app.StartAsync(Ct);
        _client = new HttpClient { BaseAddress = new Uri(_app.Urls.First()) };
    }

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _app.DisposeAsync();
    }

    [Theory]
    [MemberData(nameof(EscapedIdRows))]
    public async Task Put_IdThatThePathEscapes_StoresTheTenantWithThatId(string row, string id)
    {
        // Arrange
        using var request = Json(HttpMethod.Put, $"/tenants/{Uri.EscapeDataString(id)}", """{ "revision": 0, "displayName": "Shops" }""");

        // Act
        using var response = await _client.SendAsync(request, Ct);

        // Assert
        var stored = await Store.GetTenantsAsync(Ct);
        Assert.Equal((row, HttpStatusCode.OK, id), (row, response.StatusCode, Assert.Single(stored.Value).Tenant.Value));
    }

    [Fact]
    public async Task Put_NewTenant_Gives200WithTheSavedEntry()
    {
        // Arrange
        using var request = Json(HttpMethod.Put, "/tenants/north", """{ "revision": 0, "displayName": "North shops", "description": null }""");

        // Act
        using var response = await _client.SendAsync(request, Ct);

        // Assert
        Assert.Equal(
            (HttpStatusCode.OK, new TenantEntryResponse { Tenant = "north", DisplayName = "North shops", Description = null, Revision = 1, LastModifiedAtUtc = TenantTestHost.Now }),
            (response.StatusCode, JsonSerializer.Deserialize(await response.Content.ReadAsStringAsync(Ct), TenantResponseJson.Default.TenantEntryResponse)));
    }

    [Fact]
    public async Task Put_ContentTypeThatIsNotJson_Gives415AndStoresNothing()
    {
        // Arrange
        using var request = new HttpRequestMessage(HttpMethod.Put, "/tenants/north") { Content = new StringContent("""{ "revision": 0 }""", Encoding.UTF8, "text/plain") };

        // Act
        using var response = await _client.SendAsync(request, Ct);

        // Assert
        Assert.Equal((HttpStatusCode.UnsupportedMediaType, 0), (response.StatusCode, (await Store.GetTenantsAsync(Ct)).Value.Count));
    }

    [Theory]
    [InlineData("""{ "displayName": "North" }""")]
    [InlineData("""{ "revision": "one" }""")]
    [InlineData("not json")]
    public async Task Put_BodyThatIsNotValid_Gives400AndStoresNothing(string body)
    {
        // Arrange
        using var request = Json(HttpMethod.Put, "/tenants/north", body); // no valid revision

        // Act
        using var response = await _client.SendAsync(request, Ct);

        // Assert
        Assert.Equal((HttpStatusCode.BadRequest, 0), (response.StatusCode, (await Store.GetTenantsAsync(Ct)).Value.Count));
    }

    [Fact]
    public async Task Get_StoredTenant_Gives200WithItsEntry()
    {
        // Arrange
        await TenantTestHost.SaveAsync(_app.Services, "north");

        // Act
        using var response = await _client.GetAsync(new Uri("/tenants/north", UriKind.Relative), Ct);

        // Assert
        Assert.Equal(
            (HttpStatusCode.OK, new TenantEntryResponse { Tenant = "north", DisplayName = "Shops", Description = null, Revision = 1, LastModifiedAtUtc = TenantTestHost.Now }),
            (response.StatusCode, JsonSerializer.Deserialize(await response.Content.ReadAsStringAsync(Ct), TenantResponseJson.Default.TenantEntryResponse)));
    }

    [Fact]
    public async Task Get_UnknownTenant_Gives404WithTheErrorTypeNotFound()
    {
        // Arrange

        // Act
        using var response = await _client.GetAsync(new Uri("/tenants/north", UriKind.Relative), Ct);

        // Assert
        Assert.Equal((HttpStatusCode.NotFound, 404), (response.StatusCode, await ErrorCodeOf(response)));
    }

    [Fact]
    public async Task GetList_LimitAndAfter_Gives200WithThePageAfterTheCursor()
    {
        // Arrange
        await TenantTestHost.SaveAsync(_app.Services, "a", "b", "c");

        // Act
        using var response = await _client.GetAsync(new Uri("/tenants?limit=1&after=a", UriKind.Relative), Ct);

        // Assert
        Assert.Equal(
            (HttpStatusCode.OK, new TenantPageResponse
            {
                Items = [new TenantEntryResponse { Tenant = "b", DisplayName = "Shops", Description = null, Revision = 1, LastModifiedAtUtc = TenantTestHost.Now }],
                Next = "b",
            }),
            (response.StatusCode, JsonSerializer.Deserialize(await response.Content.ReadAsStringAsync(Ct), TenantResponseJson.Default.TenantPageResponse)));
    }

    [Theory]
    [InlineData("limit=many")]
    [InlineData("limit=0")]
    [InlineData("limit=501")]
    [InlineData("limit=1&limit=2")]
    [InlineData("after=")]
    [InlineData("after=a&after=b")]
    public async Task GetList_QueryValueThatIsNotValid_Gives400WithTheErrorTypeValidationFailed(string query)
    {
        // Arrange
        var uri = new Uri($"/tenants?{query}", UriKind.Relative); // a limit or a cursor that is not valid

        // Act
        using var response = await _client.GetAsync(uri, Ct);

        // Assert
        Assert.Equal((query, HttpStatusCode.BadRequest, 400), (query, response.StatusCode, await ErrorCodeOf(response)));
    }

    [Fact]
    public async Task Delete_StoredTenant_Gives204AndDeletesItsEntry_D395()
    {
        // Arrange
        await TenantTestHost.SaveAsync(_app.Services, "north", "south");

        // Act
        using var response = await _client.DeleteAsync(new Uri("/tenants/north", UriKind.Relative), Ct);

        // Assert
        Assert.Equal(
            (HttpStatusCode.NoContent, "south"),
            (response.StatusCode, Assert.Single((await Store.GetTenantsAsync(Ct)).Value).Tenant.Value));
    }

    private static HttpRequestMessage Json(HttpMethod method, string path, string body) =>
        new(method, path) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private static async Task<int?> ErrorCodeOf(HttpResponseMessage response)
    {
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        return problem.RootElement.TryGetProperty("errorType", out var errorType) ? errorType.Deserialize(ApiErrorJson.Default.FailureTypeBody)?.Code : null;
    }
}
