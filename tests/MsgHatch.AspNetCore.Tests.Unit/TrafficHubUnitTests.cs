using System.Net;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using MsgHatch.Api.Contracts;
using MsgHatch.AspNetCore.Tests.Unit.TestTypes;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Routing;
using MsgHatch.Tests.Unit.TestTypes;
using MsgHatch.Domain.Traffic;
using NSubstitute;
using static MsgHatch.AspNetCore.Tests.Unit.TestTypes.TrafficHubHost;
using static MsgHatch.Tests.Unit.TestTypes.TrafficMessages;

namespace MsgHatch.AspNetCore.Tests.Unit;

/// <summary>
/// The traffic hub (D346) on a test server with SignalR clients: the stream of a watch with its kept seconds, the scopes
/// of the rules of the host, and the errors <c>Rejected</c> and <c>ValidationFailed</c>.
/// </summary>
public sealed class TrafficHubUnitTests
{
    private static readonly long _start = TestHost.Start.ToUnixTimeSeconds();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Watch_ThreeClosedSeconds_StreamsTheKeptSecondsAndThenTheNextSecond()
    {
        // Arrange
        await using var host = await StartAsync();
        await host.RecordTryAsync(AnOutgoingMessage("north", DeliveryTargetKind.Company, "100", type: "A"));
        await host.AdvanceAsync("north", 3);
        await using var client = await host.ConnectAsync(Operator);
        using var guard = HangGuard();
        await using var seconds = client.StreamAsync<TrafficSecondResponse>("Watch", "north", null, guard.Token).GetAsyncEnumerator(guard.Token);
        var backfill = await NextAsync(seconds, 2);

        // Act
        var live = host.AdvanceAsync("north", 1);
        var next = await NextAsync(seconds, 1);
        await live;

        // Assert
        Assert.Equal([SecondOf(0), SecondOf(1), SecondOf(2)], backfill.Concat(next).Select(static second => second.SecondUtc));
        Assert.Equal(["A"], backfill[0].Outgoing.Select(static row => row.MessageType));
    }

    [Fact]
    public async Task Watch_TenWatchesOfTheConnection_GivesRejectedForTheEleventh_D385()
    {
        // Arrange
        await using var host = await StartAsync();
        await host.RecordTryAsync(AnOutgoingMessage("north", DeliveryTargetKind.Company, "100"));
        await host.AdvanceAsync("north", 2);
        await using var client = await host.ConnectAsync(Operator);
        using var guard = HangGuard();
        await using var watches = await OpenWatches.StartAsync(client, 10, guard.Token);

        // Act
        var error = await Record.ExceptionAsync(() => NextAsync(client, "north", null));

        // Assert
        Assert.Equal(nameof(FailureTypes.Rejected), FailureTypeOf(error));
    }

    [Fact]
    public async Task Watch_OneOfTenWatchesEnds_StreamsTheNextWatch_D385()
    {
        // Arrange
        await using var host = await StartAsync();
        await host.RecordTryAsync(AnOutgoingMessage("north", DeliveryTargetKind.Company, "100"));
        await host.AdvanceAsync("north", 2);
        await using var client = await host.ConnectAsync(Operator);
        using var guard = HangGuard();
        await using var watches = await OpenWatches.StartAsync(client, 10, guard.Token);

        // Act
        await watches.EndOneAsync();
        var second = await NextWhenAPlaceIsFreeAsync(client, guard.Token);

        // Assert
        Assert.Equal(SecondOf(0), second.SecondUtc);
    }

    public static TheoryData<string, string, string?, string?, string?, string?> RejectedRows => new()
    {
        { "a company admin, another company", CompanyAdmin, "north", "100", "north", "200" },
        { "a company admin, its company id in another tenant", CompanyAdmin, "north", "100", "south", "100" },
        { "a company admin, its whole tenant", CompanyAdmin, "north", "100", "north", null },
        { "a tenant admin, another tenant", TenantAdmin, "north", null, "south", null },
        { "a tenant admin, the traffic with no tenant", TenantAdmin, "north", null, null, null },
    };

