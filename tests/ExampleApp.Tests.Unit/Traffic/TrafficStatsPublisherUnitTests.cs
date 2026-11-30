using ExampleApp.Tests.Unit.TestTypes;
using ExampleApp.Traffic;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using MsgHatch.Channels.SignalR;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Routing;
using MsgHatch.Domain.Tests.Unit.TestTypes;
using MsgHatch.Subscriptions;
using NSubstitute;
using static ExampleApp.Tests.Unit.TestTypes.ExampleHost;
using static ExampleApp.Tests.Unit.TestTypes.TrafficMessages;

namespace ExampleApp.Tests.Unit.Traffic;

/// <summary>
/// The closed seconds of the stats publisher (D338): their counts, their groups, their companies, the backfill, and
/// their logs. A count of the second S goes out with the tick at the start of S + 2.
/// </summary>
public sealed class TrafficStatsPublisherUnitTests : IDisposable
{
    private static readonly string _northGroup = SignalRGroups.ForTenant(North);
    private static readonly string _southGroup = SignalRGroups.ForTenant(South);
    private static readonly string _acmeOfNorth = SignalRGroups.ForCompany(North, new CompanyId("100"));
    private readonly FakeTimeProvider _time = new(TestHost.Start);
    private readonly TrafficCounter _counter;
    private readonly RecordingHub _hub = new();
    private readonly FakeLogger<TrafficStatsPublisher> _logger = new();
    private readonly IRecipientDirectory _directory = Substitute.For<IRecipientDirectory>();
    private readonly ServiceProvider _services;

    public TrafficStatsPublisherUnitTests()
    {
        _counter = new TrafficCounter(_time);
        var services = new ServiceCollection();
        services.AddKeyedScoped(KeyedService.AnyKey, (_, _) => _directory);
        _services = services.BuildServiceProvider();
        _directory.GetUsersAsync(Arg.Any<IReadOnlyList<UserId>>(), Arg.Any<CancellationToken>())
            .Returns(call => ErrorOr<IReadOnlyList<UserProfile>>.ForValue([.. call.Arg<IReadOnlyList<UserId>>().Select(ProfileOf)]));
    }

    public void Dispose() => _services.Dispose();

    [Fact]
    public async Task TickAsync_WatchedTenant_SendsEachClosedSecondWithItsOwnCounts()
    {
        // Arrange
        var publisher = Publisher();
        publisher.Watch(TenantKey.For(North), company: null);
        _counter.AddTry(AnOutgoingMessage(), PublishOutcome.Succeeded);
        _counter.AddTry(AnOutgoingMessage(), PublishOutcome.Succeeded);
        await TickAsync(publisher);
        _counter.AddTry(AnOutgoingMessage(), PublishOutcome.Succeeded);
        await TickAsync(publisher);

        // Act
        await TickAsync(publisher);

        // Assert
        Assert.Equal([(Second(-1), 0L), (Second(0), 2L), (Second(1), 1L)], TriesOf(_hub.SentTo(_northGroup)));
    }

    [Fact]
    public async Task TickAsync_NoWatcher_SendsNothing()
    {
        // Arrange
        var publisher = Publisher();
        _counter.AddTry(AnOutgoingMessage(), PublishOutcome.Succeeded);

        // Act
        await TicksAsync(publisher, 3);

        // Assert
        Assert.Empty(_hub.Groups);
    }

    [Fact]
    public async Task Watch_AfterTraffic_GivesTheKeptSecondsFromTheFirstTrafficOfTheTenantOldestFirst()
    {
        // Arrange
        var publisher = Publisher();
        _counter.AddTry(AnOutgoingMessage(), PublishOutcome.Succeeded);
        await TicksAsync(publisher, 3);

        // Act
        var history = publisher.Watch(TenantKey.For(North), company: null);

        // Assert
        Assert.Equal([(Second(0), 1L), (Second(1), 0L)], TriesOf(history));
    }

    [Fact]
    public async Task Watch_MoreSecondsThanTheHistory_GivesOnlyTheLastHistorySeconds()
    {
        // Arrange
        var publisher = Publisher(historySeconds: 60);
        _counter.AddTry(AnOutgoingMessage(), PublishOutcome.Succeeded);
        await TicksAsync(publisher, 70);

        // Act
        var history = publisher.Watch(TenantKey.For(North), company: null);

        // Assert
        Assert.Equal((60, Second(9), Second(68)), (history.Count, history[0].SecondUtc, history[^1].SecondUtc));
    }

