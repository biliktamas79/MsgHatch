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

/// <summary>The windows of the stats publisher (D338): their sums, their groups, their companies, and their logs.</summary>
public sealed class TrafficStatsPublisherUnitTests : IDisposable
{
    private static readonly string _northGroup = SignalRGroups.ForTenant(North);
    private static readonly string _southGroup = SignalRGroups.ForTenant(South);
    private static readonly string _acmeOfNorth = SignalRGroups.ForCompany(North, new CompanyId("100"));
    private readonly FakeTimeProvider _time = new(TestHost.Start);
    private readonly TrafficCounter _counter = new();
    private readonly RecordingHub _hub = new();
    private readonly FakeLogger<TrafficStatsPublisher> _logger = new();
    private readonly IRecipientDirectory _directory = Substitute.For<IRecipientDirectory>();
    private readonly ServiceProvider _services;

    public TrafficStatsPublisherUnitTests()
    {
        var services = new ServiceCollection();
        services.AddKeyedScoped(KeyedService.AnyKey, (_, _) => _directory);
        _services = services.BuildServiceProvider();
        _directory.GetUsersAsync(Arg.Any<IReadOnlyList<UserId>>(), Arg.Any<CancellationToken>())
            .Returns(call => ErrorOr<IReadOnlyList<UserProfile>>.ForValue([.. call.Arg<IReadOnlyList<UserId>>().Select(ProfileOf)]));
    }

    public void Dispose() => _services.Dispose();

    [Fact]
    public async Task TickAsync_FiveSecondsOfTries_SendsOneTenantWindowWithTheirSum()
    {
        // Arrange
        var publisher = Publisher(defaultSeconds: 5);

        // Act
        await TicksAsync(publisher, seconds: 5, () => _counter.AddTry(AnOutgoingMessage(), PublishOutcome.Succeeded));

        // Assert
        var window = Assert.Single(_hub.SentTo(_northGroup));
        Assert.Equal(("north", (string?)null, Start(0), Start(5), 5), (window.Tenant, window.Company, window.WindowStartUtc, window.WindowEndUtc, window.IntervalSeconds));
        Assert.Equal([new OutgoingTraffic("A", "SignalR", "Succeeded", false, 5)], window.Outgoing);
    }

    [Fact]
    public async Task TickAsync_AnIntervalWithNoCounts_SendsAnEmptyWindow()
    {
        // Arrange
        var publisher = Publisher(defaultSeconds: 2);
        await TicksAsync(publisher, seconds: 2, () => _counter.AddProcessed(AReceivedMessage()));

        // Act
        await TicksAsync(publisher, seconds: 2, static () => { });

        // Assert
        var windows = _hub.SentTo(_northGroup);
        Assert.Equal((2, 0, 0), (windows.Count, windows[1].Received.Count, windows[1].Outgoing.Count));
    }

    [Fact]
    public async Task TickAsync_ProcessedAndFailedEvents_GivesTheReceivedRowsOfTheTenant()
    {
        // Arrange
        var publisher = Publisher(defaultSeconds: 1);
        _counter.AddProcessed(AReceivedMessage(type: "B"));
        _counter.AddProcessed(AReceivedMessage(type: "B"));
        _counter.AddFailedTry(AReceivedMessage(type: "A", flags: MessageFlags.Test));

        // Act
        await TicksAsync(publisher, seconds: 1, static () => { });

        // Assert
        Assert.Equal(
            [new ReceivedTraffic("A", true, 0, 1), new ReceivedTraffic("B", false, 2, 0)],
            Assert.Single(_hub.SentTo(_northGroup)).Received);
    }

