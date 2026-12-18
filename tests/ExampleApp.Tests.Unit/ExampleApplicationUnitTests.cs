using ExampleApp.Channels;
using ExampleApp.Startup;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using ExampleApp.Tests.Unit.TestTypes;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using MsgHatch.Channels.Email;
using MsgHatch.Channels.Email.DependencyInjection;
using MsgHatch.Channels.SignalR;
using ExampleApp.Notices;
using MsgHatch.Channels.Broker;
using MsgHatch.Data.Sqlite.Tests.Unit.TestTypes;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;
using MsgHatch.Subscriptions;
using MsgHatch.Tests.Unit.TestTypes;
using static ExampleApp.Tests.Unit.TestTypes.ExampleHost;
using static ExampleApp.Tests.Unit.TestTypes.ExampleTokens;

namespace ExampleApp.Tests.Unit;

/// <summary>
/// The whole web app on a <c>TestServer</c>: its startup work (D157), its dispatch loops with no poll (D102), its
/// startup validation, and the sign-in with a token in the form of <c>dotnet user-jwts</c> (D158).
/// </summary>
[Collection(SequentialTelemetry.Name)]
public sealed partial class ExampleApplicationUnitTests : IDisposable
{
    /// <summary>The event id of a claim of the outbox dispatch store: the record has the count and the down reason of the claim.</summary>
    private const int _outboxClaimId = 1304;
    private readonly Dictionary<string, string?> _configuration = TestDatabases.NewSection().WithBearerSettings();

    private string? _templateCopy;

    public void Dispose()
    {
        _configuration.Delete();
        if (_templateCopy is not null)
        {
            Directory.Delete(_templateCopy, recursive: true);
        }
    }

