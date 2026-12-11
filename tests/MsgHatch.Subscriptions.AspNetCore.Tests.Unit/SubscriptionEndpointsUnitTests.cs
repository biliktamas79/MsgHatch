using System.Net;
using MsgHatch.Api.Contracts;
using MsgHatch.Channels.Email;
using MsgHatch.Channels.SignalR;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Routing;
using MsgHatch.Subscriptions.AspNetCore.Tests.Unit.TestTypes;
using MsgHatch.Subscriptions.Management;
using MsgHatch.Subscriptions.Tests.Unit.TestTypes;
using NSubstitute;

namespace MsgHatch.Subscriptions.AspNetCore.Tests.Unit;

/// <summary>
/// The HTTP endpoints of the subscription management API on a <c>TestServer</c>, with a manager substitute for each tenant
/// key (section 4.17, D54). This file has the reads, the tenant selection, and the error mapping.
/// </summary>
public sealed partial class SubscriptionEndpointsUnitTests
{
    private const string _anId = "0197f0c0-0000-7000-8000-000000000001";

    private const string _storeText = @"The file C:\data\subscriptions\tenants\acme\subscriptions.json is locked.";

    private const string _validDraft = """{"level":"Default","messageType":"B","kind":"OptOut","revision":1}""";

    private static readonly SubscriptionDraft _draftOfTheValidBody = new()
    {
        Owner = SubscriptionOwner.Default,
        Type = new MessageType("B"),
        Kind = SubscriptionKind.OptOut,
        Channel = null,
        Settings = null,
    };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static TheoryData<string, string, string, string?, string> RouteRows => new()
    {
        { "channels", "GET", "/subscriptions/channels", null, nameof(ISubscriptionQueries.GetChannelsAsync) },
        { "message types", "GET", "/subscriptions/message-types", null, nameof(ISubscriptionQueries.GetMessageTypesAsync) },
        { "list", "GET", "/subscriptions", null, nameof(ISubscriptionQueries.GetSubscriptionsAsync) },
        { "counts", "GET", "/subscriptions/counts", null, nameof(ISubscriptionQueries.CountSubscriptionsAsync) },
        { "read", "GET", $"/subscriptions/{_anId}", null, nameof(ISubscriptionQueries.GetSubscriptionAsync) },
        { "create", "POST", "/subscriptions", _validDraft, nameof(ISubscriptionCommands.CreateAsync) },
        { "update", "PUT", $"/subscriptions/{_anId}", _validDraft, nameof(ISubscriptionCommands.UpdateAsync) },
        { "delete", "DELETE", $"/subscriptions/{_anId}", null, nameof(ISubscriptionCommands.DeleteAsync) },
    };

    public static TheoryData<string, string> InvalidQueryRows => new()
    {
        { "list: message type with '-'", "/subscriptions?messageType=B-1" },
        { "list: empty company id", "/subscriptions?companyId=" },
        { "list: user id with a control character", "/subscriptions?userId=%01" },
        { "list: unknown level", "/subscriptions?level=Owner" },
        { "list: level as a number", "/subscriptions?level=1" },
        { "list: level in lower case", "/subscriptions?level=user" },
        { "list: kind as a number", "/subscriptions?kind=99" },
        { "list: kind in lower case", "/subscriptions?kind=optout" },
        { "list: channel with '-'", "/subscriptions?channel=Fax-1" },
        { "list: mandatory that is not true or false", "/subscriptions?mandatory=yes" },
        { "counts: unknown kind", "/subscriptions/counts?kind=Other" },
        { "counts: empty channel", "/subscriptions/counts?channel=" },
        { "list: limit that is not a number", "/subscriptions?limit=abc" },
        { "list: negative limit", "/subscriptions?limit=-1" },
        { "list: cursor that is not a GUID", "/subscriptions?after=x" },
        { "counts: message type with '-'", "/subscriptions/counts?messageType=B-1" },
        { "counts: unknown level", "/subscriptions/counts?level=Owner" },
        { "message types: message type of only whitespace", "/subscriptions/message-types?messageType=%20" },
        { "message types: company id with a control character", "/subscriptions/message-types?companyId=%01" },
        { "message types: empty user id", "/subscriptions/message-types?userId=" },
        { "channels: empty tenant id", "/subscriptions/channels?tenantId=" },
        { "read: tenant id with a control character", $"/subscriptions/{_anId}?tenantId=%01" },
    };