    [Theory]
    [MemberData(nameof(RejectedRows))]
    public async Task Watch_ScopeOutsideTheRules_GivesRejected(
        string row, string role, string? callerTenant, string? callerCompany, string? tenant, string? company)
    {
        // Arrange
        await using var host = await StartAsync();
        await using var client = await host.ConnectAsync(role, callerTenant, callerCompany);

        // Act
        var error = await Record.ExceptionAsync(() => NextAsync(client, tenant, company));

        // Assert
        Assert.Equal((row, nameof(FailureTypes.Rejected)), (row, FailureTypeOf(error)));
    }

    [Fact]
    public async Task Watch_NoCanWatch_GivesRejectedForTheOperator()
    {
        // Arrange
        await using var host = await StartAsync(configure: static _ => { });
        await using var client = await host.ConnectAsync(Operator);

        // Act
        var error = await Record.ExceptionAsync(() => NextAsync(client, "north", null));

        // Assert
        Assert.Equal(nameof(FailureTypes.Rejected), FailureTypeOf(error));
    }

    [Theory]
    [InlineData("", null)] // a tenant id that is empty
    [InlineData("north", "")] // a company id that is empty
    public async Task Watch_IdThatIsNotValid_GivesValidationFailedBeforeTheRules(string? tenant, string? company)
    {
        // Arrange
        await using var host = await StartAsync();
        await using var client = await host.ConnectAsync(CompanyAdmin, "north", "100");

        // Act
        var error = await Record.ExceptionAsync(() => NextAsync(client, tenant, company));

        // Assert
        Assert.Equal(nameof(FailureTypes.ValidationFailed), FailureTypeOf(error));
    }

    [Fact]
    public async Task Watch_ErrorThatIsNotTransient_EndsTheStreamWithItsType()
    {
        // Arrange
        var queries = Substitute.For<ITrafficQueries>();
        queries.WatchAsync("north", null, Arg.Any<CancellationToken>()).Returns(ItemsOf(new Failure(FailureTypes.SerializationFailed), null, Ct));
        await using var host = await StartAsync(queries: queries);
        await using var client = await host.ConnectAsync(Operator);

        // Act
        var error = await Record.ExceptionAsync(() => NextAsync(client, "north", null));

        // Assert
        Assert.Equal(nameof(FailureTypes.SerializationFailed), FailureTypeOf(error));
    }

    [Fact]
    public async Task Watch_TransientError_SkipsItAndStreamsTheNextSecond()
    {
        // Arrange
        var second = new TrafficSecond { Tenant = "north", Company = null, SecondUtc = TestHost.Start.UtcDateTime, Received = [], Outgoing = [] };
        var queries = Substitute.For<ITrafficQueries>();
        queries.WatchAsync("north", null, Arg.Any<CancellationToken>()).Returns(ItemsOf(new Failure(FailureTypes.Unavailable), second, Ct));
        await using var host = await StartAsync(queries: queries);
        await using var client = await host.ConnectAsync(Operator);

        // Act
        var first = await NextAsync(client, "north", null);

        // Assert
        Assert.Equal(second.SecondUtc, first.SecondUtc);
    }

    public static TheoryData<string, string, string?, string?, string> ScopeRows => new()
    {
        { "the operator", Operator, null, null, "north:True:100,200|south:True:100" },
        { "a tenant admin", TenantAdmin, "north", null, "north:True:100,200" },
        { "a company admin", CompanyAdmin, "north", "100", "north:False:100" },
    };

    [Theory]
    [MemberData(nameof(ScopeRows))]
    public async Task GetScopes_Caller_GivesTheScopesOfTheRules(string row, string role, string? tenant, string? company, string expected)
    {
        // Arrange
        await using var host = await StartAsync();
        await host.RecordTryAsync(AnOutgoingMessage("north", DeliveryTargetKind.Company, "100"));
        await host.RecordTryAsync(AnOutgoingMessage("north", DeliveryTargetKind.Company, "200"));
        await host.RecordTryAsync(AnOutgoingMessage("south", DeliveryTargetKind.Company, "100"));
        await host.AdvanceAsync("north", 2);
        await using var client = await host.ConnectAsync(role, tenant, company);

        // Act
        var scopes = await client.InvokeAsync<IReadOnlyList<TrafficScopeResponse>>("GetScopes", Ct);

        // Assert
        Assert.Equal(
            (row, expected),
            (row, string.Join('|', scopes.Select(static scope => $"{scope.Tenant}:{scope.CanWatchTenant}:{string.Join(',', scope.Companies)}"))));
    }

