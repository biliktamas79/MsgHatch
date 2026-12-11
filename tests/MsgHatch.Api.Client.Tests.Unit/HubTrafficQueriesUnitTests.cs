using System.Net;
using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using MsgHatch.Api.Client.DependencyInjection;
using MsgHatch.Api.Client.Tests.Unit.TestTypes;
using MsgHatch.AspNetCore.Tests.Unit.TestTypes;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Routing;
using MsgHatch.Tests.Unit.TestTypes;
using MsgHatch.Domain.Traffic;
using NSubstitute;
using static MsgHatch.AspNetCore.Tests.Unit.TestTypes.TrafficHubHost;
using static MsgHatch.Tests.Unit.TestTypes.TrafficMessages;

namespace MsgHatch.Api.Client.Tests.Unit;

/// <summary>
/// The client of the traffic hub (D347) against the hub of <c>MsgHatch.AspNetCore</c> on a test server, with long polling
/// and the token of its access token provider: the kept seconds and the next second, the scopes of the rules, the
/// errors, and a new watch after the server stops.
/// </summary>
public sealed class HubTrafficQueriesUnitTests
{
    private static readonly long _start = TestHost.Start.ToUnixTimeSeconds();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task WatchAsync_HubWithThreeClosedSeconds_GivesTheKeptSecondsAndThenTheNextSecond()
    {
        // Arrange
        await using var server = await StartAsync();
        await server.RecordTryAsync(AnOutgoingMessage("north", DeliveryTargetKind.Company, "100", type: "A"));
        await server.AdvanceAsync("north", 3);
        await using var client = ClientOf(server.CreateHandler, TokenOf(Operator));
        await using var watch = new TrafficWatch(client.GetRequiredService<ITrafficQueries>(), "north", null);
        var backfill = await watch.NextSecondsAsync(2);

        // Act
        var live = server.AdvanceAsync("north", 1);
        var next = await watch.NextSecondAsync();
        await live;

        // Assert
        Assert.Equal([SecondOf(0), SecondOf(1), SecondOf(2)], backfill.Append(next).Select(static second => second.SecondUtc));
        Assert.Equal([new OutgoingTraffic { MessageType = "A", Channel = "Test", Outcome = PublishOutcome.Succeeded, Test = false, Tries = 1 }], backfill[0].Outgoing);
    }

    [Fact]
    public async Task GetScopesAsync_CompanyAdmin_GivesTheScopesOfTheRules()
    {
        // Arrange
        await using var server = await StartAsync();
        await server.RecordTryAsync(AnOutgoingMessage("north", DeliveryTargetKind.Company, "100"));
        await server.RecordTryAsync(AnOutgoingMessage("north", DeliveryTargetKind.Company, "200"));
        await server.AdvanceAsync("north", 2);
        await using var client = ClientOf(server.CreateHandler, TokenOf(CompanyAdmin, "north", "100"));

        // Act
        var scopes = await client.GetRequiredService<ITrafficQueries>().GetScopesAsync(Ct);

        // Assert
        Assert.Equal(
            [("north", false, "100")],
            scopes.Value.Select(static scope => (scope.Tenant, scope.CanWatchTenant, string.Join(',', scope.Companies))));
    }

    [Fact]
    public async Task WatchAsync_ScopeOutsideTheRules_GivesRejectedAsTheLastItem()
    {
        // Arrange
        await using var server = await StartAsync();
        await using var client = ClientOf(server.CreateHandler, TokenOf(TenantAdmin, "north"));
        await using var watch = new TrafficWatch(client.GetRequiredService<ITrafficQueries>(), "south", null);

        // Act
        var first = await watch.NextAsync();

        // Assert
        Assert.Equal(FailureTypes.Rejected, first?.Failure?.Type);
        Assert.Null(await watch.NextAsync());
    }

    [Fact]
    public async Task WatchAsync_IdThatIsNotValid_GivesValidationFailedWithNoConnection()
    {
        // Arrange
        var handlers = 0;
        await using var client = ClientOf(() =>
        {
            handlers++;
            return new StubHandler(HttpStatusCode.OK, "{}");
        }, TokenOf(Operator));
        await using var watch = new TrafficWatch(client.GetRequiredService<ITrafficQueries>(), "", null); // a tenant id that is empty

        // Act
        var first = await watch.NextAsync();

        // Assert
        Assert.Equal((FailureTypes.ValidationFailed, 0), (first?.Failure?.Type, handlers));
        Assert.Null(await watch.NextAsync());
    }