    public static TheoryData<string, Failure> ServerErrorRows => new()
    {
        { "Unavailable", new Failure(FailureTypes.Unavailable, _storeText) },
        { "Exception", new Failure(FailureTypes.Exception, _storeText) },
        { "Conflict with an exception", new Failure(FailureTypes.Conflict, _storeText, new IOException(_storeText)) },
        { "SerializationFailed with no exception", new Failure(FailureTypes.SerializationFailed, _storeText) },
    };

    public static TheoryData<string, FailureType, int> ErrorRows => new()
    {
        { "ValidationFailed", FailureTypes.ValidationFailed, 400 },
        { "Rejected", FailureTypes.Rejected, 403 },
        { "NotFound", FailureTypes.NotFound, 404 },
        { "Conflict", FailureTypes.Conflict, 409 },
        { "Expired", FailureTypes.Expired, 410 },
        { "SerializationFailed", FailureTypes.SerializationFailed, 500 },
        { "TemplateInvalid", FailureTypes.TemplateInvalid, 422 },
        { "UnsupportedVersion", FailureTypes.UnsupportedVersion, 500 },
        { "RateLimited", FailureTypes.RateLimited, 429 },
        { "OperationCancelled", FailureTypes.OperationCancelled, 499 },
        { "Uninitialized", FailureTypes.Uninitialized, 500 },
        { "Exception", FailureTypes.Exception, 500 },
        { "Unavailable", FailureTypes.Unavailable, 503 },
    };

    [Fact]
    public async Task GetChannels_TwoChannels_Gives200WithEachChannelAndItsFeaturesAsOneText()
    {
        // Arrange
        await using var host = await EndpointHost.StartAsync();
        host.Manager.GetChannelsAsync(Ct)
            .ReturnsForAnyArgs(EndpointHost.Success<IReadOnlyList<ChannelDescriptor>>([EmailChannel.Descriptor, SignalRChannel.Descriptor]));

        // Act
        var response = await host.GetAsync("/subscriptions/channels");

        // Assert
        Assert.Equal(
            (HttpStatusCode.OK,
                """[{"id":"Email","name":"Email","features":"Languages, RichText","description":null,"enabled":true},{"id":"SignalR","name":"UI notification","features":"Languages, RawData, GroupDelivery","description":null,"enabled":true}]"""),
            (response.StatusCode, await response.Content.ReadAsStringAsync(Ct)));
    }

    [Fact]
    public async Task GetMessageTypes_AllFilters_GivesTheFiltersToTheManagerAnd200WithTheStates()
    {
        // Arrange
        await using var host = await EndpointHost.StartAsync();
        var query = new MessageTypeQuery { Type = new MessageType("B"), Company = Scenario.Acme, User = new UserId("1") };
        MessageTypeState[] states =
        [
            new(new MessageType("B"), [EmailChannel.Id], [Scenario.S4, Scenario.S6]),
            new(new MessageType("D"), [EmailChannel.Id, SignalRChannel.Id], []),
        ];
        host.Manager.GetMessageTypesAsync(query, Arg.Any<CancellationToken>()).Returns(EndpointHost.Success<IReadOnlyList<MessageTypeState>>(states));

        // Act
        var response = await host.GetAsync("/subscriptions/message-types?messageType=B&companyId=100&userId=1");

        // Assert
        Assert.Equal(
            (HttpStatusCode.OK,
                $$"""[{"messageType":"B","channels":["Email"],"appliedSubscriptions":[{{ExpectedJson.S4}},{{ExpectedJson.S6}}]},{"messageType":"D","channels":["Email","SignalR"],"appliedSubscriptions":[]}]"""),
            (response.StatusCode, await response.Content.ReadAsStringAsync(Ct)));
    }

