using System.Runtime.CompilerServices;
using System.Threading.Channels;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.AdminUI.DependencyInjection;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Traffic;
using NSubstitute;

namespace MsgHatch.AdminUI.Tests.Unit;

/// <summary>
/// The live traffic page (D348) with a substitute of <see cref="ITrafficQueries"/> of <see cref="TenantKey.None"/>: the
/// scopes, the watch of a scope, the seconds and the errors of the watch, and the end of the watch.
/// </summary>
public sealed class LiveTrafficPageUnitTests : BunitContext
{
    private static readonly DateTime _start = new(2030, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private readonly ITrafficQueries _queries = Substitute.For<ITrafficQueries>();
    private readonly Dictionary<(string? Tenant, string? Company), Watch> _watches = [];

    public LiveTrafficPageUnitTests()
    {
        _queries.GetScopesAsync(Arg.Any<CancellationToken>()).Returns(Scopes(
            new TrafficScope("north", CanWatchTenant: true, ["100", "200"]), new TrafficScope("south", CanWatchTenant: true, [])));
        _queries.WatchAsync(Arg.Any<string?>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(call => WatchOf(call.ArgAt<string?>(0), call.ArgAt<string?>(1)).ItemsAsync(call.ArgAt<CancellationToken>(2)));
        Services.AddKeyedSingleton(TenantKey.None, _queries);
        Services.AddMsgHatchAdminUI();
    }

    [Fact]
    public void Render_Scopes_WatchesTheFirstTenantAndShowsTheRowsOfItsSeconds()
    {
        // Arrange
        var cut = Render<LiveTrafficPage>();

        // Act
        WatchOf("north", null).Send(ASecond(0, received: [new ReceivedTraffic("A", Test: false, 2, 0)], outgoing: [Tries(4)]));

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
        _queries.GetScopesAsync(Arg.Any<CancellationToken>()).Returns(Scopes(new TrafficScope("north", CanWatchTenant: false, ["100"])));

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
        WatchOf("north", null).Send(new Error(Errors.Unavailable));
        cut.WaitForAssertion(() => Assert.Equal("503", cut.Find("[data-error-code]").GetAttribute("data-error-code")));

        // Act
        WatchOf("north", null).Send(ASecond(0, outgoing: [Tries(1)]));

        // Assert
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[data-error-code]")));
    }

    [Fact]
    public void Render_ErrorOfTheScopes_ShowsItsTextAndWatchesNothing()
    {
        // Arrange
        _queries.GetScopesAsync(Arg.Any<CancellationToken>()).Returns(ValueTask.FromResult(ErrorOr<IReadOnlyList<TrafficScope>>.ForError(new Error(Errors.Rejected))));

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
        cut.WaitForAssertion(() => Assert.Equal(["00:00:00 to 00:00:05 UTC (5 s)", "00:00:05 to 00:00:10 UTC (5 s)"], TimesOfTheBars(cut)));

        // Act
        cut.Find("#msghatch-live-interval").Change("1");

        // Assert
        cut.WaitForAssertion(() => Assert.Equal(10, cut.FindAll("[data-bar]").Count));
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

    private static ValueTask<ErrorOr<IReadOnlyList<TrafficScope>>> Scopes(params TrafficScope[] scopes) =>
        ValueTask.FromResult(ErrorOr<IReadOnlyList<TrafficScope>>.ForValue(scopes));

    private static TrafficSecond ASecond(int second, IReadOnlyList<ReceivedTraffic>? received = null, IReadOnlyList<OutgoingTraffic>? outgoing = null) =>
        new("north", null, _start.AddSeconds(second), received ?? [], outgoing ?? []);

    private static OutgoingTraffic Tries(long tries, bool test = false) =>
        new("A", "Email", test ? PublishOutcome.Suppressed : PublishOutcome.Succeeded, test, tries);

    private static IEnumerable<string> TimesOfTheBars(IRenderedComponent<LiveTrafficPage> cut) =>
        cut.FindAll("[data-tooltip] > div:first-child").Select(static line => line.TextContent);

    private static string CellsOf(AngleSharp.Dom.IElement row) =>
        string.Join(' ', row.QuerySelectorAll("td").Select(static cell => cell.TextContent.Trim()));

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
        private readonly Channel<ErrorOr<TrafficSecond>> _items = Channel.CreateUnbounded<ErrorOr<TrafficSecond>>();

        public bool Ended { get; private set; }

        public void Send(ErrorOr<TrafficSecond> item) => _items.Writer.TryWrite(item);

        public void Send(TrafficSecond second) => Send(ErrorOr<TrafficSecond>.ForValue(second));

        public void Send(Error error) => Send(ErrorOr<TrafficSecond>.ForError(error));

        public async IAsyncEnumerable<ErrorOr<TrafficSecond>> ItemsAsync([EnumeratorCancellation] CancellationToken ct)
        {
            while (await NextOrNullAsync(ct) is { } item)
            {
                yield return item;
            }

            Ended = true;
        }

        private async Task<ErrorOr<TrafficSecond>?> NextOrNullAsync(CancellationToken ct)
        {
            try
            {
                return await _items.Reader.ReadAsync(ct);
            }
            catch (OperationCanceledException)
            {
                return null;
            }
        }
    }
}
