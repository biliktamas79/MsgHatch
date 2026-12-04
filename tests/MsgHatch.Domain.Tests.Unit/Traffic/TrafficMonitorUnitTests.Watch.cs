using Microsoft.Extensions.Logging;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Routing;
using MsgHatch.Domain.Tests.Unit.TestTypes;
using MsgHatch.Domain.Traffic;
using static MsgHatch.Domain.Tests.Unit.TestTypes.TrafficMessages;
using static MsgHatch.Domain.Tests.Unit.TestTypes.TrafficMonitorHost;

namespace MsgHatch.Domain.Tests.Unit.Traffic;

/// <summary>The watches of the monitor (D344): the backfill, the kept history, the catch-up, a slow reader, a cancel, and the scopes.</summary>
public sealed partial class TrafficMonitorUnitTests
{
    [Fact]
    public async Task WatchAsync_SecondWatchAfterThreeSeconds_GetsTheKeptSecondsFromTheFirstTrafficFirst()
    {
        // Arrange
        await using var host = Start();
        await using var first = host.Watch("north");
        await host.RecordTryAsync(AnOutgoingMessage(type: "A"));
        await host.AdvanceAsync(first, 3);
        await using var second = host.Watch("north");

        // Act
        var backfill = await second.NextSecondsAsync(2);

        // Assert
        Assert.Equal([SecondUtc(0), SecondUtc(1)], backfill.Select(static item => item.SecondUtc));
        Assert.Equal(["A"], backfill[0].Outgoing.Select(static row => row.MessageType));
        Assert.False(second.NextAsync().IsCompleted);
    }

    [Fact]
    public async Task WatchAsync_HistoryOf60Seconds_GivesOnlyTheLast60ClosedSeconds()
    {
        // Arrange
        await using var host = Start(configuration: new Dictionary<string, string?> { ["MsgHatch:Traffic:HistorySeconds"] = "60" });
        await using var first = host.Watch("north");
        await host.RecordTryAsync(AnOutgoingMessage());
        await host.AdvanceAsync(first, 61);
        await using var second = host.Watch("north");

        // Act
        var backfill = await second.NextSecondsAsync(60);

        // Assert
        Assert.Equal((SecondUtc(0), SecondUtc(59)), (backfill[0].SecondUtc, backfill[^1].SecondUtc));
        Assert.False(second.NextAsync().IsCompleted);
    }

    [Fact]
    public async Task RunAsync_ClockMovesTwentySecondsAtOnce_ClosesOnlyTheFourteenSecondsThatTheBucketsHold()
    {
        // Arrange
        await using var host = Start();
        await using var watch = host.Watch("north");
        await host.AdvanceAsync(watch);
        var caughtUp = watch.NextSecondsAsync(14);

        // Act
        host.Time.Advance(TimeSpan.FromSeconds(20));

        // Assert
        var seconds = await caughtUp;
        Assert.Equal((SecondUtc(6), SecondUtc(19)), (seconds[0].SecondUtc, seconds[^1].SecondUtc));
        Assert.False(watch.NextAsync().IsCompleted);
    }

    [Fact]
    public async Task RunAsync_CountBeforeTheFirstTick_ClosesItInItsOwnSecondAtTheFirstTick_B6()
    {
        // Arrange
        await using var host = Start();
        await using var watch = host.Watch("north");
        await host.RecordTryAsync(AnOutgoingMessage(type: "A"));
        var first = watch.NextSecondAsync();

        // Act
        host.Time.Advance(TimeSpan.FromSeconds(5));

        // Assert
        var second = await first;
        Assert.Equal((SecondUtc(0), "A"), (second.SecondUtc, string.Join(',', second.Outgoing.Select(static row => row.MessageType))));
    }

    [Theory]
    [InlineData("north", 62, "north")]
    [InlineData("south", 61, "north")]
    [InlineData("south", 62, "")]
    public async Task GetScopesAsync_TenantWithNoTrafficInItsKeptSeconds_KeepsItOnlyWithAWatcher_B2(string watched, int seconds, string expectedScopes)
    {
        // Arrange
        await using var host = Start(configuration: new Dictionary<string, string?> { ["MsgHatch:Traffic:HistorySeconds"] = "60" });
        await using var watch = host.Watch(watched);
        await host.RecordTryAsync(AnOutgoingMessage("north"));
        await host.AdvanceAsync(watch, seconds);

        // Act
        var scopes = await host.Queries.GetScopesAsync(Ct);

        // Assert
        Assert.Equal(expectedScopes, string.Join(',', scopes.Value.Select(static scope => scope.Tenant)));
    }

    [Theory]
    [InlineData(15, 0)]
    [InlineData(16, 1)]
    public async Task RecordTryAsync_SecondsWithNoTake_StopsTheCountsAtSixteenSecondsAndLogsOneTime_B5(int seconds, int expectedRecords)
    {
        // Arrange
        await using var host = Start(enableLogging: true, runMonitor: false);
        await host.RecordTryAsync(AnOutgoingMessage());
        host.Time.Advance(TimeSpan.FromSeconds(seconds));

        // Act
        await host.RecordTryAsync(AnOutgoingMessage());
        await host.RecordTryAsync(AnOutgoingMessage());

        // Assert
        Assert.Equal(
            Enumerable.Repeat((LogLevel.Warning, 3405), expectedRecords),
            host.Services.LogRecords().Where(static record => record.Level >= LogLevel.Information).Select(static record => (record.Level, record.Id.Id)));
    }

