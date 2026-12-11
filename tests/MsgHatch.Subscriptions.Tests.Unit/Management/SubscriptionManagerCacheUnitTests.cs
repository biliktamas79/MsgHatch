using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Channels.Email;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Outbox;
using MsgHatch.Subscriptions.Management;
using MsgHatch.Subscriptions.Tests.Unit.Contracts;
using MsgHatch.Subscriptions.Tests.Unit.TestTypes;
using static MsgHatch.Subscriptions.Tests.Unit.Contracts.SubscriptionCommandsTestRows;

namespace MsgHatch.Subscriptions.Tests.Unit.Management;

/// <summary>
/// The 2 reads of the subscription manager go to the store below the caching wrapper, and the routing reads the cache
/// (D559, SU-5). Each test fills the cache, and then changes the store below it, so the cache holds a stale entry.
/// </summary>
public sealed class SubscriptionManagerCacheUnitTests
{
    private static readonly MessageType _typeA = new("A");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task GetMessageTypesAsync_SubscriptionAddedBelowTheCache_GivesTheStoredState()
    {
        // Arrange
        var (provider, stored) = await StaleHostAsync();
        await using var _ = provider;
        var added = AMandatoryEmailSubscriptionOfAcme();
        Assert.Null(await stored.AddAsync(added, Ct));

        await using var scope = provider.CreateAsyncScope();

        // Act
        var states = await scope.ServiceProvider.GetRequiredKeyedService<ISubscriptionQueries>(TenantKey.None)
            .GetMessageTypesAsync(new MessageTypeQuery { Type = _typeA, User = new UserId("1") }, Ct);

        // Assert
        Assert.Equal([added.Id], Assert.Single(states.Value).AppliedSubscriptions.Select(static subscription => subscription.Id));
    }

    [Fact]
    public async Task AddAsync_OptOutAgainstAMandatorySubscriptionAddedBelowTheCache_GivesConflict()
    {
        // Arrange
        var (provider, stored) = await StaleHostAsync();
        await using var _ = provider;
        Assert.Null(await stored.AddAsync(AMandatoryEmailSubscriptionOfAcme(), Ct));
        var optOut = Draft(User("1"), "A", EmailChannel.Id, settings: null, SubscriptionKind.OptOut);

        await using var scope = provider.CreateAsyncScope();

        // Act
        var created = await scope.ServiceProvider.GetRequiredKeyedService<ISubscriptionCommands>(TenantKey.None).CreateAsync(optOut, Ct);

        // Assert
        Assert.Equal(409, created.Failure?.Type.Code);
    }

    [Fact]
    public async Task GetMessageTypesAsync_WithACache_MakesNoBackendRead()
    {
        // Arrange
        var backend = new RecordingCacheBackend();
        await using var provider = ManagerHost.Build(TestHost.NewFakeTime(), cache: backend);

        await using var scope = provider.CreateAsyncScope();

        // Act
        var states = await scope.ServiceProvider.GetRequiredKeyedService<ISubscriptionQueries>(TenantKey.None)
            .GetMessageTypesAsync(new MessageTypeQuery { Type = _typeA, User = new UserId("1") }, Ct);

        // Assert
        Assert.Equal((true, string.Empty), (states.IsSuccess, backend.CallText));
    }

    [Fact]
    public async Task GetMessageTypesAsync_WithACacheAndLogging_LogsTheReadOfTheStoreOnce()
    {
        // Arrange
        await using var provider = ManagerHost.Build(TestHost.NewFakeTime(), cache: new RecordingCacheBackend());
        await using var scope = provider.CreateAsyncScope();

        // Act
        await scope.ServiceProvider.GetRequiredKeyedService<ISubscriptionQueries>(TenantKey.None)
            .GetMessageTypesAsync(new MessageTypeQuery { Type = _typeA, User = new UserId("1") }, Ct);

        // Assert
        Assert.Single(provider.LogRecords(), static record => record.Id.Id == 1100);
    }

    [Fact]
    public async Task ProcessAsync_SubscriptionDeletedBelowTheCache_RoutesTheCachedSubscription()
    {
        // Arrange
        var stored = new InMemorySubscriptionStore();
        var subscription = AMandatoryEmailSubscriptionOfAcme();
        Assert.Null(await stored.AddAsync(subscription, Ct));
        await using var provider = ManagerHost.Build(TestHost.NewFakeTime(), store: _ => stored, cache: new RecordingCacheBackend());
        await provider.ProcessAsync(new EventA(["1"]));
        Assert.Null(await stored.DeleteAsync(subscription.Id, Ct));

        // Act
        await provider.ProcessAsync(new EventA(["1"]));

        // Assert
        Assert.Equal(2, provider.GetRequiredService<InMemoryOutboxStore>().GetMessages().Count);
    }

    /// <summary>Gives a host whose cache holds the empty list of the message type A, and the store below the cache.</summary>
    private static async Task<(ServiceProvider Provider, InMemorySubscriptionStore Stored)> StaleHostAsync()
    {
        var stored = new InMemorySubscriptionStore();
        var provider = ManagerHost.Build(TestHost.NewFakeTime(), store: _ => stored, cache: new RecordingCacheBackend());
        var cached = await provider.GetRequiredKeyedService<ISubscriptionStore>(TenantKey.None)
            .FindForDeliveryAsync(_typeA, [Scenario.Acme], [new UserId("1")], Ct);
        Assert.Empty(cached.Value);
        return (provider, stored);
    }

    private static Subscription AMandatoryEmailSubscriptionOfAcme() =>
        TestSubscriptions.A(owner: AcmeOwner, type: "A", channel: EmailChannel.Id, settings: new EmailChannelSettings(), mandatory: true);
}
