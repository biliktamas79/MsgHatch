using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Testing;
using MsgHatch.Channels.Email;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Routing;
using MsgHatch.Subscriptions.Api.Client.DependencyInjection;
using MsgHatch.Subscriptions.Api.Client.Tests.Unit.TestTypes;
using MsgHatch.Subscriptions.Api.Contracts;
using MsgHatch.Subscriptions.Management;
using MsgHatch.Subscriptions.Tests.Unit.TestTypes;
using MsgHatch.Subscriptions.Verification;
using static MsgHatch.Subscriptions.Tests.Unit.Contracts.SubscriptionCommandsTestRows;

namespace MsgHatch.Subscriptions.Api.Client.Tests.Unit;

/// <summary>
/// The requests of the subscription API client: the rules before a request (D234, D248), the tenant of a key, the settings
/// of a channel with no settings type (D229), the errors of a wrong prefix and of a response that the contract does not
/// allow (D233), and the log of the client host.
/// </summary>
public sealed class SubscriptionApiClientRequestsUnitTests
{
    private static readonly Dictionary<string, Func<IServiceProvider, Task<Failure?>>> _brokenRules = new()
    {
        ["a company owner with no company"] = static async services =>
            (await Commands(services).CreateAsync(Draft(SubscriptionOwner.ForCompany(default), "A", EmailChannel.Id, new EmailChannelSettings()), Ct)).Failure,
        ["an opt-out with settings"] = static async services =>
            (await Commands(services).CreateAsync(Draft(User("1"), "A", EmailChannel.Id, new EmailChannelSettings(), SubscriptionKind.OptOut), Ct)).Failure,
        ["a mandatory opt-out"] = static async services =>
            (await Commands(services).CreateAsync(Draft(SubscriptionOwner.Default, "A", EmailChannel.Id, null, SubscriptionKind.OptOut, mandatory: true), Ct)).Failure,
        ["a channel subscription with no settings"] = static async services =>
            (await Commands(services).CreateAsync(Draft(User("1"), "A", EmailChannel.Id, null), Ct)).Failure,
        ["a user subscription for the company"] = static async services =>
            (await Commands(services).CreateAsync(Draft(User("1"), "A", EmailChannel.Id, new EmailChannelSettings(), recipients: SubscriptionRecipients.Company), Ct)).Failure,
        ["a mandatory user subscription"] = static async services =>
            (await Commands(services).CreateAsync(Draft(User("1"), "A", EmailChannel.Id, new EmailChannelSettings(), mandatory: true), Ct)).Failure,
        ["101 named users"] = static async services =>
            (await Commands(services).CreateAsync(
                Draft(AcmeOwner, "D", EmailChannel.Id, new EmailChannelSettings(), recipients: NamedUsers([.. Enumerable.Range(1, 101).Select(static n => $"n{n}")])), Ct)).Failure,
        ["an update with a duplicate named user"] = static async services =>
            (await Commands(services).UpdateAsync(
                Guid.NewGuid(), 1, Draft(AcmeOwner, "D", EmailChannel.Id, new EmailChannelSettings(), recipients: NamedUsers("2", "2")), Ct)).Failure,
        ["a verification with an empty language"] = static async services =>
            (await services.GetRequiredService<IRoutingVerifier>().VerifyAsync(new RoutingVerificationRequest
            {
                TestUsers = [new UserId("1")],
                Languages = [""],
            }, Ct)).Failure,
        ["a verification with 101 test users"] = static async services =>
            (await services.GetRequiredService<IRoutingVerifier>().VerifyAsync(
                new RoutingVerificationRequest
                {
                    TestUsers = [.. Enumerable.Range(1, 101).Select(static n => new UserId($"u{n}"))],
                    Languages = ["en"],
                }, Ct)).Failure,
        ["a page limit of 501"] = static async services =>
            (await services.GetRequiredService<ISubscriptionQueries>().GetSubscriptionsAsync(new SubscriptionQuery { Limit = 501 }, Ct)).Failure,
    };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static TheoryData<string> BrokenRuleRows => [.. _brokenRules.Keys];

