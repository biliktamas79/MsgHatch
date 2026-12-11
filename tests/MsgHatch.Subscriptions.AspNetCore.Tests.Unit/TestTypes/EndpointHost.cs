using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Api.Contracts;
using MsgHatch.Channels.Email;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Subscriptions.Management;
using MsgHatch.Subscriptions.Tests.Unit.TestTypes;
using MsgHatch.Subscriptions.Verification;
using MsgHatch.Tests.Shared;
using NSubstitute;

namespace MsgHatch.Subscriptions.AspNetCore.Tests.Unit.TestTypes;

/// <summary>
/// A web application on a <see cref="TestServer"/> with the subscription endpoints, the message types A to E of the
/// scenario, and a manager substitute and a verifier substitute for <see cref="TenantKey.None"/> and for the tenant <c>t2</c>. A request with
/// the header <see cref="UserHeader"/> has a signed-in user with that id, and the header <see cref="TenantHeader"/> gives
/// the tenant of that user. Each request has a signed-in caller of the test sign-in, because each group requires
/// authorization (D474).
/// </summary>
public sealed class EndpointHost : IAsyncDisposable
{
    public const string UserHeader = "X-Test-User";
    public const string TenantHeader = "X-Test-Tenant";

    public static readonly TenantId T2 = new("t2");

    private readonly WebApplication _app;

    private EndpointHost(
        WebApplication app, ISubscriptionManagement manager, ISubscriptionManagement t2Manager, IRoutingVerifier verifier, IRoutingVerifier t2Verifier)
    {
        _app = app;
        Manager = manager;
        T2Manager = t2Manager;
        Verifier = verifier;
        T2Verifier = t2Verifier;
        Client = app.GetTestClient();
    }

    /// <summary>The manager of <see cref="TenantKey.None"/>.</summary>
    public ISubscriptionManagement Manager { get; }

    /// <summary>The manager of the tenant <see cref="T2"/>.</summary>
    public ISubscriptionManagement T2Manager { get; }

    /// <summary>The routing verifier of <see cref="TenantKey.None"/>.</summary>
    public IRoutingVerifier Verifier { get; }

    /// <summary>The routing verifier of the tenant <see cref="T2"/>.</summary>
    public IRoutingVerifier T2Verifier { get; }

    public HttpClient Client { get; }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>The access rule of a host that lets each caller use each tenant (D369).</summary>
    public static void AllowEachTenant(SubscriptionEndpointOptions options) => options.CanAccess = static (_, _, _) => ValueTask.FromResult(true);

    /// <summary>Starts the host. With no <paramref name="configure"/>, the administrator routes have no access rule, so a <c>tenantId</c> gives 403.</summary>
    public static async Task<EndpointHost> StartAsync(
        Action<MySubscriptionEndpointOptions>? configureMe = null,
        Action<SubscriptionEndpointOptions>? configure = null,
        Action<IServiceCollection>? services = null)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddScenarioHost(static _ => Substitute.For<ISubscriptionStore>(), static _ => Substitute.For<IRecipientDirectory>());
        var manager = Substitute.For<ISubscriptionManagement>();
        var t2Manager = Substitute.For<ISubscriptionManagement>();
        AddBoth(builder.Services, TenantKey.None, manager);
        AddBoth(builder.Services, TenantKey.For(T2), t2Manager);
        var verifier = Substitute.For<IRoutingVerifier>();
        var t2Verifier = Substitute.For<IRoutingVerifier>();
        builder.Services.AddKeyedSingleton(TenantKey.None, verifier);
        builder.Services.AddKeyedSingleton(TenantKey.For(T2), t2Verifier);
        services?.Invoke(builder.Services);
        builder.Services.AddTestSignIn(ClaimsOfTheHeaders);
        var app = builder.Build();
        app.MapMsgHatchSubscriptions(configure: configure);
        if (configureMe is not null)
        {
            app.MapMsgHatchMySubscriptions(configureMe);
        }

        await app.StartAsync(Ct);
        return new EndpointHost(app, manager, t2Manager, verifier, t2Verifier);
    }

    /// <summary>
    /// The <c>/me</c> options of the tests: the user and the tenant of the claims that the headers give, and only the
    /// channel <c>Email</c>.
    /// </summary>
    public static void WithSignedInUser(MySubscriptionEndpointOptions options)
    {
        options.Channels.Add(EmailChannel.Id);
        options.CurrentUser = static user => user.FindFirst(UserHeader)?.Value is { } id ? new UserId(id) : null;
        options.CurrentTenant = static user => user.FindFirst(TenantHeader)?.Value is { } tenant ? new TenantId(tenant) : null;
    }

    public Task<HttpResponseMessage> GetAsync(string path, string? user = null, string? tenant = null) =>
        SendAsync(HttpMethod.Get, path, body: null, user, tenant);

    public Task<HttpResponseMessage> DeleteAsync(string path, string? user = null, string? tenant = null) =>
        SendAsync(HttpMethod.Delete, path, body: null, user, tenant);

    public Task<HttpResponseMessage> SendAsync(
        HttpMethod method, string path, string? body, string? user = null, string? tenant = null, string mediaType = "application/json")
    {
        var request = new HttpRequestMessage(method, path)
        {
            Content = body is null ? null : new StringContent(body, Encoding.UTF8, mediaType),
        };
        AddHeader(request, UserHeader, user);
        AddHeader(request, TenantHeader, tenant);
        return Client.SendAsync(request, Ct);
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _app.DisposeAsync();
    }

    /// <summary>Gives the status code and the title of a problem response, for example <c>(400, "ValidationFailed")</c>.</summary>
    public static async Task<(int Status, string? Title)> ProblemOf(HttpResponseMessage response)
    {
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(Ct);
        return ((int)response.StatusCode, problem?.Title);
    }

    /// <summary>Gives the status, the title, the detail, and the member <c>errorType</c> of a problem response (D233).</summary>
    public static async Task<(int Status, string? Title, string? Detail, FailureTypeBody? FailureType)> ProblemWithErrorTypeOf(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        var root = document.RootElement;
        return (
            (int)response.StatusCode,
            root.GetProperty("title").GetString(),
            root.GetProperty("detail").GetString(),
            root.TryGetProperty("errorType", out var errorType) ? errorType.Deserialize(ApiErrorJson.Default.FailureTypeBody) : null);
    }

    /// <summary>A manager result with an error, for example for <c>Returns</c>.</summary>
    public static ValueTask<FailureOr<T>> Failure<T>(FailureType type) => ValueTask.FromResult(FailureOr<T>.ForFailure(new Failure(type, "The test failure.")));

    /// <summary>A manager result with a value.</summary>
    public static ValueTask<FailureOr<T>> Success<T>(T value) => ValueTask.FromResult(FailureOr<T>.ForValue(value));

    private static void AddBoth(IServiceCollection services, TenantKey key, ISubscriptionManagement management)
    {
        services.AddKeyedSingleton<ISubscriptionQueries>(key, management);
        services.AddKeyedSingleton<ISubscriptionCommands>(key, management);
    }

    private static void AddHeader(HttpRequestMessage request, string name, string? value)
    {
        if (value is not null)
        {
            request.Headers.Add(name, value);
        }
    }

    private static IEnumerable<Claim> ClaimsOfTheHeaders(HttpRequest request) =>
    [
        .. request.Headers[UserHeader].Select(static id => new Claim(UserHeader, id!)),
        .. request.Headers[TenantHeader].Select(static tenant => new Claim(TenantHeader, tenant!)),
    ];
}