    [Fact]
    public async Task GetScopes_NoCanWatch_GivesNoScope()
    {
        // Arrange
        await using var host = await StartAsync(configure: static _ => { });
        await host.RecordTryAsync(AnOutgoingMessage("north", DeliveryTargetKind.Company, "100"));
        await host.AdvanceAsync("north", 2);
        await using var client = await host.ConnectAsync(Operator);

        // Act
        var scopes = await client.InvokeAsync<IReadOnlyList<TrafficScopeResponse>>("GetScopes", Ct);

        // Assert
        Assert.Empty(scopes);
    }

    [Fact]
    public async Task GetScopes_OnlyTheJsonOfTheHub_GivesTheScopesOfTheRules_D399()
    {
        // Arrange
        await using var host = await StartAsync(onlyTheJsonOfTheHub: true);
        await host.RecordTryAsync(AnOutgoingMessage("north", DeliveryTargetKind.Company, "100"));
        await host.RecordTryAsync(AnOutgoingMessage("south", DeliveryTargetKind.Company, "200"));
        await host.AdvanceAsync("north", 2);
        await using var client = await host.ConnectAsync(Operator);

        // Act
        var scopes = await client.InvokeAsync<IReadOnlyList<TrafficScopeResponse>>("GetScopes", Ct);

        // Assert
        Assert.Equal(
            "north:True:100|south:True:200",
            string.Join('|', scopes.Select(static scope => $"{scope.Tenant}:{scope.CanWatchTenant}:{string.Join(',', scope.Companies)}")));
    }

    [Fact]
    public async Task GetScopes_OnlyTheJsonOfTheHubAndNoCanWatch_GivesNoScope_D399()
    {
        // Arrange
        await using var host = await StartAsync(configure: static _ => { }, onlyTheJsonOfTheHub: true);
        await host.RecordTryAsync(AnOutgoingMessage("north", DeliveryTargetKind.Company, "100"));
        await host.AdvanceAsync("north", 2);
        await using var client = await host.ConnectAsync(Operator);

        // Act
        var scopes = await client.InvokeAsync<IReadOnlyList<TrafficScopeResponse>>("GetScopes", Ct);

        // Assert
        Assert.Empty(scopes);
    }

    [Fact]
    public async Task Watch_OnlyTheJsonOfTheHub_StreamsTheKeptSeconds_D399()
    {
        // Arrange
        await using var host = await StartAsync(onlyTheJsonOfTheHub: true);
        await host.RecordTryAsync(AnOutgoingMessage("north", DeliveryTargetKind.Company, "100", type: "A"));
        await host.AdvanceAsync("north", 2);
        await using var client = await host.ConnectAsync(Operator);

        // Act
        var second = await NextAsync(client, "north", null);

        // Assert
        Assert.Equal((SecondOf(0), "A"), (second.SecondUtc, string.Join(',', second.Outgoing.Select(static row => row.MessageType))));
    }

    [Theory]
    [InlineData("the JSON of the hub, as before", true)]
    [InlineData("the default JSON of SignalR", false)]
    public async Task Watch_ClosedSecond_StreamsTheLiteralJsonOfTheSecond(string row, bool onlyTheJsonOfTheHub)
    {
        // Arrange
        await using var host = await StartAsync(onlyTheJsonOfTheHub: onlyTheJsonOfTheHub);
        await host.RecordTryAsync(AnOutgoingMessage("north", DeliveryTargetKind.Company, "100", type: "A"));
        await host.AdvanceAsync("north", 2);
        await using var client = await host.ConnectAsync(Operator, withTheJsonOfTheClient: false);
        using var guard = HangGuard();
        await using var seconds = client.StreamAsync<JsonElement>("Watch", "north", null, guard.Token).GetAsyncEnumerator(guard.Token);

        // Act
        var read = await seconds.MoveNextAsync();

        // Assert
        Assert.Equal(
            (row, true, """{"tenant":"north","company":null,"secondUtc":"2030-01-01T00:00:00Z","received":[],"outgoing":[{"messageType":"A","channel":"Test","outcome":"Succeeded","test":false,"tries":1}]}"""),
            (row, read, seconds.Current.GetRawText()));
    }