    [Fact]
    public async Task Build_FirstStart_SendsTheEmailsOfTheSubscriptionExampleAndOfThePasswordReset()
    {
        // Arrange
        await using var example = ExampleWebApp.Build(_configuration);
        await ExampleStartup.RunAsync(example.App.Services, Ct);

        // Act
        await example.App.StartAsync(Ct);

        // Assert
        var emails = await example.App.Services.WaitForLogsAsync(ExampleLoggerExtensions.EmailSentId, count: 7);
        Assert.Equal(
            [
                "admin@acme.example | B értesítés: A new invoice is open.",
                "client1@acme.example | Notification A: Your report is ready.",
                "client1@acme.example | Notification B: A new invoice is open.",
                "client1@acme.example | Reset your password",
                "client2@acme.example | A értesítés: Your report is ready.",
                "client2@acme.example | D értesítés: A contract changed.",
                "client2@acme.example | Notification E: The weekly summary is ready.",
            ],
            emails.Select(static email => $"{email.Field("To")} | {email.Field("Subject")}").Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Build_BrokerSubscriptionForD_GivesEachBrokerMessageToTheWolverineHandlerOfTheLocalQueue()
    {
        // Arrange
        await using var example = ExampleWebApp.Build(_configuration);
        await example.App.Services.SeedScenarioAsync(TenantKey.None);
        var broker = new SubscriptionDraft
        {
            Owner = SubscriptionOwner.Default,
            Type = new MessageType("D"),
            Kind = SubscriptionKind.Channel,
            Channel = BrokerChannel.Id,
            Settings = new BrokerChannelSettings(),
        };
        await using (var scope = example.App.Services.CreateAsyncScope())
        {
            Assert.False((await ExampleProcess.CommandsOf(scope.ServiceProvider, TenantKey.None).CreateAsync(broker, Ct)).IsFailure);
        }

        await ExampleStartup.RunAsync(example.App.Services, Ct);

        // Act
        await example.App.StartAsync(Ct);

        // Assert
        var messages = await example.App.Services.WaitForLogsAsync(ExampleLoggerExtensions.BrokerMessageReceivedId, count: 2);
        Assert.Equal(
            ["D: A contract changed.", "D: A contract changed."],
            messages.Select(static message => $"{message.Field("Type")}: {message.Field("Text")}"));
    }

    [Fact]
    public async Task MeRoute_TokenOfUser1_GivesTheSubscriptionsOfUser1()
    {
        // Arrange
        await using var example = ExampleWebApp.Build(_configuration);
        await ExampleStartup.RunAsync(example.App.Services, Ct);
        await example.App.StartAsync(Ct);
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{ExampleApplication.SubscriptionsPrefix}/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", TokenOf("1"));

        // Act
        using var response = await example.App.GetTestClient().SendAsync(request, Ct);

        // Assert
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        Assert.Equal(
            (HttpStatusCode.OK, "B E"),
            (response.StatusCode, string.Join(' ', body.RootElement.GetProperty("items").EnumerateArray().Select(static s => s.GetProperty("messageType").GetString()).Order())));
    }

    [Fact]
    public async Task MeRoute_TokenWithTheClaimTenant_GivesTheSubscriptionsOfUser1OfThatTenant_D476()
    {
        // Arrange
        await using var example = ExampleWebApp.Build(_configuration);
        await ExampleStartup.RunAsync(example.App.Services, Ct);
        var north = TenantKey.For(new TenantId("north"));
        await example.App.Services.SeedScenarioAsync(north);
        var optOutOfA = new SubscriptionDraft
        {
            Owner = SubscriptionOwner.ForUser(new UserId("1")),
            Type = new MessageType("A"),
            Kind = SubscriptionKind.OptOut,
            Channel = null,
            Settings = null,
        };
        await using (var scope = example.App.Services.CreateAsyncScope())
        {
            Assert.False((await ExampleProcess.CommandsOf(scope.ServiceProvider, north).CreateAsync(optOutOfA, Ct)).IsFailure);
        }

        await example.App.StartAsync(Ct);
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{ExampleApplication.SubscriptionsPrefix}/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", TokenWithClaims("1", [], tenant: "north", company: null));

        // Act
        using var response = await example.App.GetTestClient().SendAsync(request, Ct);

        // Assert
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        Assert.Equal(
            (HttpStatusCode.OK, "A B E"),
            (response.StatusCode, string.Join(' ', body.RootElement.GetProperty("items").EnumerateArray().Select(static s => s.GetProperty("messageType").GetString()).Order())));
    }

    [Theory]
    [InlineData("/channels", ExampleApplication.DeliveryAdmin, HttpStatusCode.OK)]
    [InlineData("/outbox/7d2e4b1a-5c3f-5a9e-8b10-4f6a2d9c0e31/content", ExampleApplication.DeliveryContent, HttpStatusCode.NotFound)]
    [InlineData("/outbox/7d2e4b1a-5c3f-5a9e-8b10-4f6a2d9c0e31/content", ExampleApplication.DeliveryAdmin, HttpStatusCode.Forbidden)]
    [InlineData("/outbox/7d2e4b1a-5c3f-5a9e-8b10-4f6a2d9c0e31/attachments/0", ExampleApplication.DeliveryContent, HttpStatusCode.NotFound)]
    [InlineData("/outbox/7d2e4b1a-5c3f-5a9e-8b10-4f6a2d9c0e31/attachments/0", ExampleApplication.DeliveryAdmin, HttpStatusCode.Forbidden)]
    public async Task DeliveryRoute_RoleOfTheToken_PassesOnlyThePolicyOfItsGroup(string path, string role, HttpStatusCode expected)
    {
        // Arrange
        await using var example = ExampleWebApp.Build(_configuration);
        await example.App.StartAsync(Ct);
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{ExampleApplication.DeliveryPrefix}{path}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", TokenOf("1", role));

        // Act
        using var response = await example.App.GetTestClient().SendAsync(request, Ct);

        // Assert
        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task PauseRoute_TwoHostsOnOneFile_StopsTheEmailSendsOfThePublisherHostUntilAResume()
    {
        // Arrange
        _configuration["MsgHatch:Roles"] = nameof(MsgHatchRoles.Consumer);
        await using var example = ExampleWebApp.Build(_configuration);
        await example.App.StartAsync(Ct);
        var time = new WaitRecordingTimeProvider();
        await using var publisher = BuildPublisher(time);
        await using var worker = await RunningWorker.StartAsync(publisher, Ct);
        var poll = await time.NextWaitAsync();
        await example.App.Services.SeedScenarioAsync(TenantKey.None);
        using var client = example.App.GetTestClient();
        var token = TokenOf("1", ExampleApplication.DeliveryAdmin);
        var paused = await PostAsync(client, "/channels/Email/pause", token);
        await example.App.Services.ProcessAsync(new EventA([1], null, "a"));
        time.Advance(poll);
        var claimWhilePaused = (await publisher.WaitForLogsAsync(_outboxClaimId, count: 2))[^1];
        var waitWhilePaused = await time.NextWaitAsync();
        var resumed = await PostAsync(client, "/channels/Email/resume", token);

        // Act
        time.Advance(waitWhilePaused);

        // Assert
        var emails = await publisher.WaitForLogsAsync(ExampleLoggerExtensions.EmailSentId, count: 1);
        Assert.Equal(
            (HttpStatusCode.NoContent, HttpStatusCode.NoContent, "0", "Operator"),
            (paused, resumed, claimWhilePaused.Field("Count"), claimWhilePaused.Field("DownReason")));
        Assert.Equal(["client1@acme.example | Notification A: a"], emails.Select(static email => $"{email.Field("To")} | {email.Field("Subject")}"));
    }

    [Theory]
    [InlineData(ExampleApplication.RegistryAdmin, HttpStatusCode.OK)]
    [InlineData(ExampleApplication.DeliveryAdmin, HttpStatusCode.Forbidden)]
    public async Task RegistryRoute_RoleOfTheToken_PassesOnlyTheRegistryPolicy(string role, HttpStatusCode expected)
    {
        // Arrange
        await using var example = ExampleWebApp.Build(_configuration);
        await example.App.StartAsync(Ct);
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{ExampleApplication.RegistryPrefix}/channels");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", TokenOf("1", role));

        // Act
        using var response = await example.App.GetTestClient().SendAsync(request, Ct);

        // Assert
        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task RegistryRoute_DisabledMessageTypeA_TheConsumerStoresNoMessageOfA()
    {
        // Arrange
        _configuration["MsgHatch:Roles"] = nameof(MsgHatchRoles.Consumer);
        await using var example = ExampleWebApp.Build(_configuration);
        await example.App.StartAsync(Ct);
        await example.App.Services.SeedScenarioAsync(TenantKey.None);
        using var request = new HttpRequestMessage(HttpMethod.Put, $"{ExampleApplication.RegistryPrefix}/message-types/A")
        {
            Content = new StringContent("""{"enabled":false,"revision":0}""", System.Text.Encoding.UTF8, "application/json"),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", TokenOf("1", ExampleApplication.RegistryAdmin));
        using var saved = await example.App.GetTestClient().SendAsync(request, Ct);

        // Act
        var result = await example.App.Services.ProcessAsync(new EventA([1], null, "a"));

        // Assert
        Assert.Equal((HttpStatusCode.OK, 0, 0), (saved.StatusCode, result.Value.Stored, result.Value.Failed));
    }

    [Fact]
    public async Task MeRoute_NoToken_Gives401()
    {
        // Arrange
        await using var example = ExampleWebApp.Build(_configuration);
        await example.App.StartAsync(Ct);

        // Act
        using var response = await example.App.GetTestClient().GetAsync($"{ExampleApplication.SubscriptionsPrefix}/me", Ct);

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData(ExampleApplication.TemplateAdmin, HttpStatusCode.OK)]
    [InlineData(ExampleApplication.RegistryAdmin, HttpStatusCode.Forbidden)]
    public async Task TemplateRoute_RoleOfTheToken_PassesOnlyTheTemplatePolicy(string role, HttpStatusCode expected)
    {
        // Arrange
        await using var example = ExampleWebApp.Build(_configuration);
        await example.App.StartAsync(Ct);

        // Act
        using var response = await SendAsync(example, HttpMethod.Get, ExampleApplication.TemplatesPrefix, body: null, role);

        // Assert
        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task TemplateRoute_PutOfASubject_TheNextGetGivesTheNewTextAndTheBuildOutputKeepsItsText()
    {
        // Arrange
        _configuration["MsgHatch:FileTemplates:RootPath"] = CopyOfTheTemplates();
        await using var example = ExampleWebApp.Build(_configuration);
        await example.App.StartAsync(Ct);
        const string path = $"{ExampleApplication.TemplatesPrefix}/A/en/subject/PlainText";
        using var read = await SendAsync(example, HttpMethod.Get, path, body: null, ExampleApplication.TemplateAdmin);
        var version = JsonDocument.Parse(await read.Content.ReadAsStringAsync(Ct)).RootElement.GetProperty("version").GetString();

        // Act
        using var saved = await SendAsync(
            example, HttpMethod.Put, path, "{\"text\":\"Changed A: {{Text}}\",\"version\":\"" + version + "\"}", ExampleApplication.TemplateAdmin);
        using var changed = await SendAsync(example, HttpMethod.Get, path, body: null, ExampleApplication.TemplateAdmin);

        // Assert
        var text = JsonDocument.Parse(await changed.Content.ReadAsStringAsync(Ct)).RootElement.GetProperty("text").GetString();
        Assert.Equal(
            (HttpStatusCode.OK, "Changed A: {{Text}}", "Notification A: {{Text}}"),
            (saved.StatusCode, text, File.ReadAllText(Path.Combine(ExampleSetup.TemplateFolder, "A.en.subject.txt"))));
    }

    [Theory]
    [InlineData("A", "placeholder")]
    [InlineData("F", "liquid")]
    public async Task PartsRoute_EmailOfAMessageType_NamesTheEngineOfEachPart_D253(string messageType, string engine)
    {
        // Arrange
        await using var example = ExampleWebApp.Build(_configuration);
        await example.App.StartAsync(Ct);

        // Act
        using var response = await SendAsync(
            example, HttpMethod.Get, $"{ExampleApplication.TemplatesPrefix}/parts?messageType={messageType}", body: null, ExampleApplication.TemplateAdmin);

        // Assert
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        List<JsonElement> parts = [.. body.RootElement.EnumerateArray()];
        Assert.NotEmpty(parts);
        Assert.All(parts, part => Assert.Equal([engine], part.GetProperty("engines").EnumerateArray().Select(static name => name.GetString())));
    }

    [Fact]
    public async Task TemplateRoute_PutOfAnUnknownPlaceholder_Gives422()
    {
        // Arrange
        _configuration["MsgHatch:FileTemplates:RootPath"] = CopyOfTheTemplates();
        await using var example = ExampleWebApp.Build(_configuration);
        await example.App.StartAsync(Ct);

        // Act
        using var response = await SendAsync(
            example, HttpMethod.Put, $"{ExampleApplication.TemplatesPrefix}/A/de/subject/PlainText", """{"text":"A: {{Txet}}","version":0}""",
            ExampleApplication.TemplateAdmin);

        // Assert
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
    }

    [Theory]
    [InlineData("/health")]
    [InlineData("/health/live")]
    [InlineData("/health/ready")]
    public async Task HealthRoute_StartedAppWithNoToken_Gives200AndHealthy_D430(string path)
    {
        // Arrange
        await using var example = ExampleWebApp.Build(_configuration);
        await example.App.StartAsync(Ct);
        await AnswerEachProviderAsync(example);
        await WaitUntilTheDispatchLoopsRunAsync(example);

        // Act
        using var response = await example.App.GetTestClient().GetAsync(path, Ct);

        // Assert
        Assert.Equal((HttpStatusCode.OK, "Healthy"), (response.StatusCode, await response.Content.ReadAsStringAsync(Ct)));
    }

    [Theory]
    [InlineData("/health/live", "Healthy")]
    [InlineData("/health/ready", "Degraded")]
    public async Task HealthRoute_PausedChannel_GivesDegradedOnlyOnTheRoutesWithTheChannelCheck_D433(string path, string expected)
    {
        // Arrange
        ReadTheStoredStateInTheEmailCheck();
        await using var example = ExampleWebApp.Build(_configuration);
        await example.App.StartAsync(Ct);
        await AnswerEachProviderAsync(example);
        await WaitUntilTheDispatchLoopsRunAsync(example);
        await using (var scope = example.App.Services.CreateAsyncScope())
        {
            Assert.Null(await scope.ServiceProvider.GetRequiredKeyedService<IDeliveryCommands>(TenantKey.None).PauseChannelAsync(EmailChannel.Id, note: null, Ct));
        }

        // Act
        using var response = await example.App.GetTestClient().GetAsync(path, Ct);

        // Assert
        Assert.Equal((HttpStatusCode.OK, expected), (response.StatusCode, await response.Content.ReadAsStringAsync(Ct)));
    }

    [Theory]
    [InlineData(ExampleApplication.LiveTag, new[] { "msghatch-dispatch" })]
    [InlineData(
        ExampleApplication.ReadyTag,
        new[] { "msghatch-inbox-store", "msghatch-outbox-store", "msghatch-outbox-backlog", "msghatch-channel-Email", "msghatch-channel-SignalR", "msghatch-channel-Broker" })]
    public async Task Build_TagOfAProbe_SelectsItsChecks_D430(string tag, string[] expectedChecks)
    {
        // Arrange
        await using var example = ExampleWebApp.Build(_configuration);

        // Act
        var checks = example.App.Services.Registrations().Where(registration => registration.Tags.Contains(tag)).Select(static registration => registration.Name);

        // Assert
        Assert.Equal(expectedChecks, checks);
    }

    /// <summary>
    /// Checks each channel with <c>CheckChannelAsync</c>, so the last answer of each provider is new, and a run of a
    /// channel check starts no provider check (D437). A provider check runs in the background, so it can outlive the app
    /// and keep its database file open at the delete of the file.
    /// </summary>
    private static async Task AnswerEachProviderAsync(ExampleWebApp example)
    {
        await using var scope = example.App.Services.CreateAsyncScope();
        var commands = scope.ServiceProvider.GetRequiredKeyedService<IRegistryCommands>(TenantKey.None);
        foreach (var channel in new[] { EmailChannel.Id, SignalRChannel.Id, BrokerChannel.Id })
        {
            Assert.False((await commands.CheckChannelAsync(channel, Ct)).IsFailure);
        }
    }

    /// <summary>
    /// Waits until the dispatch check gives <c>Healthy</c>, so each dispatch loop of the worker runs. The worker creates its
    /// loops in the background after the start of the app, so a probe right after the start can come before the loops, and
    /// the dispatch check then gives its failure status (D430).
    /// </summary>
    private static async Task WaitUntilTheDispatchLoopsRunAsync(ExampleWebApp example)
    {
        var health = example.App.Services.GetRequiredService<HealthCheckService>();
        var start = TimeProvider.System.GetTimestamp();
        while ((await health.CheckHealthAsync(static registration => registration.Name == "msghatch-dispatch", Ct)).Status != HealthStatus.Healthy
            && TimeProvider.System.GetElapsedTime(start) < TestHost.HangGuard)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20), TimeProvider.System, Ct);
        }
    }

    /// <summary>
    /// Sets the <c>TrafficWindow</c> of the Email check to 0, so the check reads the stored state and not the last claim of
    /// the loop (D434). The example has no poll, so its loop claims again only after a signal.
    /// </summary>
    private void ReadTheStoredStateInTheEmailCheck() => _configuration[$"MsgHatch:ChannelCheck:{EmailChannel.Id.Name}:TrafficWindow"] = "00:00:00";

    private static async Task<HttpResponseMessage> SendAsync(ExampleWebApp example, HttpMethod method, string path, string? body, string role)
    {
        using var request = new HttpRequestMessage(method, path)
        {
            Content = body is null ? null : new StringContent(body, System.Text.Encoding.UTF8, "application/json"),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", TokenOf("1", role));
        return await example.App.GetTestClient().SendAsync(request, Ct);
    }

    /// <summary>Copies the templates of the build output into a temporary folder, so a write of a test never changes the build output.</summary>
    private string CopyOfTheTemplates()
    {
        _templateCopy = Path.Combine(Path.GetTempPath(), "msghatch-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_templateCopy);
        foreach (var file in Directory.EnumerateFiles(ExampleSetup.TemplateFolder))
        {
            File.Copy(file, Path.Combine(_templateCopy, Path.GetFileName(file)));
        }

        return _templateCopy;
    }

    private ServiceProvider BuildPublisher(WaitRecordingTimeProvider time)
    {
        var services = CreateServices(_configuration, time);
        services.AddExampleMsgHatch(static o => o.Roles = MsgHatchRoles.Publisher).UseEmailClient<LogEmailClient>();
        var publisher = services.Build();
        publisher.GetRequiredService<IStartupValidator>().Validate();
        return publisher;
    }

    private static async Task<HttpStatusCode> PostAsync(HttpClient client, string path, string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{ExampleApplication.DeliveryPrefix}{path}")
        {
            Content = new StringContent("{}", System.Text.Encoding.UTF8, "application/json"),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await client.SendAsync(request, Ct);
        return response.StatusCode;
    }
}