    [Fact]
    public async Task TickAsync_TwoTenants_SendsEachTenantOnlyItsRows()
    {
        // Arrange
        var publisher = Publisher(defaultSeconds: 1);
        _counter.AddTry(AnOutgoingMessage(North, type: "A"), PublishOutcome.Succeeded);
        _counter.AddTry(AnOutgoingMessage(South, type: "B"), PublishOutcome.Succeeded);

        // Act
        await TicksAsync(publisher, seconds: 1, static () => { });

        // Assert
        Assert.Equal(["A"], TypesOf(Assert.Single(_hub.SentTo(_northGroup))));
        Assert.Equal(["B"], TypesOf(Assert.Single(_hub.SentTo(_southGroup))));
    }

    [Fact]
    public async Task TickAsync_CompanyGroup_GetsOnlyTheOutgoingRowsOfItsCompany()
    {
        // Arrange
        var publisher = Publisher(defaultSeconds: 1);
        _counter.AddProcessed(AReceivedMessage(type: "A"));
        _counter.AddTry(AnOutgoingMessage(North, DeliveryTargetKind.Company, "100", type: "A"), PublishOutcome.Succeeded);
        _counter.AddTry(AnOutgoingMessage(North, DeliveryTargetKind.User, "1", type: "B"), PublishOutcome.Succeeded);
        _counter.AddTry(AnOutgoingMessage(North, DeliveryTargetKind.Company, "200", type: "C"), PublishOutcome.Succeeded);
        _counter.AddTry(AnOutgoingMessage(North, DeliveryTargetKind.Tenant, string.Empty, type: "D"), PublishOutcome.Succeeded);
        _counter.AddTry(AnOutgoingMessage(North, DeliveryTargetKind.User, "4", type: "E"), PublishOutcome.Succeeded); // user 4 has no company
        _counter.AddTry(AnOutgoingMessage(South, DeliveryTargetKind.Company, "100", type: "F"), PublishOutcome.Succeeded);

        // Act
        await TicksAsync(publisher, seconds: 1, static () => { });

        // Assert
        var acme = Assert.Single(_hub.SentTo(_acmeOfNorth));
        Assert.Equal(("100", 0), (acme.Company, acme.Received.Count));
        Assert.Equal(["A", "B"], TypesOf(acme));
        Assert.Equal(["A", "B", "C", "D", "E"], TypesOf(Assert.Single(_hub.SentTo(_northGroup))));
    }

    [Fact]
    public async Task TickAsync_KnownCompanyWithNoTraffic_GetsAnEmptyWindow()
    {
        // Arrange
        var publisher = Publisher(defaultSeconds: 1);
        publisher.Track(TenantKey.For(North), "100");

        // Act
        await TicksAsync(publisher, seconds: 1, static () => { });

        // Assert
        Assert.Empty(Assert.Single(_hub.SentTo(_acmeOfNorth)).Outgoing);
    }

    [Fact]
    public async Task SetInterval_NorthToTwoSeconds_EndsTheNextWindowOfNorthAfterTwoSecondsAndKeepsSouth()
    {
        // Arrange
        var publisher = Publisher(defaultSeconds: 5);
        publisher.Track(TenantKey.For(North), company: null);
        publisher.Track(TenantKey.For(South), company: null);

        // Act
        publisher.SetInterval(TenantKey.For(North), 2);
        await TicksAsync(publisher, seconds: 2, static () => { });

        // Assert
        Assert.Equal([_northGroup], _hub.Groups);
        var window = _hub.SentTo(_northGroup)[0];
        Assert.Equal((2, Start(2)), (window.IntervalSeconds, window.WindowEndUtc));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(11)]
    public void SetInterval_OutsideOneToTenSeconds_ThrowsArgumentOutOfRangeException(int seconds)
    {
        // Arrange
        var publisher = Publisher(defaultSeconds: 5);

        // Act
        var exception = Record.Exception(() => publisher.SetInterval(TenantKey.For(North), seconds));

        // Assert
        Assert.IsType<ArgumentOutOfRangeException>(exception);
    }

