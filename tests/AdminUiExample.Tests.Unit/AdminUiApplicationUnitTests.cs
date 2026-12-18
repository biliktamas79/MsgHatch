using System.Text.RegularExpressions;
using System.Net;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Options;
using MsgHatch.AdminUI.Blazor;
using MsgHatch.Api.Client;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;
using MsgHatch.Domain.Traffic;
using MsgHatch.Subscriptions.Management;
using MsgHatch.Subscriptions.Verification;
using MsgHatch.Templates;
using MsgHatch.Templates.Management;
using MsgHatch.Tests.Shared;

namespace AdminUiExample.Tests.Unit;

public sealed class AdminUiApplicationUnitTests
{
    private const string _testToken = "test-token-of-the-unit-tests";

    [Fact]
    public async Task Build_ClientHost_SendsTheCallOfEachInterfaceOverHttpWithTheTokenOfTheConfiguration()
    {
        // Arrange
        var handler = new RecordingHandler();
        await using var app = Build(handler);
        await using var scope = app.Services.CreateAsyncScope();
        var ct = TestContext.Current.CancellationToken;
        var id = Guid.Parse("00000000-0000-0000-0000-000000000001");

        // Act
        await Service<ISubscriptionQueries>(scope).GetChannelsAsync(ct);
        await Service<ISubscriptionCommands>(scope).DeleteAsync(id, ct);
        await Service<IRoutingVerifier>(scope).VerifyAsync(new RoutingVerificationRequest { TestUsers = [new UserId("1")], Languages = ["en"] }, ct);
        await Service<ITemplateQueries>(scope).GetTemplatesAsync(new TemplateQuery(), ct);
        await Service<ITemplateCommands>(scope).DeleteTemplateAsync(new TemplateLookup(new MessageType("Requests"), "en", null, "subject", TemplatePartKind.PlainText), ct);

        // Assert
        Assert.Equal(
            [
                "GET http://127.0.0.1:5080/api/subscriptions/channels",
                "DELETE http://127.0.0.1:5080/api/subscriptions/00000000-0000-0000-0000-000000000001",
                "POST http://127.0.0.1:5080/api/subscriptions/verification",
                "GET http://127.0.0.1:5080/api/templates",
                "DELETE http://127.0.0.1:5080/api/templates/Requests/en/subject/PlainText",
            ],
            handler.Requests.Select(static request => request.Call));
        Assert.All(handler.Requests, static request => Assert.Equal("Bearer " + _testToken, request.Authorization));
    }

    [Fact]
    public async Task Build_ClientHost_SendsTheTenantQueriesOverHttpWithTheTokenOfTheConfiguration_D394()
    {
        // Arrange
        var handler = new RecordingHandler();
        await using var app = Build(handler);
        await using var scope = app.Services.CreateAsyncScope();
        var ct = TestContext.Current.CancellationToken;

        // Act
        await Service<ITenantQueries>(scope).GetTenantsAsync(new TenantQuery(), ct);

        // Assert
        Assert.Equal([("GET http://127.0.0.1:5080/api/tenants?limit=100", "Bearer " + _testToken)], handler.Requests);
    }

    [Fact]
    public async Task Build_ClientHost_SendsTheRegistryQueriesOverHttpWithTheTokenOfTheConfiguration()
    {
        // Arrange
        var handler = new RecordingHandler();
        await using var app = Build(handler);
        await using var scope = app.Services.CreateAsyncScope();
        var ct = TestContext.Current.CancellationToken;

        // Act
        await Service<IRegistryQueries>(scope).GetChannelsAsync(ct);
        await Service<IRegistryQueries>(scope).GetMessageTypesAsync(ct);

        // Assert
        Assert.Equal(
            [
                ("GET http://127.0.0.1:5080/api/registry/channels", "Bearer " + _testToken),
                ("GET http://127.0.0.1:5080/api/registry/message-types", "Bearer " + _testToken),
            ],
            handler.Requests);
    }