    public static TheoryData<string, int, string, int> ProblemRows => new()
    {
        { "a problem of the API with its type", 404, """{"status":404,"detail":"No subscription.","errorType":{"code":404,"name":"NotFound","isTransient":false}}""", 404 },
        { "a problem of the API with a type of the consumer", 409, """{"status":409,"errorType":{"code":470,"name":"QuotaExceeded","isTransient":true}}""", 470 },
        { "a 401 of the host", 401, """{"title":"Unauthorized","status":401}""", 403 },
        { "a 403 of the host", 403, """{"title":"Forbidden","status":403}""", 403 },
        { "a 408 of the host", 408, """{"title":"Request Timeout","status":408}""", 503 },
        { "a 429 of the host", 429, """{"title":"Too Many Requests","status":429}""", 429 },
        { "a 500 of the host", 500, """{"title":"Internal Server Error","status":500}""", 500 },
        { "a 502 of a proxy with an HTML body", 502, "<html>Bad gateway</html>", 503 },
        { "a 503 of the host", 503, """{"title":"Service Unavailable","status":503}""", 503 },
        { "a 504 of a proxy with a JSON body that is not an object", 504, "[]", 503 },
    };

    [Theory]
    [MemberData(nameof(BrokenRuleRows))]
    public async Task Operation_InputThatBreaksARule_GivesValidationFailedWithNoRequest(string row)
    {
        // Arrange
        var handler = new StubHandler(HttpStatusCode.OK, "{}");
        await using var provider = ClientOn(handler);
        await using var scope = provider.CreateAsyncScope();

        // Act
        var error = await _brokenRules[row](scope.ServiceProvider);

        // Assert
        Assert.Equal((row, FailureTypes.ValidationFailed, 0), (row, error?.Type, handler.Uris.Count));
    }

    [Fact]
    public async Task Service_TenantKey_SendsTheTenantIdOnlyForATenant()
    {
        // Arrange
        var handler = new StubHandler(HttpStatusCode.OK, "[]");
        await using var provider = ClientOn(handler);
        await using var scope = provider.CreateAsyncScope();

        // Act
        await scope.ServiceProvider.GetRequiredKeyedService<ISubscriptionQueries>(TenantKey.None).GetChannelsAsync(Ct);
        await scope.ServiceProvider.GetRequiredKeyedService<ISubscriptionQueries>(TenantKey.For(new TenantId("t2"))).GetSubscriptionsAsync(
            new SubscriptionQuery { Type = new MessageType("B"), Level = SubscriptionLevel.User }, Ct);

        // Assert
        Assert.Equal(
            "/subscriptions/channels, /subscriptions?messageType=B&level=User&limit=100&tenantId=t2",
            string.Join(", ", handler.Uris.Select(static uri => uri.PathAndQuery)));
    }

    [Fact]
    public async Task GetSubscriptionsAndCountSubscriptionsAsync_Query_SendTheFiltersThePageAndTheRouteOfEachCall()
    {
        // Arrange
        var handler = new StubHandler(HttpStatusCode.OK, "[]");
        await using var provider = ClientOn(handler);
        await using var scope = provider.CreateAsyncScope();
        var queries = scope.ServiceProvider.GetRequiredService<ISubscriptionQueries>();

        // Act
        await queries.GetSubscriptionsAsync(new SubscriptionQuery { Company = new CompanyId("100"), Limit = 2, After = Scenario.S6.Id }, Ct);
        await queries.CountSubscriptionsAsync(new SubscriptionQuery { Type = new MessageType("B"), Level = SubscriptionLevel.Company, Limit = 2 }, Ct);

        // Assert
        Assert.Equal(
            $"/subscriptions?companyId=100&limit=2&after={Scenario.S6.Id}, /subscriptions/counts?messageType=B&level=Company",
            string.Join(", ", handler.Uris.Select(static uri => uri.PathAndQuery)));
    }

