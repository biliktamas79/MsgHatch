using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Http.Connections.Client;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Outbox;
using MsgHatch.Domain.Tests.Unit.TestTypes;
using MsgHatch.Domain.Traffic;

namespace MsgHatch.AspNetCore.Tests.Unit.TestTypes;

/// <summary>
/// A web application on a <see cref="TestServer"/> with the traffic monitoring, the fake clock, and the traffic hub, which
/// needs a signed-in caller. The headers of a SignalR client give its role, tenant, and company, so a test needs no
/// token. The rules of <see cref="CanWatch"/> know three roles: the operator watches each scope, a tenant admin its
/// tenant, and a company admin its company.
/// </summary>
public sealed class TrafficHubHost : IAsyncDisposable
{
    public const string Operator = "operator";
    public const string TenantAdmin = "tenant";
    public const string CompanyAdmin = "company";

    private const string _roleHeader = "X-Test-Role";
    private const string _tenantHeader = "X-Test-Tenant";
    private const string _companyHeader = "X-Test-Company";

    private readonly WebApplication _app;
    private readonly CancellationTokenSource _stop;
    private readonly Task _monitor;

    private TrafficHubHost(WebApplication app, FakeTimeProvider time)
    {
        _app = app;
        Time = time;
        _stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        _monitor = app.Services.GetRequiredService<ITrafficMonitor>().RunAsync(_stop.Token).AsTask();
    }

    public FakeTimeProvider Time { get; }

    public IServiceProvider Services => _app.Services;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>The rules of the tests: the operator watches each scope, an admin only the scopes of its claims.</summary>
    public static bool CanWatch(ClaimsPrincipal caller, string? tenant, string? company) =>
        caller.IsInRole(Operator)
        || (tenant is not null && caller.IsInRole(TenantAdmin) && caller.FindFirstValue(_tenantHeader) == tenant)
        || (company is not null && caller.IsInRole(CompanyAdmin) && caller.FindFirstValue(_tenantHeader) == tenant
            && caller.FindFirstValue(_companyHeader) == company);

    /// <summary>Starts the host with the rules of <see cref="CanWatch"/>, or with the rules of <paramref name="configure"/>.</summary>
    public static async Task<TrafficHubHost> StartAsync(Action<TrafficHubOptions>? configure = null, ITrafficQueries? queries = null)
    {
        var time = TestHost.NewFakeTime();
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddSingleton<TimeProvider>(time);
        builder.Services.AddSignalR();
        var msgHatch = builder.Services.AddMsgHatch(static o => o.Roles = MsgHatchRoles.None)
            .UseTrafficMonitoring()
            .UseInboxDispatchStore(static _ => new NoOpInboxDispatchStore())
            .UseOutboxDispatchStore(static _ => new NoOpOutboxDispatchStore());
        if (queries is not null)
        {
            msgHatch.UseTrafficQueries((_, _) => queries);
        }

        builder.Services.AddAuthentication(HeaderHandler.SchemeName).AddScheme<AuthenticationSchemeOptions, HeaderHandler>(HeaderHandler.SchemeName, null);
        builder.Services.AddAuthorization();
        var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapMsgHatchTraffic(configure: configure ?? (static options => options.CanWatch = CanWatch)).RequireAuthorization();
        await app.StartAsync(Ct);
        return new TrafficHubHost(app, time);
    }

    /// <summary>Starts a SignalR client with long polling through the test server. A client with no role is not signed in.</summary>
    public async Task<HubConnection> ConnectAsync(string? role, string? tenant = null, string? company = null)
    {
        var server = _app.GetTestServer();
        var connection = new HubConnectionBuilder()
            .WithUrl(new Uri(server.BaseAddress, "hubs/traffic"), options =>
            {
                options.Transports = HttpTransportType.LongPolling;
                options.HttpMessageHandlerFactory = _ => server.CreateHandler();
                AddHeader(options, _roleHeader, role);
                AddHeader(options, _tenantHeader, tenant);
                AddHeader(options, _companyHeader, company);
            })
            .Build();
        await connection.StartAsync(Ct);
        return connection;
    }

    /// <summary>Counts one try of an outgoing message through the traffic wrapper of the outbox dispatch store.</summary>
    public async Task RecordTryAsync(OutgoingMessage message) =>
        await Services.GetRequiredService<IOutboxDispatchStore>().RecordTryAsync(message, TrafficMessages.ATry(message), nextTryAtUtc: null, Ct);

    /// <summary>Moves the clock one second at a time, and waits for each closed second on an in-process watch of a tenant.</summary>
    public async Task AdvanceAsync(string tenant, int seconds)
    {
        await using var watch = new TrafficWatch(Services.GetRequiredService<ITrafficQueries>(), tenant, company: null);
        for (var index = 0; index < seconds; index++)
        {
            var next = watch.NextSecondAsync();
            Time.Advance(TimeSpan.FromSeconds(1));
            await next;
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        await _monitor;
        _stop.Dispose();
        await _app.StopAsync(Ct);
        await _app.DisposeAsync();
    }

    /// <summary>The error type of a hub error, which the hub sends as the message after <c>HubException: </c>.</summary>
    public static string ErrorTypeOf(Exception? exception)
    {
        var message = Assert.IsType<HubException>(exception).Message;
        return message[(message.LastIndexOf("HubException: ", StringComparison.Ordinal) + "HubException: ".Length)..];
    }

    private static void AddHeader(HttpConnectionOptions options, string name, string? value)
    {
        if (value is not null)
        {
            options.Headers[name] = value;
        }
    }

    /// <summary>Signs in a caller with the role, the tenant, and the company of its headers. A caller with no role is not signed in.</summary>
    private sealed class HeaderHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        public const string SchemeName = "TestHeaders";

        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var role = Request.Headers[_roleHeader].ToString();
            if (role.Length == 0)
            {
                return Task.FromResult(AuthenticateResult.NoResult());
            }

            Claim[] claims =
            [
                new(ClaimTypes.Role, role),
                .. new[] { _tenantHeader, _companyHeader }
                    .Where(header => Request.Headers.ContainsKey(header))
                    .Select(header => new Claim(header, Request.Headers[header].ToString())),
            ];
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity(claims, SchemeName)), SchemeName)));
        }
    }
}