    [Fact]
    public async Task GetMessageTypes_NoFilter_GivesAQueryWithNoFilter()
    {
        // Arrange
        await using var host = await EndpointHost.StartAsync();
        host.Manager.GetMessageTypesAsync(new MessageTypeQuery {  }, Arg.Any<CancellationToken>())
            .Returns(EndpointHost.Success<IReadOnlyList<MessageTypeState>>([]));

        // Act
        var response = await host.GetAsync("/subscriptions/message-types");

        // Assert
        Assert.Equal((HttpStatusCode.OK, "[]"), (response.StatusCode, await response.Content.ReadAsStringAsync(Ct)));
    }

    [Fact]
    public async Task GetSubscriptions_AllFilters_GivesTheFiltersToTheManagerAnd200WithTheSubscriptions()
    {
        // Arrange
        await using var host = await EndpointHost.StartAsync();
        var query = new SubscriptionQuery
        {
            Type = new MessageType("B"),
            Company = Scenario.Acme,
            User = new UserId("1"),
            Level = SubscriptionLevel.User,
        };
        host.Manager.GetSubscriptionsAsync(query, Arg.Any<CancellationToken>())
            .Returns(EndpointHost.Success(new SubscriptionPage([Scenario.S4, Scenario.S11], Next: null)));

        // Act
        var response = await host.GetAsync("/subscriptions?messageType=B&companyId=100&userId=1&level=User");

        // Assert
        Assert.Equal(
            (HttpStatusCode.OK, $$"""{"items":[{{ExpectedJson.S4}},{{ExpectedJson.S11}}],"next":null}"""),
            (response.StatusCode, await response.Content.ReadAsStringAsync(Ct)));
    }

    [Fact]
    public async Task GetSubscriptions_KindChannelAndMandatory_GivesThemToTheManager()
    {
        // Arrange
        await using var host = await EndpointHost.StartAsync();
        var query = new SubscriptionQuery { Kind = SubscriptionKind.Channel, Channel = new ChannelId("Email"), Mandatory = true };
        host.Manager.GetSubscriptionsAsync(query, Arg.Any<CancellationToken>())
            .Returns(EndpointHost.Success(new SubscriptionPage([], Next: null)));

        // Act
        var response = await host.GetAsync("/subscriptions?kind=Channel&channel=Email&mandatory=true");

        // Assert
        Assert.Equal((HttpStatusCode.OK, """{"items":[],"next":null}"""), (response.StatusCode, await response.Content.ReadAsStringAsync(Ct)));
    }

    [Fact]
    public async Task CountSubscriptions_KindChannelAndMandatory_GivesThemToTheManager()
    {
        // Arrange
        await using var host = await EndpointHost.StartAsync();
        var query = new SubscriptionQuery { Kind = SubscriptionKind.OptOut, Channel = new ChannelId("Email"), Mandatory = false };
        host.Manager.CountSubscriptionsAsync(query, Arg.Any<CancellationToken>())
            .Returns(EndpointHost.Success<IReadOnlyList<SubscriptionCount>>([]));

        // Act
        var response = await host.GetAsync("/subscriptions/counts?kind=OptOut&channel=Email&mandatory=false");

        // Assert
        Assert.Equal((HttpStatusCode.OK, "[]"), (response.StatusCode, await response.Content.ReadAsStringAsync(Ct)));
    }