    [Fact]
    public async Task TickAsync_ThreeWindowsWithTraffic_WritesNoLogRecord()
    {
        // Arrange
        var publisher = Publisher(defaultSeconds: 1);

        // Act
        await TicksAsync(publisher, seconds: 3, () => _counter.AddTry(AnOutgoingMessage(North, DeliveryTargetKind.User, "1"), PublishOutcome.Succeeded));

        // Assert
        Assert.Equal((6, 0), (_hub.Groups.Count, _logger.Collector.Count));
    }

    [Fact]
    public async Task TickAsync_SendThrows_LogsOneWarningAndSendsTheNextWindow()
    {
        // Arrange
        var publisher = Publisher(defaultSeconds: 1);
        publisher.Track(TenantKey.For(North), company: null);
        _hub.FailNextSendTo(_northGroup);

        // Act
        await TicksAsync(publisher, seconds: 2, static () => { });

        // Assert
        var record = Assert.Single(_logger.Collector.GetSnapshot());
        Assert.Equal((TrafficLoggerExtensions.TrafficWindowSendFailedId, LogLevel.Warning, 1), (record.Id.Id, record.Level, _hub.SentTo(_northGroup).Count));
    }

    [Fact]
    public async Task TickAsync_DirectoryGivesAnError_LogsAWarningAndKeepsTheRowOnlyInTheTenantWindow()
    {
        // Arrange
        var publisher = Publisher(defaultSeconds: 1);
        _directory.GetUsersAsync(Arg.Any<IReadOnlyList<UserId>>(), Arg.Any<CancellationToken>())
            .Returns(ErrorOr<IReadOnlyList<UserProfile>>.ForError(new Error(Errors.Unavailable, "directory")));
        _counter.AddTry(AnOutgoingMessage(North, DeliveryTargetKind.User, "1", type: "B"), PublishOutcome.Succeeded);

        // Act
        await TicksAsync(publisher, seconds: 1, static () => { });

        // Assert
        var record = Assert.Single(_logger.Collector.GetSnapshot());
        Assert.Equal((TrafficLoggerExtensions.TrafficCompanyLookupFailedId, LogLevel.Warning), (record.Id.Id, record.Level));
        Assert.Equal([_northGroup], _hub.Groups);
    }

    [Fact]
    public async Task TickAsync_TestTry_GivesARowWithTest()
    {
        // Arrange
        var publisher = Publisher(defaultSeconds: 1);
        _counter.AddTry(AnOutgoingMessage(flags: MessageFlags.Test), PublishOutcome.Suppressed);

        // Act
        await TicksAsync(publisher, seconds: 1, static () => { });

        // Assert
        Assert.Equal([new OutgoingTraffic("A", "SignalR", "Suppressed", true, 1)], Assert.Single(_hub.SentTo(_northGroup)).Outgoing);
    }

    private TrafficStatsPublisher Publisher(int defaultSeconds) =>
        new(_counter, _hub.Context, _services.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new TrafficStatsOptions { DefaultIntervalSeconds = defaultSeconds }), _time, _logger);

    /// <summary>Runs one tick for each second: first the counts of the second, then the move of the clock, then the tick.</summary>
    private async Task TicksAsync(TrafficStatsPublisher publisher, int seconds, Action countsOfASecond)
    {
        foreach (var _ in Enumerable.Range(0, seconds))
        {
            countsOfASecond();
            _time.Advance(TimeSpan.FromSeconds(1));
            await publisher.TickAsync(Ct);
        }
    }

    private static DateTime Start(int seconds) => TestHost.Start.UtcDateTime.AddSeconds(seconds);

    private static IReadOnlyList<string> TypesOf(TrafficStats stats) => [.. stats.Outgoing.Select(static row => row.MessageType)];

    private static UserProfile ProfileOf(UserId user) =>
        new(user, user.Value == "4" ? null : new CompanyId("100"), UiLanguage: "en", new Dictionary<ChannelId, string>());
}