    [Fact]
    public async Task GetScopesAsync_NoAccessToken_GivesRejected()
    {
        // Arrange
        await using var server = await StartAsync();
        await using var client = ClientOf(server.CreateHandler, token: null);

        // Act
        var scopes = await client.GetRequiredService<ITrafficQueries>().GetScopesAsync(Ct);

        // Assert
        Assert.Equal(FailureTypes.Rejected, scopes.Failure?.Type);
    }

    [Fact]
    public async Task GetScopesAsync_ServerThatDoesNotAnswer_GivesUnavailable()
    {
        // Arrange
        await using var client = ClientOf(
            static () => new StubHandler(HttpStatusCode.OK, "{}", new HttpRequestException("refused", null, statusCode: null)), TokenOf(Operator));

        // Act
        var scopes = await client.GetRequiredService<ITrafficQueries>().GetScopesAsync(Ct);

        // Assert
        Assert.Equal(FailureTypes.Unavailable, scopes.Failure?.Type);
    }

    public static TheoryData<string, TrafficScope?[]?> ScopesThatTheContractDoesNotAllowRows => new()
    {
        { "the JSON null", null },
        { "a list with a null item", [new TrafficScope { Tenant = "north", CanWatchTenant = true, Companies = [] }, null] },
    };

    [Theory]
    [MemberData(nameof(ScopesThatTheContractDoesNotAllowRows))]
    public async Task GetScopesAsync_AnswerThatTheContractDoesNotAllow_GivesSerializationFailed_H17(string row, TrafficScope?[]? answer)
    {
        // Arrange
        await using var server = await ScopesHubHost.StartAsync(answer, Ct);
        await using var client = ClientOf(server.CreateHandler, TokenOf(Operator));

        // Act
        var scopes = await client.GetRequiredService<ITrafficQueries>().GetScopesAsync(Ct);

        // Assert
        Assert.Equal((row, FailureTypes.SerializationFailed), (row, scopes.IsFailure ? scopes.Failure.Type : null));
    }

    [Fact]
    public async Task WatchAsync_ServerStopsAndAnotherStarts_GivesUnavailableOneTimeAndThenOnlyTheNewSeconds()
    {
        // Arrange
        var first = Substitute.For<ITrafficQueries>();
        first.WatchAsync("north", null, Arg.Any<CancellationToken>()).Returns(call => SecondsThenWait([1, 2, 3], call.ArgAt<CancellationToken>(2)));
        var second = Substitute.For<ITrafficQueries>();
        second.WatchAsync("north", null, Arg.Any<CancellationToken>()).Returns(call => SecondsThenWait([2, 3, 4], call.ArgAt<CancellationToken>(2)));
        await using var firstServer = await StartAsync(queries: first);
        await using var secondServer = await StartAsync(queries: second);
        var current = firstServer;
        var clientTime = TestHost.NewFakeTime();
        await using var client = ClientOf(() => current.CreateHandler(), TokenOf(Operator), clientTime);
        await using var watch = new TrafficWatch(client.GetRequiredService<ITrafficQueries>(), "north", null);
        var before = await watch.NextSecondsAsync(3);
        current = secondServer;
        await firstServer.StopAsync();
        var outage = await watch.NextAsync();

        // Act
        var next = watch.NextSecondAsync();
        clientTime.Advance(TimeSpan.FromSeconds(1));

        // Assert
        Assert.Equal([SecondOf(1), SecondOf(2), SecondOf(3)], before.Select(static item => item.SecondUtc));
        Assert.Equal(FailureTypes.Unavailable, outage?.Failure?.Type);
        Assert.Equal(SecondOf(4), (await next).SecondUtc);
    }

    private static DateTime SecondOf(long secondsAfterStart) => DateTime.UnixEpoch.AddSeconds(_start + secondsAfterStart);

    private static ServiceProvider ClientOf(Func<HttpMessageHandler> handler, string? token, FakeTimeProvider? time = null)
    {
        var services = TestHost.CreateServices(time);
        services.AddMsgHatch(static o => o.Roles = MsgHatchRoles.None).UseTrafficApiClient(
            options =>
            {
                options.BaseAddress = new Uri("http://localhost/");
                options.AccessTokenProvider = token is null ? null : () => Task.FromResult<string?>(token);
            },
            connection =>
            {
                connection.Transports = HttpTransportType.LongPolling;
                connection.HttpMessageHandlerFactory = _ => handler();
            });
        return services.Build();
    }

    private static async IAsyncEnumerable<FailureOr<TrafficSecond>> SecondsThenWait(long[] seconds, [EnumeratorCancellation] CancellationToken ct)
    {
        foreach (var second in seconds)
        {
            yield return new TrafficSecond { Tenant = "north", Company = null, SecondUtc = SecondOf(second), Received = [], Outgoing = [] };
        }

        await Task.Delay(Timeout.InfiniteTimeSpan, TimeProvider.System, ct);
    }
}