    [Fact]
    public async Task GetSubscriptionsAndCountSubscriptionsAsync_KindChannelAndMandatory_SendThem()
    {
        // Arrange
        var handler = new StubHandler(HttpStatusCode.OK, "[]");
        await using var provider = ClientOn(handler);
        await using var scope = provider.CreateAsyncScope();
        var queries = scope.ServiceProvider.GetRequiredService<ISubscriptionQueries>();
        var query = new SubscriptionQuery { Kind = SubscriptionKind.OptOut, Channel = new ChannelId("Email"), Mandatory = false };

        // Act
        await queries.GetSubscriptionsAsync(query, Ct);
        await queries.CountSubscriptionsAsync(query, Ct);

        // Assert
        Assert.Equal(
            "/subscriptions?kind=OptOut&channel=Email&mandatory=false&limit=100, /subscriptions/counts?kind=OptOut&channel=Email&mandatory=false",
            string.Join(", ", handler.Uris.Select(static uri => uri.PathAndQuery)));
    }

    [Theory]
    [MemberData(nameof(ProblemRows))]
    public async Task GetChannelsAsync_ProblemResponse_GivesTheErrorTypeOfTheRow(string row, int status, string body, int expectedCode)
    {
        // Arrange
        var handler = new StubHandler((HttpStatusCode)status, body);
        await using var provider = ClientOn(handler);
        await using var scope = provider.CreateAsyncScope();

        // Act
        var channels = await scope.ServiceProvider.GetRequiredService<ISubscriptionQueries>().GetChannelsAsync(Ct);

        // Assert
        Assert.Equal((row, (int?)expectedCode, "/subscriptions/channels"), (row, channels.Failure?.Type.Code, Assert.Single(handler.Uris).PathAndQuery));
    }

    [Theory]
    [InlineData("[null]", "a null item")]
    [InlineData("""[{"id":"1","name":"Email","features":"None","description":null,"enabled":true}]""", "a channel id that is not a name")]
    public async Task GetChannelsAsync_ResponseThatTheContractDoesNotAllow_GivesSerializationFailed(string json, string row)
    {
        // Arrange
        await using var provider = ClientOn(new StubHandler(HttpStatusCode.OK, json));
        await using var scope = provider.CreateAsyncScope();

        // Act
        var channels = await scope.ServiceProvider.GetRequiredService<ISubscriptionQueries>().GetChannelsAsync(Ct);

        // Assert
        Assert.Equal((row, FailureTypes.SerializationFailed), (row, channels.Failure?.Type));
    }

    [Fact]
    public async Task ChannelWithNoSettingsTypeInTheClientHost_ReadAndUpdate_GiveJsonChannelSettingsAndSendTheirJsonBackWithNoChange()
    {
        // Arrange
        var time = TestHost.NewFakeTime();
        await using var host = await HttpManagementHost.StartAsync<ISubscriptionQueries>(
            ManagerHost.Services(time, withPager: true),
            (services, configureHttp) => HttpManagementHost.AddSameServices(services, ManagerHost.Services(time)).UseSubscriptionApiClient(HttpManagementHost.BaseAddress, configureHttp));
        var stored = await host.Server.GetRequiredService<ISubscriptionCommands>().CreateAsync(Draft(User("1"), "P", ManagerHost.Pager, new PagerSettings(Priority: 3)), Ct);
        var queries = host.Service(TenantKey.None);

        // Act
        var channel = (await queries.GetChannelsAsync(Ct)).Value.Single(static channel => channel.Id == ManagerHost.Pager);
        var read = await queries.GetSubscriptionAsync(stored.Value.Id, Ct);
        var updated = await host.Client.GetRequiredService<ISubscriptionCommands>().UpdateAsync(
            read.Value.Id, read.Value.Revision, Draft(User("1"), "P", ManagerHost.Pager, read.Value.Settings), Ct);

        // Assert
        var json = Assert.IsType<JsonChannelSettings>(read.Value.Settings);
        var serverRead = await host.Server.GetRequiredService<ISubscriptionQueries>().GetSubscriptionAsync(stored.Value.Id, Ct);
        Assert.Equal(
            (typeof(ChannelSettings), 3, null, 2, (ChannelSettings)new PagerSettings(Priority: 3)),
            (channel.SettingsType, json.Json.GetProperty("priority").GetInt32(), updated.Failure, serverRead.Value.Revision, serverRead.Value.Settings));
    }

