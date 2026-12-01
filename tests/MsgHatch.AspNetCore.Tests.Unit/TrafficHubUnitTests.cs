using System.Net;
using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.SignalR.Client;
using MsgHatch.AspNetCore.Tests.Unit.TestTypes;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Routing;
using MsgHatch.Domain.Tests.Unit.TestTypes;
using MsgHatch.Domain.Traffic;
using NSubstitute;
using static MsgHatch.AspNetCore.Tests.Unit.TestTypes.TrafficHubHost;
using static MsgHatch.Domain.Tests.Unit.TestTypes.TrafficMessages;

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
        await using var seconds = client.StreamAsync<TrafficSecond>("Watch", "north", null, guard.Token).GetAsyncEnumerator(guard.Token);
        var backfill = await NextAsync(seconds, 3);

        // Act
        var live = host.AdvanceAsync("north", 1);
        var next = await NextAsync(seconds, 1);
        await live;

        // Assert
        Assert.Equal(
            [SecondOf(-1), SecondOf(0), SecondOf(1), SecondOf(2)],
            backfill.Concat(next).Select(static second => second.SecondUtc));
        Assert.Equal(["A"], backfill[1].Outgoing.Select(static row => row.MessageType));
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
        Assert.Equal((row, nameof(Errors.Rejected)), (row, ErrorTypeOf(error)));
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
        Assert.Equal(nameof(Errors.Rejected), ErrorTypeOf(error));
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
        Assert.Equal(nameof(Errors.ValidationFailed), ErrorTypeOf(error));
    }

    [Fact]
    public async Task Watch_ErrorThatIsNotTransient_EndsTheStreamWithItsType()
    {
        // Arrange
        var queries = Substitute.For<ITrafficQueries>();
        queries.WatchAsync("north", null, Arg.Any<CancellationToken>()).Returns(ItemsOf(new Error(Errors.SerializationFailed), null, Ct));
        await using var host = await StartAsync(queries: queries);
        await using var client = await host.ConnectAsync(Operator);

        // Act
        var error = await Record.ExceptionAsync(() => NextAsync(client, "north", null));

        // Assert
        Assert.Equal(nameof(Errors.SerializationFailed), ErrorTypeOf(error));
    }

    [Fact]
    public async Task Watch_TransientError_SkipsItAndStreamsTheNextSecond()
    {
        // Arrange
        var second = new TrafficSecond("north", null, TestHost.Start.UtcDateTime, [], []);
        var queries = Substitute.For<ITrafficQueries>();
        queries.WatchAsync("north", null, Arg.Any<CancellationToken>()).Returns(ItemsOf(new Error(Errors.Unavailable), second, Ct));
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
        var scopes = await client.InvokeAsync<IReadOnlyList<TrafficScope>>("GetScopes", Ct);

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
        var scopes = await client.InvokeAsync<IReadOnlyList<TrafficScope>>("GetScopes", Ct);

        // Assert
        Assert.Empty(scopes);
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

    private static async Task<TrafficSecond> NextAsync(HubConnection client, string? tenant, string? company)
    {
        using var guard = HangGuard();
        await using var seconds = client.StreamAsync<TrafficSecond>("Watch", tenant, company, guard.Token).GetAsyncEnumerator(guard.Token);
        return (await NextAsync(seconds, 1))[0];
    }

    private static async Task<List<TrafficSecond>> NextAsync(IAsyncEnumerator<TrafficSecond> seconds, int count)
    {
        List<TrafficSecond> read = [];
        while (read.Count < count && await seconds.MoveNextAsync())
        {
            read.Add(seconds.Current);
        }

        return read;
    }

    private static async IAsyncEnumerable<ErrorOr<TrafficSecond>> ItemsOf(Error error, TrafficSecond? second, [EnumeratorCancellation] CancellationToken ct)
    {
        await Task.Yield();
        yield return error;
        if (second is not null)
        {
            yield return second;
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