    [Fact]
    public async Task TickAsync_TwoTenants_SendsEachTenantOnlyItsRows()
    {
        // Arrange
        var publisher = Publisher();
        publisher.Watch(TenantKey.For(North), company: null);
        publisher.Watch(TenantKey.For(South), company: null);
        _counter.AddTry(AnOutgoingMessage(North, type: "A"), PublishOutcome.Succeeded);
        _counter.AddTry(AnOutgoingMessage(South, type: "B"), PublishOutcome.Succeeded);

        // Act
        await TicksAsync(publisher, 2);

        // Assert
        Assert.Equal(["A"], TypesOf(_hub.SentTo(_northGroup)[^1]));
        Assert.Equal(["B"], TypesOf(_hub.SentTo(_southGroup)[^1]));
    }

    [Fact]
    public async Task TickAsync_WatchedCompany_GetsOnlyTheOutgoingRowsOfItsCompany()
    {
        // Arrange
        var publisher = Publisher();
        publisher.Watch(TenantKey.For(North), "100");
        publisher.Watch(TenantKey.For(North), company: null);
        _counter.AddProcessed(AReceivedMessage(type: "A"));
        _counter.AddTry(AnOutgoingMessage(North, DeliveryTargetKind.Company, "100", type: "A"), PublishOutcome.Succeeded);
        _counter.AddTry(AnOutgoingMessage(North, DeliveryTargetKind.User, "1", type: "B"), PublishOutcome.Succeeded);
        _counter.AddTry(AnOutgoingMessage(North, DeliveryTargetKind.Company, "200", type: "C"), PublishOutcome.Succeeded);
        _counter.AddTry(AnOutgoingMessage(North, DeliveryTargetKind.Tenant, string.Empty, type: "D"), PublishOutcome.Succeeded);
        _counter.AddTry(AnOutgoingMessage(North, DeliveryTargetKind.User, "4", type: "E"), PublishOutcome.Succeeded); // user 4 has no company
        _counter.AddTry(AnOutgoingMessage(South, DeliveryTargetKind.Company, "100", type: "F"), PublishOutcome.Succeeded);

        // Act
        await TicksAsync(publisher, 2);

        // Assert
        var acme = _hub.SentTo(_acmeOfNorth)[^1];
        Assert.Equal(("100", 0), (acme.Company, acme.Received.Count));
        Assert.Equal(["A", "B"], TypesOf(acme));
        Assert.Equal(["A", "B", "C", "D", "E"], TypesOf(_hub.SentTo(_northGroup)[^1]));
    }

    [Fact]
    public async Task Unwatch_LastWatcher_StopsTheSendsToTheGroup()
    {
        // Arrange
        var publisher = Publisher();
        publisher.Watch(TenantKey.For(North), company: null);
        await TickAsync(publisher);

        // Act
        publisher.Unwatch(TenantKey.For(North), company: null);
        await TicksAsync(publisher, 2);

        // Assert
        Assert.Single(_hub.SentTo(_northGroup));
    }

    [Fact]
    public async Task TickAsync_ThirtySecondsBehind_ClosesOnlyTheSecondsThatTheBucketsStillHold()
    {
        // Arrange
        var publisher = Publisher();
        publisher.Watch(TenantKey.For(North), company: null);
        await TickAsync(publisher);
        _time.Advance(TimeSpan.FromSeconds(30));

        // Act
        await publisher.TickAsync(Ct);

        // Assert
        var seconds = _hub.SentTo(_northGroup);
        Assert.Equal((1 + TrafficCounter.BucketCount - TrafficStatsPublisher.CloseDelaySeconds, Second(16), Second(29)), (seconds.Count, seconds[1].SecondUtc, seconds[^1].SecondUtc));
    }

    [Fact]
    public async Task TickAsync_ProcessedAndFailedEvents_GivesTheReceivedRowsOfTheTenant()
    {
        // Arrange
        var publisher = Publisher();
        publisher.Watch(TenantKey.For(North), company: null);
        _counter.AddProcessed(AReceivedMessage(type: "B"));
        _counter.AddProcessed(AReceivedMessage(type: "B"));
        _counter.AddFailedTry(AReceivedMessage(type: "A", flags: MessageFlags.Test));

        // Act
        await TicksAsync(publisher, 2);

        // Assert
        Assert.Equal([new ReceivedTraffic("A", true, 0, 1), new ReceivedTraffic("B", false, 2, 0)], _hub.SentTo(_northGroup)[^1].Received);
    }