    [Fact]
    public async Task Operation_PrefixThatTheHostDoesNotMap_GivesExceptionAndNotNotFound()
    {
        // Arrange
        await using var host = await HttpManagementHost.StartAsync<ISubscriptionQueries>(
            ManagerHost.Services(TestHost.NewFakeTime()),
            static (services, configureHttp) => services.AddClientHost().UseSubscriptionApiClient(
                static o => { o.BaseAddress = HttpManagementHost.BaseAddress; o.Prefix = "/wrong"; }, configureHttp));

        // Act
        var subscription = await host.Service(TenantKey.None).GetSubscriptionAsync(Scenario.S6.Id, Ct);

        // Assert
        Assert.Equal(FailureTypes.Exception, subscription.Failure?.Type);
    }

    [Fact]
    public async Task Operations_UserIdAndCompanyId_OnlyTheEventsOfTheLoggingWrapperHoldThem_D37()
    {
        // Arrange
        const string companyId = "acme-secret";
        const string userId = "user-secret";
        await using var host = await HttpManagementHost.StartAsync<ISubscriptionQueries>(ManagerHost.Services(TestHost.NewFakeTime()));
        var queries = host.Service(TenantKey.None);
        var query = new SubscriptionQuery { Company = new CompanyId(companyId), User = new UserId(userId) };

        // Act
        await queries.GetSubscriptionsAsync(query, Ct);
        await queries.GetMessageTypesAsync(new MessageTypeQuery { Company = new CompanyId(companyId) }, Ct);
        await queries.GetMessageTypesAsync(new MessageTypeQuery { User = new UserId(userId) }, Ct);
        await ((HttpManagementHost<ISubscriptionQueries>)host).Client.GetRequiredService<ISubscriptionCommands>().CreateAsync(
            Draft(SubscriptionOwner.ForUser(new UserId(userId)), "A", EmailChannel.Id, new EmailChannelSettings()), Ct);

        // Assert
        var records = ((HttpManagementHost<ISubscriptionQueries>)host).Client.LogRecords();
        FakeLogRecord[] http =
            [.. records.Where(static record => record.Category?.StartsWith("System.Net.Http.HttpClient.MsgHatch.SubscriptionApi", StringComparison.Ordinal) == true)];
        FakeLogRecord[] wrapper = [.. records.Where(static record => record.Id.Id is >= 1120 and <= 1199)];
        Assert.Equal(
            (true, false, true, true),
            (http.Length > 0, http.Any(static record => record.ContainsText(companyId) || record.ContainsText(userId)),
                wrapper.Any(static record => record.GetStructuredStateValue("CompanyId") == companyId),
                wrapper.Any(static record => record.GetStructuredStateValue("UserId") == userId)));
    }

    [Fact]
    public async Task UpdateAsync_DraftWithTheKindMinus1_GivesSerializationFailedAndSendsNoRequest()
    {
        // Arrange
        var handler = new StubHandler(HttpStatusCode.OK, "{}");
        await using var provider = ClientOn(handler);
        await using var scope = provider.CreateAsyncScope();
        var draft = Draft(User("1"), "A", EmailChannel.Id, new EmailChannelSettings(), (SubscriptionKind)(-1)); // the kind of an unknown name in a response

        // Act
        var updated = await Commands(scope.ServiceProvider).UpdateAsync(Scenario.S6.Id, 1, draft, Ct);

        // Assert
        Assert.Equal((FailureTypes.SerializationFailed, 0), (updated.Failure?.Type, handler.Uris.Count));
    }

    private static ServiceProvider ClientOn(StubHandler handler)
    {
        var services = new ServiceCollection();
        HttpManagementHost.AddSameServices(services, ManagerHost.Services(TestHost.NewFakeTime()))
            .UseSubscriptionApiClient(HttpManagementHost.BaseAddress, http => http.ConfigurePrimaryHttpMessageHandler(() => handler));
        return services.Build();
    }

    private static ISubscriptionCommands Commands(IServiceProvider services) => services.GetRequiredService<ISubscriptionCommands>();
}
