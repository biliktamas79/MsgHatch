using System.Runtime.CompilerServices;
using System.Threading.Channels;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using MsgHatch.AdminUI.Blazor.DependencyInjection;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Traffic;
using MsgHatch.Tests.Shared;
using NSubstitute;

namespace MsgHatch.AdminUI.Blazor.Tests.Unit;

/// <summary>
/// The live traffic page (D348) with a substitute of <see cref="ITrafficQueries"/> of <see cref="TenantKey.None"/>: the
/// scopes, the watch of a scope, the seconds and the errors of the watch, and the end of the watch. The page renders at
/// most one time each second, so a test that sends more than one item moves the fake clock by 1 second after the page
/// reads them.
/// </summary>
public sealed class LiveTrafficPageUnitTests : BunitContext
{
    private static readonly DateTime _start = new(2030, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    /// <summary>The upper limit of a wait for the page, so a defect fails the test and does not hang the run.</summary>
    private static readonly TimeSpan _hangGuard = TimeSpan.FromSeconds(30);
    private readonly ITrafficQueries _queries = Substitute.For<ITrafficQueries>();
    private readonly Dictionary<(string? Tenant, string? Company), Watch> _watches = [];
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2030, 1, 1, 0, 0, 0, TimeSpan.Zero));

    public LiveTrafficPageUnitTests()
    {
        var caller = AddAuthorization();
        caller.SetAuthorized("admin");
        caller.SetPolicies("MsgHatchAdmin");
        _queries.GetScopesAsync(Arg.Any<CancellationToken>()).Returns(Scopes(
            new TrafficScope { Tenant = "north", CanWatchTenant = true, Companies = ["100", "200"] }, new TrafficScope
            {
                Tenant = "south",
                CanWatchTenant = true,
                Companies = [],
            }));
        _queries.WatchAsync(Arg.Any<string?>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(call => WatchOf(call.ArgAt<string?>(0), call.ArgAt<string?>(1)).ItemsAsync(call.ArgAt<CancellationToken>(2)));
        Services.AddKeyedSingleton(TenantKey.None, _queries);
        Services.AddSingleton<TimeProvider>(_time);
        Services.AddMsgHatchAdminUI();
    }

    [Fact]
    public void Render_Scopes_WatchesTheFirstTenantAndShowsTheRowsOfItsSeconds()
    {
        // Arrange
        var cut = Render<LiveTrafficPage>();

        // Act
        WatchOf("north", null).Send(ASecond(0, received: [new ReceivedTraffic { MessageType = "A", Test = false, Processed = 2, FailedTries = 0 }], outgoing: [Tries(4)]));

        // Assert
        cut.WaitForAssertion(() => Assert.Equal(
            ("A No 2 0", "A Email No 4"),
            (string.Join('|', cut.FindAll("tr[data-received-row]").Select(CellsOf)), string.Join('|', cut.FindAll("tr[data-outgoing-row]").Select(CellsOf)))));
        _queries.Received(1).WatchAsync("north", null, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Change_Company_EndsTheWatchOfTheTenantAndWatchesTheCompanyWithNoReceivedRows()
    {
        // Arrange
        var cut = Render<LiveTrafficPage>();
        cut.WaitForAssertion(() => Assert.True(_watches.ContainsKey(("north", null))));

        // Act
        cut.Find("#msghatch-live-company").Change("100");

        // Assert
        cut.WaitForAssertion(() => Assert.True(WatchOf("north", null).Ended));
        Assert.Empty(cut.FindAll("[data-section=received]"));
        _queries.Received(1).WatchAsync("north", "100", Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Render_CompanyAdmin_WatchesItsCompanyWithNoChoiceOfAllCompanies()
    {
        // Arrange
        _queries.GetScopesAsync(Arg.Any<CancellationToken>()).Returns(Scopes(new TrafficScope
        {
            Tenant = "north",
            CanWatchTenant = false,
            Companies = ["100"],
        }));

        // Act
        var cut = Render<LiveTrafficPage>();

        // Assert
        cut.WaitForAssertion(() => Assert.Equal(["100"], cut.FindAll("#msghatch-live-company option").Select(static option => option.TextContent)));
        _queries.Received(1).WatchAsync("north", "100", Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Render_ErrorOfTheWatch_ShowsItsTextUntilTheNextSecond()
    {
        // Arrange
        var cut = Render<LiveTrafficPage>();
        WatchOf("north", null).Send(new Failure(FailureTypes.Unavailable));
        cut.WaitForAssertion(() => Assert.Equal("503", cut.Find("[data-error-code]").GetAttribute("data-error-code")));

        // Act
        WatchOf("north", null).Send(ASecond(0, outgoing: [Tries(1)]));
        AfterTheReadOf(WatchOf("north", null)).Advance(TimeSpan.FromSeconds(1));

        // Assert
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[data-error-code]")));
    }

    [Fact]
    public void Render_ErrorOfTheScopes_ShowsItsTextAndWatchesNothing()
    {
        // Arrange
        _queries.GetScopesAsync(Arg.Any<CancellationToken>()).Returns(ValueTask.FromResult(FailureOr<IReadOnlyList<TrafficScope>>.ForFailure(new Failure(FailureTypes.Rejected))));

        // Act
        var cut = Render<LiveTrafficPage>();

        // Assert
        cut.WaitForAssertion(() => Assert.Equal("403", cut.Find("[data-error-code]").GetAttribute("data-error-code")));
        _queries.DidNotReceiveWithAnyArgs().WatchAsync(default, default, Xunit.TestContext.Current.CancellationToken);
    }

    [Fact]
    public void Change_TestSwitch_ShowsTheTestPartOfTheBars()
    {
        // Arrange
        var cut = Render<LiveTrafficPage>();
        WatchOf("north", null).Send(ASecond(0, outgoing: [Tries(1), Tries(2, test: true)]));
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-bar]")));

        // Act
        cut.Find("#msghatch-live-test").Change(true);

        // Assert
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-test-bar]")));
    }

    [Fact]
    public void Change_Interval_GroupsTheSecondsIntoBarsOfTheInterval()
    {
        // Arrange
        var cut = Render<LiveTrafficPage>();
        Array.ForEach([.. Enumerable.Range(0, 10).Select(static second => ASecond(second, outgoing: [Tries(1)]))], WatchOf("north", null).Send);
        AfterTheReadOf(WatchOf("north", null)).Advance(TimeSpan.FromSeconds(1));
        cut.WaitForAssertion(() => Assert.Equal(["00:00:00 to 00:00:05 UTC (5 s)", "00:00:05 to 00:00:10 UTC (5 s)"], TimesOfTheBars(cut)));

        // Act
        cut.Find("#msghatch-live-interval").Change("1");

        // Assert
        cut.WaitForAssertion(() => Assert.Equal(10, cut.FindAll("[data-bar]").Count));
    }

    [Fact]
    public void Render_BackfillOfSixHundredSeconds_RendersTheBarsAtMostTwoTimes()
    {
        // Arrange
        var cut = Render<LiveTrafficPage>();
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("#msghatch-live-tenant option").Count));
        var countsOfOneRender = CountsOfTheRender(cut, ASecond(0, outgoing: [Tries(1)]));
        AfterTheReadOf(WatchOf("north", null)).Advance(TimeSpan.FromSeconds(1));
        var countBefore = cut.RenderCount;

        // Act
        Array.ForEach([.. Enumerable.Range(1, 599).Select(static second => ASecond(second, outgoing: [Tries(1)]))], WatchOf("north", null).Send);
        AfterTheReadOf(WatchOf("north", null)).Advance(TimeSpan.FromSeconds(1));

        // Assert
        cut.WaitForAssertion(() => Assert.Equal("00:09:55 to 00:10:00 UTC (5 s)", TimesOfTheBars(cut).Last()));
        Assert.InRange(cut.RenderCount - countBefore, countsOfOneRender, 2 * countsOfOneRender);
    }

    [Fact]
    public async Task DisposeAsync_Page_EndsTheWatch()
    {
        // Arrange
        var cut = Render<LiveTrafficPage>();
        cut.WaitForAssertion(() => Assert.True(_watches.ContainsKey(("north", null))));

        // Act
        await DisposeComponentsAsync();

        // Assert
        Assert.True(WatchOf("north", null).Ended);
    }

    [Fact]
    public void Render_NoScope_ReadsTheScopesAgainAfterFiveSeconds_I11()
    {
        // Arrange
        _queries.GetScopesAsync(Arg.Any<CancellationToken>()).Returns(Scopes(), Scopes(new TrafficScope
        {
            Tenant = "north",
            CanWatchTenant = true,
            Companies = [],
        }));
        var cut = Render<LiveTrafficPage>();
        cut.WaitForAssertion(() => _queries.Received(1).GetScopesAsync(Arg.Any<CancellationToken>()));

        // Act
        _time.Advance(TimeSpan.FromSeconds(5));

        // Assert
        cut.WaitForAssertion(() => _queries.Received(1).WatchAsync("north", null, Arg.Any<CancellationToken>()));
    }

    [Fact]
    public async Task Dispose_DuringTheReadOfTheScopes_StartsNoWatch_I2()
    {
        // Arrange
        var scopes = CallUntilTheClose.Of(
            _queries.GetScopesAsync(Arg.Any<CancellationToken>()), FailureOr<IReadOnlyList<TrafficScope>>.ForValue([new TrafficScope
            {
                Tenant = "north",
                CanWatchTenant = true,
                Companies = [],
            }]));
        var cut = Render<LiveTrafficPage>();
        cut.WaitForAssertion(() => Assert.NotNull(scopes.Token));

        // Act
        await DisposeComponentsAsync();

        // Assert
        Assert.True(scopes.Token?.IsCancellationRequested);
        _queries.DidNotReceiveWithAnyArgs().WatchAsync(default, default, Arg.Any<CancellationToken>());
    }

    private static ValueTask<FailureOr<IReadOnlyList<TrafficScope>>> Scopes(params TrafficScope[] scopes) =>
        ValueTask.FromResult(FailureOr<IReadOnlyList<TrafficScope>>.ForValue(scopes));

    private static TrafficSecond ASecond(int second, IReadOnlyList<ReceivedTraffic>? received = null, IReadOnlyList<OutgoingTraffic>? outgoing = null) =>
        new() { Tenant = "north", Company = null, SecondUtc = _start.AddSeconds(second), Received = received ?? [], Outgoing = outgoing ?? [] };

    private static OutgoingTraffic Tries(long tries, bool test = false) =>
        new()
        {
            MessageType = "A",
            Channel = "Email",
            Outcome = test ? PublishOutcome.Suppressed : PublishOutcome.Succeeded,
            Test = test,
            Tries = tries,
        };

    private static IEnumerable<string> TimesOfTheBars(IRenderedComponent<LiveTrafficPage> cut) =>
        cut.FindAll("[data-tooltip] > div:first-child").Select(static line => line.TextContent);

    private static string CellsOf(AngleSharp.Dom.IElement row) =>
        string.Join(' ', row.QuerySelectorAll("td").Select(static cell => cell.TextContent.Trim()));

    /// <summary>
    /// The increase of <c>RenderCount</c> of bUnit when the page renders one time for the first second of a watch. bUnit
    /// counts a render of the page, and also the changes of its child components.
    /// </summary>
    private int CountsOfTheRender(IRenderedComponent<LiveTrafficPage> cut, TrafficSecond first)
    {
        var countBefore = cut.RenderCount;
        WatchOf("north", null).Send(first);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-bar]")));
        return cut.RenderCount - countBefore;
    }

    /// <summary>
    /// Waits until the page showed each item that the test sent, and gives the clock to move. A wait for a render cannot
    /// see this, because the page keeps an item with no render until 1 second after its last render.
    /// </summary>
    private FakeTimeProvider AfterTheReadOf(Watch watch)
    {
        Assert.True(watch.Idle.Wait(_hangGuard, Xunit.TestContext.Current.CancellationToken));
        return _time;
    }

    private Watch WatchOf(string? tenant, string? company)
    {
        lock (_watches)
        {
            if (!_watches.TryGetValue((tenant, company), out var watch))
            {
                watch = new Watch();
                _watches.Add((tenant, company), watch);
            }

            return watch;
        }
    }

    /// <summary>The items of one watch, which a test sends, and the end of the watch at its cancel, as the contract of D344 says.</summary>
    private sealed class Watch
    {
        private readonly Channel<FailureOr<TrafficSecond>> _items = Channel.CreateUnbounded<FailureOr<TrafficSecond>>();
        private readonly Lock _gate = new();
        private TaskCompletionSource _idle = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public bool Ended { get; private set; }

        /// <summary>
        /// Completes when the page asks for the next item and no sent item is left. The page asks only after it showed the
        /// item before, so the page then showed each sent item.
        /// </summary>
        public Task Idle
        {
            get
            {
                lock (_gate)
                {
                    return _idle.Task;
                }
            }
        }

        public void Send(FailureOr<TrafficSecond> item)
        {
            lock (_gate)
            {
                if (_idle.Task.IsCompleted)
                {
                    _idle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                }

                _items.Writer.TryWrite(item);
            }
        }

        public void Send(TrafficSecond second) => Send(FailureOr<TrafficSecond>.ForValue(second));

        public void Send(Failure error) => Send(FailureOr<TrafficSecond>.ForFailure(error));

        public async IAsyncEnumerable<FailureOr<TrafficSecond>> ItemsAsync([EnumeratorCancellation] CancellationToken ct)
        {
            while (await NextOrNullAsync(ct) is { } item)
            {
                yield return item;
            }

            Ended = true;
        }

        private async Task<FailureOr<TrafficSecond>?> NextOrNullAsync(CancellationToken ct)
        {
            CompleteIdleWhenNoItemIsLeft();
            try
            {
                return await _items.Reader.ReadAsync(ct);
            }
            catch (OperationCanceledException)
            {
                return null;
            }
        }

        private void CompleteIdleWhenNoItemIsLeft()
        {
            lock (_gate)
            {
                if (_items.Reader.Count == 0)
                {
                    _idle.TrySetResult();
                }
            }
        }
    }
}