    [Fact]
    public async Task RecordTryAsync_MonitorThatTakesEachSecond_StillCountsAfterSixteenSeconds_B5()
    {
        // Arrange
        await using var host = Start();
        await using var watch = host.Watch("north");
        await host.AdvanceAsync(watch, 20);
        await host.RecordTryAsync(AnOutgoingMessage(type: "A"));

        // Act
        var seconds = await host.AdvanceAsync(watch, 2);

        // Assert
        Assert.Equal(["A"], seconds[1].Outgoing.Select(static row => row.MessageType));
    }

    [Fact]
    public async Task WatchAsync_ReaderSlowerThan60Seconds_DropsItsOldestSecond()
    {
        // Arrange
        await using var host = Start();
        await using var fast = host.Watch("north");
        await using var slow = host.Watch("north");
        var slowFirst = slow.NextSecondAsync();
        await host.AdvanceAsync(fast, 62);

        // Act
        var next = await slow.NextSecondAsync();

        // Assert
        Assert.Equal((SecondUtc(-1), SecondUtc(1)), ((await slowFirst).SecondUtc, next.SecondUtc));
    }

    [Fact]
    public async Task WatchAsync_Cancel_EndsTheStreamWithNoException()
    {
        // Arrange
        await using var host = Start();
        await using var watch = host.Watch("north");
        var next = watch.NextAsync();

        // Act
        await watch.CancelAsync();

        // Assert
        Assert.Null(await next);
    }

    [Theory]
    [InlineData("", null)] // a tenant id that is empty
    [InlineData("north", "")] // a company id that is empty
    public async Task WatchAsync_IdThatIsNotValid_GivesValidationFailedAsTheLastItem(string? tenant, string? company)
    {
        // Arrange
        await using var host = Start();
        await using var watch = host.Watch(tenant, company);

        // Act
        var first = await watch.NextAsync();

        // Assert
        Assert.Equal(Errors.ValidationFailed, first?.Error?.Type);
        Assert.Null(await watch.NextAsync());
    }

    [Fact]
    public async Task GetScopesAsync_TrafficOfTenantsAndCompanies_GivesThemInOrderWithNoTenantLast()
    {
        // Arrange
        await using var host = Start();
        await using var watch = host.Watch("south");
        await host.RecordTryAsync(AnOutgoingMessage("south", DeliveryTargetKind.Company, "200"));
        await host.RecordTryAsync(AnOutgoingMessage(null, DeliveryTargetKind.Company, "300"));
        await host.RecordTryAsync(AnOutgoingMessage("north", DeliveryTargetKind.Company, "100"));
        await host.RecordTryAsync(AnOutgoingMessage("north", DeliveryTargetKind.Company, "020"));
        await host.AdvanceAsync(watch, 2);

        // Act
        var scopes = await host.Queries.GetScopesAsync(Ct);

        // Assert
        Assert.Equal(
            [("north", true, "020,100"), ("south", true, "200"), ((string?)null, true, "300")],
            scopes.Value.Select(static scope => (scope.Tenant, scope.CanWatchTenant, string.Join(',', scope.Companies))));
    }

    [Fact]
    public async Task WatchAsync_TenantAndCompaniesWithNoTraffic_GetsEmptySecondsAndAddsNoScope_D385()
    {
        // Arrange
        await using var host = Start();
        await using var east = host.Watch("east", "999");
        await using var north = host.Watch("north", "777");
        await host.RecordTryAsync(AnOutgoingMessage("north", DeliveryTargetKind.Company, "100"));
        var seconds = await host.AdvanceAsync(east, 2);

        // Act
        var scopes = await host.Queries.GetScopesAsync(Ct);

        // Assert
        Assert.Equal([("east", "999", 0, 0), ("east", "999", 0, 0)], seconds.Select(static second => (second.Tenant, second.Company, second.Received.Count, second.Outgoing.Count)));
        Assert.Equal([("north", true, "100")], scopes.Value.Select(static scope => (scope.Tenant, scope.CanWatchTenant, string.Join(',', scope.Companies))));
    }

    [Fact]
    public async Task RunAsync_ThreeClosedSeconds_WritesOnlyTheInformationOfItsStart()
    {
        // Arrange
        await using var host = Start(enableLogging: true);
        await using var watch = host.Watch("north");
        await host.RecordTryAsync(AnOutgoingMessage());

        // Act
        await host.AdvanceAsync(watch, 3);

        // Assert
        Assert.Equal(
            [(LogLevel.Information, 3400)],
            host.Services.LogRecords().Where(static record => record.Level >= LogLevel.Information).Select(static record => (record.Level, record.Id.Id)));
    }
}
