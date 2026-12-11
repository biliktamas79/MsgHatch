using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Data.Sqlite.DependencyInjection;
using MsgHatch.Data.Sqlite.Tests.Unit.TestTypes;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Persistence;
using MsgHatch.Tests.Unit.TestTypes;
using MsgHatch.Tests.Shared;

namespace MsgHatch.AspNetCore.Tests.Unit;

/// <summary>
/// The check of D370 of the management routes with the stored tenants of <c>UseStoredTenants</c> on the SQLite tenant stores
/// (D391, D393): a tenant of the registry gets its file, and an unknown tenant gets 404 and no file.
/// </summary>
public sealed class StoredTenantAccessUnitTests : IAsyncLifetime
{
    private readonly TenantDatabaseFolder _folder = new();
    private WebApplication _app = null!;
    private HttpClient _client = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(_folder.Section);
        builder.Services.AddMsgHatch(static o => o.Roles = MsgHatchRoles.Consumer).AddTestChannel().UseStoredTenants().UseSqliteTenantStores();
        builder.Services.AddTestSignIn();
        _app = builder.Build();
        _app.MapMsgHatchDelivery(configure: static options => options.CanAccess = static (_, _, _) => ValueTask.FromResult(true));
        await _app.StartAsync(Ct);
        _client = _app.GetTestClient();
        await _app.Services.GetRequiredService<ITenantRegistryStore>().SaveTenantAsync(new TenantEntry
        {
            Tenant = new TenantId("north"),
            DisplayName = null,
            Description = null,
            Revision = 1,
            LastModifiedAtUtc = TestHost.Start.UtcDateTime,
        }, Ct);
    }

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _app.DisposeAsync();
        _folder.Dispose();
    }

    [Fact]
    public async Task GetOutbox_TenantOfTheRegistry_Gives200AndOpensTheFileOfTheTenant_D391()
    {
        // Act
        using var response = await _client.GetAsync(new Uri("/delivery/outbox?tenantId=north", UriKind.Relative), Ct);

        // Assert
        Assert.Equal((HttpStatusCode.OK, true), (response.StatusCode, _folder.FileNames.Contains("msghatch-north.db")));
    }

    [Fact]
    public async Task GetOutbox_UnknownTenant_Gives404AndMakesNoFile_D370()
    {
        // Act
        using var response = await _client.GetAsync(new Uri("/delivery/outbox?tenantId=west", UriKind.Relative), Ct); // not in the registry

        // Assert
        Assert.Equal((HttpStatusCode.NotFound, false), (response.StatusCode, _folder.FileNames.Any(static name => name.Contains("west", StringComparison.Ordinal))));
    }
}