    [Fact]
    public async Task GetSubscriptions_NoFilter_GivesAQueryWithNoFilter()
    {
        // Arrange
        await using var host = await EndpointHost.StartAsync();
        host.Manager.GetSubscriptionsAsync(new SubscriptionQuery {  }, Arg.Any<CancellationToken>())
            .Returns(EndpointHost.Success(new SubscriptionPage([], Next: null)));

        // Act
        var response = await host.GetAsync("/subscriptions");

        // Assert
        Assert.Equal((HttpStatusCode.OK, """{"items":[],"next":null}"""), (response.StatusCode, await response.Content.ReadAsStringAsync(Ct)));
    }

    [Fact]
    public async Task GetSubscriptions_LimitAndCursor_GivesThemToTheManagerAnd200WithTheCursorOfTheNextPage()
    {
        // Arrange
        await using var host = await EndpointHost.StartAsync();
        var query = new SubscriptionQuery { Limit = 1, After = Scenario.S2.Id };
        host.Manager.GetSubscriptionsAsync(query, Arg.Any<CancellationToken>())
            .Returns(EndpointHost.Success(new SubscriptionPage([Scenario.S4], Next: Scenario.S4.Id)));

        // Act
        var response = await host.GetAsync($"/subscriptions?limit=1&after={Scenario.S2.Id}");

        // Assert
        Assert.Equal(
            (HttpStatusCode.OK, $$"""{"items":[{{ExpectedJson.S4}}],"next":"{{Scenario.S4.Id}}"}"""),
            (response.StatusCode, await response.Content.ReadAsStringAsync(Ct)));
    }

    [Fact]
    public async Task CountSubscriptions_Filters_GivesTheFiltersToTheManagerAnd200WithTheCounts()
    {
        // Arrange
        await using var host = await EndpointHost.StartAsync();
        var query = new SubscriptionQuery { Type = new MessageType("B"), Company = Scenario.Acme, Level = SubscriptionLevel.Company };
        host.Manager.CountSubscriptionsAsync(query, Arg.Any<CancellationToken>())
            .Returns(EndpointHost.Success<IReadOnlyList<SubscriptionCount>>([new SubscriptionCount(new MessageType("B"), SubscriptionLevel.Company, 2)]));

        // Act
        var response = await host.GetAsync("/subscriptions/counts?messageType=B&companyId=100&level=Company");

        // Assert
        Assert.Equal(
            (HttpStatusCode.OK, """[{"messageType":"B","level":"Company","count":2}]"""),
            (response.StatusCode, await response.Content.ReadAsStringAsync(Ct)));
    }

    [Fact]
    public async Task GetSubscription_StoredId_Gives200WithTheSubscription()
    {
        // Arrange
        await using var host = await EndpointHost.StartAsync();
        host.Manager.GetSubscriptionAsync(Scenario.S11.Id, Arg.Any<CancellationToken>()).Returns(EndpointHost.Success(Scenario.S11));

        // Act
        var response = await host.GetAsync($"/subscriptions/{Scenario.S11.Id}");

        // Assert
        Assert.Equal((HttpStatusCode.OK, ExpectedJson.S11), (response.StatusCode, await response.Content.ReadAsStringAsync(Ct)));
    }

    [Fact]
    public async Task GetSubscription_SettingsOfAnUnregisteredType_Throws()
    {
        // Arrange
        await using var host = await EndpointHost.StartAsync();
        var subscription = TestSubscriptions.A(settings: new TestChannelSettings());
        host.Manager.GetSubscriptionAsync(subscription.Id, Arg.Any<CancellationToken>()).Returns(EndpointHost.Success(subscription));

        // Act
        var read = host.GetAsync($"/subscriptions/{subscription.Id}");

        // Assert
        await Assert.ThrowsAsync<InvalidOperationException>(() => read);
    }