    [Fact]
    public async Task Connect_NoSignedInCaller_Gives401()
    {
        // Arrange
        await using var host = await StartAsync();

        // Act
        var error = await Record.ExceptionAsync(() => host.ConnectAsync(role: null));

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, Assert.IsType<HttpRequestException>(error).StatusCode);
    }

    private static StreamGuard HangGuard() => new();

    private static DateTime SecondOf(long secondsAfterStart) => DateTime.UnixEpoch.AddSeconds(_start + secondsAfterStart);

    private static async Task<TrafficSecondResponse> NextAsync(HubConnection client, string? tenant, string? company)
    {
        using var guard = HangGuard();
        await using var seconds = client.StreamAsync<TrafficSecondResponse>("Watch", tenant, company, guard.Token).GetAsyncEnumerator(guard.Token);
        return (await NextAsync(seconds, 1))[0];
    }

    private static async Task<List<TrafficSecondResponse>> NextAsync(IAsyncEnumerator<TrafficSecondResponse> seconds, int count)
    {
        List<TrafficSecondResponse> read = [];
        while (read.Count < count && await seconds.MoveNextAsync())
        {
            read.Add(seconds.Current);
        }

        return read;
    }

    /// <summary>
    /// The first second of a watch of <c>north</c>, after the server ends a watch of the connection. The server ends a watch
    /// after the client cancels it, and can read the next watch first, so a watch that gives <c>Rejected</c> runs again.
    /// </summary>
    private static async Task<TrafficSecondResponse> NextWhenAPlaceIsFreeAsync(HubConnection client, CancellationToken ct)
    {
        while (true)
        {
            try
            {
                return await NextAsync(client, "north", null);
            }
            catch (HubException exception) when (FailureTypeOf(exception) == nameof(FailureTypes.Rejected))
            {
                await Task.Delay(TimeSpan.FromMilliseconds(20), TimeProvider.System, ct);
            }
        }
    }

    private static async IAsyncEnumerable<FailureOr<TrafficSecond>> ItemsOf(Failure error, TrafficSecond? second, [EnumeratorCancellation] CancellationToken ct)
    {
        await Task.Yield();
        yield return error;
        if (second is not null)
        {
            yield return second;
        }
    }

    /// <summary>Watches of <c>north</c> on one connection, each after its first second, so the server counts each one.</summary>
    private sealed class OpenWatches : IAsyncDisposable
    {
        private readonly List<(CancellationTokenSource End, IAsyncEnumerator<TrafficSecondResponse> Seconds)> _watches = [];

        public static async Task<OpenWatches> StartAsync(HubConnection client, int count, CancellationToken ct)
        {
            var watches = new OpenWatches();
            for (var index = 0; index < count; index++)
            {
                var end = CancellationTokenSource.CreateLinkedTokenSource(ct);
                var seconds = client.StreamAsync<TrafficSecondResponse>("Watch", "north", null, end.Token).GetAsyncEnumerator(end.Token);
                watches._watches.Add((end, seconds));
                await NextAsync(seconds, 1);
            }

            return watches;
        }

        /// <summary>Cancels the last watch, so the client tells the server to end it.</summary>
        public async Task EndOneAsync()
        {
            var (end, seconds) = _watches[^1];
            _watches.RemoveAt(_watches.Count - 1);
            await end.CancelAsync();
            await EndAsync(end, seconds);
        }

        public async ValueTask DisposeAsync()
        {
            foreach (var (end, seconds) in _watches)
            {
                await end.CancelAsync();
                await EndAsync(end, seconds);
            }
        }

        private static async Task EndAsync(CancellationTokenSource end, IAsyncEnumerator<TrafficSecondResponse> seconds)
        {
            await seconds.DisposeAsync();
            end.Dispose();
        }
    }

    /// <summary>A token that the test runner or the hang guard of the tests cancels, so a stream with no second ends the test.</summary>
    private sealed class StreamGuard : IDisposable
    {
        private readonly CancellationTokenSource _hang = new(TestHost.HangGuard, TimeProvider.System);
        private readonly CancellationTokenSource _linked;

        public StreamGuard() => _linked = CancellationTokenSource.CreateLinkedTokenSource(Ct, _hang.Token);

        public CancellationToken Token => _linked.Token;

        public void Dispose()
        {
            _linked.Dispose();
            _hang.Dispose();
        }
    }
}