    [Fact]
    public async Task Build_ClientHost_SendsTheDeliveryCallsOverHttpWithTheTokenOfTheConfiguration()
    {
        // Arrange
        var handler = new RecordingHandler();
        await using var app = Build(handler);
        await using var scope = app.Services.CreateAsyncScope();
        var ct = TestContext.Current.CancellationToken;

        // Act
        await Service<IDeliveryQueries>(scope).GetChannelsAsync(ct);
        await Service<IDeliveryCommands>(scope).DeleteTestDataAsync(ct);

        // Assert
        Assert.Equal(
            [
                ("GET http://127.0.0.1:5080/api/delivery/channels", "Bearer " + _testToken),
                ("DELETE http://127.0.0.1:5080/api/delivery/test-data", "Bearer " + _testToken),
            ],
            handler.Requests);
    }

    [Fact]
    public async Task Build_ClientHost_WritesOneLogRecordForEachApiCall()
    {
        // Arrange
        await using var app = Build(new RecordingHandler());
        await using var scope = app.Services.CreateAsyncScope();
        var logs = app.Services.GetFakeLogCollector();
        logs.Clear();

        // Act
        await CallOneOperationOfEachClientAsync(scope);

        // Assert
        Assert.Equal(
            [(1120, LogLevel.Debug), (1132, LogLevel.Debug), (2017, LogLevel.Debug), (2911, LogLevel.Debug), (1800, LogLevel.Debug)],
            logs.GetSnapshot().Select(static record => (record.Id.Id, record.Level)));
    }

    [Fact]
    public async Task Build_ClientHostWithNoApi_WritesOneLogRecordForEachFailedApiCall()
    {
        // Arrange
        await using var app = Build(new RecordingHandler(available: false));
        await using var scope = app.Services.CreateAsyncScope();
        var logs = app.Services.GetFakeLogCollector();
        logs.Clear();

        // Act
        await CallOneOperationOfEachClientAsync(scope);

        // Assert
        Assert.Equal(
            [(1121, LogLevel.Warning), (1133, LogLevel.Warning), (2018, LogLevel.Warning), (2912, LogLevel.Warning), (1801, LogLevel.Warning)],
            logs.GetSnapshot().Select(static record => (record.Id.Id, record.Level)));
    }