    [Fact]
    public async Task TickAsync_TestTry_GivesARowWithTest()
    {
        // Arrange
        var publisher = Publisher();
        publisher.Watch(TenantKey.For(North), company: null);
        _counter.AddTry(AnOutgoingMessage(flags: MessageFlags.Test), PublishOutcome.Suppressed);

        // Act
        await TicksAsync(publisher, 2);

        // Assert
        Assert.Equal([new OutgoingTraffic("A", "SignalR", "Suppressed", true, 1)], _hub.SentTo(_northGroup)[^1].Outgoing);
    }

    [Fact]
    public async Task TickAsync_ThreeSecondsWithTraffic_WritesNoLogRecord()
    {
        // Arrange
        var publisher = Publisher();
        publisher.Watch(TenantKey.For(North), "100");
        publisher.Watch(TenantKey.For(North), company: null);

        // Act
        foreach (var _ in Enumerable.Range(0, 3))
        {
            _counter.AddTry(AnOutgoingMessage(North, DeliveryTargetKind.User, "1"), PublishOutcome.Succeeded);
            await TickAsync(publisher);
        }

        // Assert
        Assert.Equal((6, 0), (_hub.Groups.Count, _logger.Collector.Count));
    }

    [Fact]
    public async Task TickAsync_SendThrows_LogsOneWarningAndSendsTheNextSecond()
    {
        // Arrange
        var publisher = Publisher();
        publisher.Watch(TenantKey.For(North), company: null);
        _hub.FailNextSendTo(_northGroup);

        // Act
        await TicksAsync(publisher, 2);

        // Assert
        var record = Assert.Single(_logger.Collector.GetSnapshot());
        Assert.Equal((TrafficLoggerExtensions.TrafficSecondSendFailedId, LogLevel.Warning, 1), (record.Id.Id, record.Level, _hub.SentTo(_northGroup).Count));
    }

    [Fact]
    public async Task TickAsync_DirectoryGivesAnError_LogsAWarningAndKeepsTheRowOnlyInTheTenantSecond()
    {
        // Arrange
        var publisher = Publisher();
        publisher.Watch(TenantKey.For(North), company: null);
        _directory.GetUsersAsync(Arg.Any<IReadOnlyList<UserId>>(), Arg.Any<CancellationToken>())
            .Returns(ErrorOr<IReadOnlyList<UserProfile>>.ForError(new Error(Errors.Unavailable, "directory")));
        _counter.AddTry(AnOutgoingMessage(North, DeliveryTargetKind.User, "1", type: "B"), PublishOutcome.Succeeded);

        // Act
        await TicksAsync(publisher, 2);

        // Assert
        var record = Assert.Single(_logger.Collector.GetSnapshot());
        Assert.Equal((TrafficLoggerExtensions.TrafficCompanyLookupFailedId, LogLevel.Warning), (record.Id.Id, record.Level));
        Assert.Equal(["B"], TypesOf(_hub.SentTo(_northGroup)[^1]));
        Assert.Empty(publisher.KnownScopes().Single().Companies);
    }

    private TrafficStatsPublisher Publisher(int historySeconds = 600) =>
        new(_counter, _hub.Context, _services.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new TrafficStatsOptions { HistorySeconds = historySeconds }), _time, _logger);

    /// <summary>Moves the fake clock by one second, and runs the tick of the publisher.</summary>
    private async Task TickAsync(TrafficStatsPublisher publisher)
    {
        _time.Advance(TimeSpan.FromSeconds(1));
        await publisher.TickAsync(Ct);
    }

    private async Task TicksAsync(TrafficStatsPublisher publisher, int seconds)
    {
        foreach (var _ in Enumerable.Range(0, seconds))
        {
            await TickAsync(publisher);
        }
    }

    private static DateTime Second(int offset) => TestHost.Start.UtcDateTime.AddSeconds(offset);

    private static List<(DateTime Second, long Tries)> TriesOf(IEnumerable<TrafficSecond> seconds) =>
        [.. seconds.Select(static second => (second.SecondUtc, second.Outgoing.Sum(static row => row.Tries)))];

    private static IReadOnlyList<string> TypesOf(TrafficSecond second) => [.. second.Outgoing.Select(static row => row.MessageType)];

    private static UserProfile ProfileOf(UserId user) =>
        new(user, user.Value == "4" ? null : new CompanyId("100"), UiLanguage: "en", new Dictionary<ChannelId, string>());
}