    [Theory]
    [MemberData(nameof(InvalidQueryRows))]
    public async Task Get_InvalidQueryValue_Gives400AndCallsNoManager(string row, string path)
    {
        // Arrange
        await using var host = await EndpointHost.StartAsync();

        // Act
        var problem = await EndpointHost.ProblemOf(await host.GetAsync(path));

        // Assert
        Assert.Equal(
            (row, (400, "ValidationFailed"), 0),
            (row, problem, host.Manager.ReceivedCalls().Count() + host.T2Manager.ReceivedCalls().Count()));
    }

    [Theory]
    [MemberData(nameof(RouteRows))]
    public async Task Route_TenantId_UsesOnlyTheManagerOfThatTenant(string row, string method, string path, string? body, string call)
    {
        // Arrange
        await using var host = await EndpointHost.StartAsync(configure: EndpointHost.AllowEachTenant);

        // Act
        await host.SendAsync(new HttpMethod(method), path + "?tenantId=t2", body);

        // Assert
        Assert.Equal((row, call, 0), (row, CallsOf(host.T2Manager), host.Manager.ReceivedCalls().Count()));
    }

    [Theory]
    [MemberData(nameof(RouteRows))]
    public async Task Route_NoTenantId_UsesOnlyTheManagerOfNoTenant(string row, string method, string path, string? body, string call)
    {
        // Arrange
        await using var host = await EndpointHost.StartAsync();

        // Act
        await host.SendAsync(new HttpMethod(method), path, body);

        // Assert
        Assert.Equal((row, call, 0), (row, CallsOf(host.Manager), host.T2Manager.ReceivedCalls().Count()));
    }

    [Theory]
    [MemberData(nameof(ErrorRows))]
    public async Task GetSubscription_ManagerError_GivesItsStatusWithAProblemWithTheErrorNameAndTheMemberErrorType(string row, FailureType error, int status)
    {
        // Arrange
        await using var host = await EndpointHost.StartAsync();
        host.Manager.GetSubscriptionAsync(default, Ct).ReturnsForAnyArgs(EndpointHost.Failure<Subscription>(error));

        // Act
        var response = await host.GetAsync($"/subscriptions/{_anId}");

        // Assert
        var problem = await EndpointHost.ProblemWithErrorTypeOf(response);
        Assert.Equal((status, row, FailureTypeBody.From(error)), (problem.Status, problem.Title, problem.FailureType));
        await host.Manager.Received(1).GetSubscriptionAsync(Guid.Parse(_anId), Arg.Any<CancellationToken>());
    }

    [Theory]
    [MemberData(nameof(ServerErrorRows))]
    public async Task GetSubscription_ServerError_GivesADetailWithNoMessageOfTheErrorAndItsErrorType_D367(string row, Failure error)
    {
        // Arrange
        await using var host = await EndpointHost.StartAsync();
        host.Manager.GetSubscriptionAsync(default, Ct).ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<Subscription>.ForFailure(error)));

        // Act
        var problem = await EndpointHost.ProblemWithErrorTypeOf(await host.GetAsync($"/subscriptions/{_anId}"));

        // Assert
        Assert.Equal((row, FailureTypeBody.From(error.Type)), (row, problem.FailureType));
        Assert.DoesNotContain(_storeText, Assert.IsType<string>(problem.Detail), StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetSubscription_NotFoundWithNoException_GivesItsMessageAsTheDetail_D367()
    {
        // Arrange
        await using var host = await EndpointHost.StartAsync();
        var error = new Failure(FailureTypes.NotFound, $"The store has no subscription with the id {_anId}.");
        host.Manager.GetSubscriptionAsync(default, Ct).ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<Subscription>.ForFailure(error)));

        // Act
        var problem = await EndpointHost.ProblemWithErrorTypeOf(await host.GetAsync($"/subscriptions/{_anId}"));

        // Assert
        Assert.Equal((404, error.Message), (problem.Status, problem.Detail));
    }

    private static string CallsOf(ISubscriptionManagement manager) =>
        string.Join(", ", manager.ReceivedCalls().Select(static call => call.GetMethodInfo().Name));
}