    [Fact]
    public async Task Get_TemplateList_SendsNoApiCallInThePrerender_I9()
    {
        // Arrange
        var handler = new RecordingHandler();
        await using var app = Build(handler);
        await app.StartAsync(TestContext.Current.CancellationToken);

        // Act
        var page = await app.GetTestClient().GetStringAsync(new Uri("/msghatch/templates", UriKind.Relative), TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(handler.Requests);
        Assert.Contains("bootstrap@5.3.3", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Get_Page_LoadsTheThemeScriptBeforeTheStylesAndHasTheThemeSwitch()
    {
        // Arrange
        await using var app = Build(new RecordingHandler(available: false));
        await app.StartAsync(TestContext.Current.CancellationToken);

        // Act
        var page = await app.GetTestClient().GetStringAsync(new Uri("/msghatch/templates", UriKind.Relative), TestContext.Current.CancellationToken);
        var script = Regex.Match(page, "<script src=\"(?<src>theme[^\"]*\\.js)\"").Groups["src"].Value;

        // Assert
        Assert.Equal(
            (true, true, true),
            (script.Length > 0, page.IndexOf(script, StringComparison.Ordinal) < page.IndexOf("bootstrap@5.3.3", StringComparison.Ordinal),
                page.Contains("data-theme-toggle", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Get_Home_HasTheMenuLinksInTheOrderOfTheAdminPages()
    {
        // Arrange
        await using var app = Build(new RecordingHandler(available: false));
        await app.StartAsync(TestContext.Current.CancellationToken);

        // Act
        var page = await app.GetTestClient().GetStringAsync(new Uri("/", UriKind.Relative), TestContext.Current.CancellationToken);

        var links = Regex.Matches(page, "<a\\b(?=[^>]*\\bclass=\"nav-link[^\"]*\")[^>]*>(?<text>[^<]*)</a>");

        // Assert
        Assert.Equal(
            ["Channels", "Message types", "Tenants", "Subscriptions", "Templates", "Template files", "Verification", "Traffic", "Live traffic", "Simulator", "Outbox", "Inbox"],
            links.Select(static match => match.Groups["text"].Value));
    }

    [Theory]
    [InlineData("/msghatch/subscriptions", "Subscriptions")]
    [InlineData("/msghatch/subscriptions/00000000-0000-0000-0000-000000000001", "Subscriptions")]
    [InlineData("/msghatch/subscriptions/verification", "Verification")]
    [InlineData("/msghatch/templates", "Templates")]
    [InlineData("/msghatch/template-files", "Template files")]
    [InlineData("/msghatch/channels", "Channels")]
    [InlineData("/msghatch/channels/Email", "Channels")]
    [InlineData("/msghatch/channels/Email/edit", "Channels")]
    [InlineData("/msghatch/message-types", "Message types")]
    [InlineData("/msghatch/message-types/A/edit", "Message types")]
    [InlineData("/msghatch/tenants", "Tenants")]
    [InlineData("/msghatch/tenants/north/edit", "Tenants")]
    [InlineData("/msghatch/traffic", "Traffic")]
    [InlineData("/msghatch/live-traffic", "Live traffic")]
    [InlineData("/simulator", "Simulator")]
    [InlineData("/msghatch/outbox", "Outbox")]
    [InlineData("/msghatch/outbox/00000000-0000-0000-0000-000000000001", "Outbox")]
    [InlineData("/msghatch/inbox", "Inbox")]
    [InlineData("/msghatch/inbox/00000000-0000-0000-0000-000000000001", "Inbox")]
    public async Task Get_Page_MarksOnlyTheMenuLinkOfItsPageAsActive(string path, string link)
    {
        // Arrange
        await using var app = Build(new RecordingHandler(available: false));
        await app.StartAsync(TestContext.Current.CancellationToken);

        // Act
        var page = await app.GetTestClient().GetStringAsync(new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken);

        var active = Regex.Matches(page, "<a\\b(?=[^>]*\\bclass=\"nav-link active\")[^>]*>(?<text>[^<]*)</a>");

        // Assert
        Assert.Equal([link], active.Select(static match => match.Groups["text"].Value));
    }

    [Theory]
    [InlineData(null, _testToken)]
    [InlineData("traffic-token", "traffic-token")]
    public async Task Build_ClientHost_SelectsTheTrafficClientWithTheAddressAndTheTokenOfTheOptions(string? trafficToken, string expectedToken)
    {
        // Arrange
        await using var app = Build(new RecordingHandler(), trafficToken: trafficToken);

        // Act
        var options = app.Services.GetRequiredService<IOptions<TrafficApiClientOptions>>().Value;

        // Assert
        Assert.Equal(("http://127.0.0.1:5080/", "/hubs/traffic", expectedToken), (options.BaseAddress?.AbsoluteUri, options.HubPath, await options.AccessTokenProvider!()));
        Assert.NotNull(app.Services.GetRequiredService<ITrafficQueries>());
    }

    [Theory]
    [InlineData("/msghatch/channels")]
    [InlineData("/msghatch/subscriptions")]
    [InlineData("/msghatch/templates")]
    public async Task Get_AdminRouteWithAPolicyThatRefusesEachCaller_Gives403AndSendsNoApiCall_D486(string path)
    {
        // Arrange
        var handler = new RecordingHandler();
        await using var app = Build(handler, services: RefuseEachCaller);
        await app.StartAsync(TestContext.Current.CancellationToken);

        // Act
        using var response = await app.GetTestClient().GetAsync(new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((HttpStatusCode.Forbidden, 0), (response.StatusCode, handler.Requests.Count));
    }

    [Fact]
    public async Task Build_ClientHost_SetsTheLimitOfAMessageOfTheCircuitTo4MiB_D585()
    {
        // Arrange
        IServiceCollection registrations = new ServiceCollection();
        await using var app = Build(new RecordingHandler(), services: services => registrations = services);
        var circuitHubOptions = registrations
            .Select(static registration => registration.ServiceType)
            .Where(static type => type.IsConstructedGenericType)
            .SelectMany(static type => type.GenericTypeArguments)
            .Where(static type => type.IsConstructedGenericType && type.GetGenericTypeDefinition() == typeof(HubOptions<>))
            .Distinct()
            .Single();

        // Act
        var options = (IOptions<HubOptions>)app.Services.GetRequiredService(typeof(IOptions<>).MakeGenericType(circuitHubOptions));

        // Assert
        Assert.Equal(4_194_304L, options.Value.MaximumReceiveMessageSize);
    }

    [Fact]
    public async Task Start_NoApiToken_StopsTheStartWithAnOptionsError()
    {
        // Arrange
        await using var app = Build(new RecordingHandler(), token: null);

        // Act and assert
        await Assert.ThrowsAsync<OptionsValidationException>(() => app.StartAsync(TestContext.Current.CancellationToken));
    }

    private static WebApplication Build(
        RecordingHandler handler, string? token = _testToken, string? trafficToken = null, Action<IServiceCollection>? services = null)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing", ApplicationName = typeof(AdminUiApplication).Assembly.GetName().Name });
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders().AddFakeLogging();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            [$"{AdminUiExampleOptions.SectionName}:ApiToken"] = token,
            [$"{AdminUiExampleOptions.SectionName}:TrafficToken"] = trafficToken,
        });
        builder.Services.ConfigureAll<HttpClientFactoryOptions>(options => options.HttpMessageHandlerBuilderActions.Add(http => http.PrimaryHandler = handler));
        services?.Invoke(builder.Services);
        return AdminUiApplication.Build(builder);
    }

    /// <summary>
    /// Signs in each caller, and replaces the policy of the example, which admits each caller, with a policy that refuses
    /// each caller. The post-configuration runs after the configuration of the example.
    /// </summary>
    private static void RefuseEachCaller(IServiceCollection services)
    {
        services.AddTestSignIn();
        services.PostConfigure<AuthorizationOptions>(static options => options.AddPolicy("MsgHatchAdmin", static policy => policy.RequireAssertion(static _ => false)));
    }

    private static async Task CallOneOperationOfEachClientAsync(AsyncServiceScope scope)
    {
        var ct = TestContext.Current.CancellationToken;
        await Service<ISubscriptionQueries>(scope).GetChannelsAsync(ct);
        await Service<ISubscriptionCommands>(scope).DeleteAsync(Guid.Parse("00000000-0000-0000-0000-000000000001"), ct);
        await Service<ITemplateQueries>(scope).GetTemplatesAsync(new TemplateQuery(), ct);
        await Service<IRegistryQueries>(scope).GetMessageTypesAsync(ct);
        await Service<IDeliveryQueries>(scope).GetChannelsAsync(ct);
    }

    private static TService Service<TService>(AsyncServiceScope scope)
        where TService : notnull =>
        scope.ServiceProvider.GetRequiredKeyedService<TService>(TenantKey.None);

    private sealed class RecordingHandler(bool available = true) : HttpMessageHandler
    {
        public List<(string Call, string? Authorization)> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(($"{request.Method} {request.RequestUri}", request.Headers.Authorization?.ToString()));
            return available
                ? Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("[]", Encoding.UTF8, "application/json") })
                : throw new HttpRequestException("No server listens on the port.");
        }
    }
}
