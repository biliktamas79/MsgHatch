using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Routing;
using MsgHatch.Subscriptions.Management;
using MsgHatch.Subscriptions.Tests.Unit.TestTypes;

namespace MsgHatch.Subscriptions.Tests.Unit.Contracts;

/// <summary>
/// The use cases of <see cref="ISubscriptionQueries"/> with the examples M1 to M9 and M28 to M31 of <c>docs/subscription-domain.md</c>,
/// on the in-memory store with the shared scenario and a directory substitute (section 4.17, D231). Each implementation
/// gets them with one subclass that only builds it.
/// </summary>
/// <typeparam name="T">The implementation.</typeparam>
public abstract class SubscriptionQueriesTestsBase<T> : IAsyncLifetime
    where T : class, ISubscriptionQueries
{
    private IManagementTestHost<T> _host = null!;

    protected FakeTimeProvider Time { get; } = TestHost.NewFakeTime();

    protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    protected T Queries => _host.Service(TenantKey.None);

    public async ValueTask InitializeAsync()
    {
        _host = await StartAsync(ManagerHost.Services(Time));
        await _host.Server.SeedScenarioAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await _host.DisposeAsync();
        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task GetChannelsAsync_RegisteredChannels_GivesEachChannelWithItsFeatures_M1()
    {
        // Arrange
        var queries = Queries;

        // Act
        var channels = await queries.GetChannelsAsync(Ct);

        // Assert
        Assert.Equal(
            [
                ("Email", ChannelFeatures.Languages | ChannelFeatures.RichText),
                ("SignalR", ChannelFeatures.Languages | ChannelFeatures.RawData | ChannelFeatures.GroupDelivery),
                ("Broker", ChannelFeatures.RawData | ChannelFeatures.GroupDelivery),
            ],
            channels.Value.Select(static channel => (channel.Id.Name, channel.Features)));
    }

    [Theory]
    [MemberData(nameof(SubscriptionQueriesTestRows.MessageTypeRows), MemberType = typeof(SubscriptionQueriesTestRows))]
    public async Task GetMessageTypesAsync_Filters_GivesTheAppliedSubscriptionsWithTheirLevels(
        string example, string? type, string? company, string? user, string expected)
    {
        // Arrange
        var query = new MessageTypeQuery
        {
            Type = type is null ? null : new MessageType(type),
            Company = company is null ? null : new CompanyId(company),
            User = user is null ? null : new UserId(user),
        };

        // Act
        var states = await Queries.GetMessageTypesAsync(query, Ct);

        // Assert
        Assert.Equal((example, expected), (example, Describe(states.Value)));
    }

    [Fact]
    public async Task GetMessageTypesAsync_UnknownUser_GivesNotFound_M6()
    {
        // Arrange
        var query = new MessageTypeQuery { User = new UserId("99") };

        // Act
        var states = await Queries.GetMessageTypesAsync(query, Ct);

        // Assert
        Assert.Equal(404, states.Failure?.Type.Code);
    }

    [Fact]
    public async Task GetMessageTypesAsync_MessageTypeD_GivesItsRegisteredChannels()
    {
        // Arrange
        var query = new MessageTypeQuery { Type = new MessageType("D") };

        // Act
        var states = await Queries.GetMessageTypesAsync(query, Ct);

        // Assert
        Assert.Equal(["Email", "SignalR", "Broker"], Assert.Single(states.Value).Channels.Select(static channel => channel.Name));
    }

    [Theory]
    [MemberData(nameof(SubscriptionQueriesTestRows.SubscriptionRows), MemberType = typeof(SubscriptionQueriesTestRows))]
    public async Task GetSubscriptionsAsync_Filters_GivesTheStoredSubscriptionsThatMatch(
        string example, string? type, string? company, SubscriptionLevel? level, string expected)
    {
        // Arrange
        var query = new SubscriptionQuery
        {
            Type = type is null ? null : new MessageType(type),
            Company = company is null ? null : new CompanyId(company),
            Level = level,
        };

        // Act
        var subscriptions = await Queries.GetSubscriptionsAsync(query, Ct);

        // Assert
        Assert.Equal((example, expected), (example, Labels(subscriptions.Value.Items)));
    }

    [Theory]
    [MemberData(nameof(SubscriptionQueriesTestRows.InvalidLimitRows), MemberType = typeof(SubscriptionQueriesTestRows))]
    public async Task GetSubscriptionsAsync_LimitThatIsNot1To500_GivesValidationFailed(string example, int limit)
    {
        // Arrange
        var query = new SubscriptionQuery { Limit = limit }; // the limit is not 1 to 500

        // Act
        var page = await Queries.GetSubscriptionsAsync(query, Ct);

        // Assert
        Assert.Equal((example, 400), (example, page.Failure?.Type.Code));
    }

    [Theory]
    [MemberData(nameof(SubscriptionQueriesTestRows.LimitRows), MemberType = typeof(SubscriptionQueriesTestRows))]
    public async Task GetSubscriptionsAsync_LimitAtTheEndsOfTheRange_GivesAPageInTheOrderOfTheId(string example, int limit, string expected)
    {
        // Arrange
        var query = new SubscriptionQuery { Limit = limit };

        // Act
        var page = await Queries.GetSubscriptionsAsync(query, Ct);

        // Assert
        Assert.Equal((example, expected), (example, PageOf(page.Value)));
    }

    [Fact]
    public async Task GetSubscriptionsAsync_FilterLimitAndCursor_GivesTheNextSubscriptionsThatMatch_M30()
    {
        // Arrange
        var query = new SubscriptionQuery { Company = Scenario.Acme, Limit = 2, After = Scenario.S4.Id };

        // Act
        var page = await Queries.GetSubscriptionsAsync(query, Ct);

        // Assert
        Assert.Equal("[#5 #10] next #10", PageOf(page.Value));
    }

    [Fact]
    public async Task CountSubscriptionsAsync_MessageType_GivesTheCountOfEachLevel_M31()
    {
        // Arrange
        var query = new SubscriptionQuery { Type = new MessageType("B") };

        // Act
        var counts = await Queries.CountSubscriptionsAsync(query, Ct);

        // Assert
        Assert.Equal(
            "B Company 2, B Default 1, B User 1",
            string.Join(", ", counts.Value.Select(static count => $"{count.Type.Name} {count.Level} {count.Count}").Order(StringComparer.Ordinal)));
    }

    [Fact]
    public async Task GetSubscriptionAsync_StoredId_GivesTheSubscription()
    {
        // Arrange
        var id = Scenario.S6.Id;

        // Act
        var subscription = await Queries.GetSubscriptionAsync(id, Ct);

        // Assert
        Assert.Equal(Scenario.S6, subscription.Value);
    }

    [Fact]
    public async Task GetSubscriptionAsync_UnknownId_GivesNotFound()
    {
        // Arrange
        var id = Scenario.LabelId(50);

        // Act
        var subscription = await Queries.GetSubscriptionAsync(id, Ct);

        // Assert
        Assert.Equal(404, subscription.Failure?.Type.Code);
    }

    [Fact]
    public async Task GetMessageTypesGetSubscriptionsAndCountSubscriptionsAsync_NullQuery_ThrowArgumentNullException()
    {
        // Act
        var messageTypes = await Record.ExceptionAsync(async () => await Queries.GetMessageTypesAsync(null!, Ct));
        var subscriptions = await Record.ExceptionAsync(async () => await Queries.GetSubscriptionsAsync(null!, Ct));
        var counts = await Record.ExceptionAsync(async () => await Queries.CountSubscriptionsAsync(null!, Ct));

        // Assert
        Assert.Equal(
            (typeof(ArgumentNullException), typeof(ArgumentNullException), typeof(ArgumentNullException)),
            (messageTypes?.GetType(), subscriptions?.GetType(), counts?.GetType()));
    }

    /// <summary>Starts a host of the implementation on the services of a test.</summary>
    /// <param name="addServices">Adds the services of the host with the store, the directory, and the registry.</param>
    /// <returns>The started host.</returns>
    protected abstract ValueTask<IManagementTestHost<T>> StartAsync(Action<IServiceCollection> addServices);

    private static string Describe(IReadOnlyList<MessageTypeState> states) =>
        string.Join("; ", states.Select(static state =>
            $"{state.Type.Name}: {string.Join(" ", state.AppliedSubscriptions.Select(static s => $"{Scenario.Label(s.Id)} {s.Owner.Level}"))}"));

    private static string Labels(IReadOnlyList<Subscription> subscriptions) =>
        string.Join(", ", subscriptions.Select(static subscription => Scenario.Label(subscription.Id)).Order(StringComparer.Ordinal));

    private static string PageOf(SubscriptionPage page) =>
        $"[{string.Join(' ', page.Items.Select(static subscription => Scenario.Label(subscription.Id)))}] next {(page.Next is { } next ? Scenario.Label(next) : "none")}";
}
