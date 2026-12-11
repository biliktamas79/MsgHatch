using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using MsgHatch.Channels.Email;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Subscriptions.Management;
using MsgHatch.Subscriptions.Tests.Unit.TestTypes;
using NSubstitute;

namespace MsgHatch.Subscriptions.Tests.Unit.Management;

/// <summary>
/// The standard logging wrapper tests for <see cref="ISubscriptionQueries"/> and <see cref="ISubscriptionCommands"/>,
/// through the services of <c>UseSubscriptions</c> with the in-memory store, or with a store substitute that fails.
/// </summary>
public sealed class SubscriptionManagementLoggingWrapperUnitTests
{
    private static readonly TenantKey _t1 = TenantKey.For(new TenantId("t1"));
    private static readonly SubscriptionDraft _draft = new()
    {
        Owner = SubscriptionOwner.ForUser(new UserId("1")),
        Type = new MessageType("B"),
        Kind = SubscriptionKind.Channel,
        Channel = EmailChannel.Id,
        Settings = new EmailChannelSettings("en", EmailFormat.Html),
    };

    private static readonly (MessageType Type, CompanyId Company, UserId User) _filters = (new("A"), new("100"), new("1"));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static TheoryData<string, int> SuccessRows => new()
    {
        { "GetChannels", 1120 },
        { "GetMessageTypes", 1122 },
        { "GetSubscriptions", 1124 },
        { "CountSubscriptions", 1142 },
        { "GetSubscription", 1126 },
        { "Create", 1128 },
        { "Update", 1130 },
        { "Delete", 1132 },
    };

    public static TheoryData<string, int> FailureRows => new()
    {
        { "GetMessageTypes", 1123 },
        { "GetSubscriptions", 1125 },
        { "CountSubscriptions", 1143 },
        { "GetSubscription", 1127 },
        { "Create", 1129 },
        { "Update", 1131 },
        { "Delete", 1133 },
    };

    public static TheoryData<int, LogLevel> LevelRows => new()
    {
        { FailureTypes.Unavailable.Code, LogLevel.Warning },
        { FailureTypes.Conflict.Code, LogLevel.Error },
        { FailureTypes.OperationCancelled.Code, LogLevel.Information },
    };

    [Theory]
    [MemberData(nameof(SuccessRows))]
    public async Task Operation_Success_LogsADebugRecordWithItsEventIdAndNoTenant(string operation, int eventId)
    {
        // Arrange
        await using var provider = ManagerHost.Build(TestHost.NewFakeTime());
        await provider.SeedScenarioAsync();
        await using var scope = provider.CreateAsyncScope();

        // Act
        var error = await CallAsync(scope.ServiceProvider, operation);

        // Assert
        var record = Assert.Single(ManagerRecords(provider));
        Assert.Equal((operation, (Failure?)null, LogLevel.Debug, eventId, (string?)null), (operation, error, record.Level, record.Id.Id, record.GetStructuredStateValue("Tenant")));
    }

    [Theory]
    [MemberData(nameof(FailureRows))]
    public async Task Operation_ErrorOfTheStore_ReturnsItAndLogsAWarningWithItsEventId(string operation, int eventId)
    {
        // Arrange
        var error = new Failure(FailureTypes.Unavailable);
        await using var provider = ManagerHost.Build(TestHost.NewFakeTime(), store: _ => AFailingStore(error));
        await using var scope = provider.CreateAsyncScope();

        // Act
        var returned = await CallAsync(scope.ServiceProvider, operation);

        // Assert
        var record = Assert.Single(ManagerRecords(provider));
        Assert.Equal((operation, true, LogLevel.Warning, eventId), (operation, ReferenceEquals(error, returned), record.Level, record.Id.Id));
    }

    [Theory]
    [MemberData(nameof(LevelRows))]
    public async Task GetSubscriptionsAsync_ErrorOfTheStore_LogsTheLevelOfTheError(int errorCode, LogLevel level)
    {
        // Arrange
        var errorType = new[] { FailureTypes.Unavailable, FailureTypes.Conflict, FailureTypes.OperationCancelled }.Single(type => type.Code == errorCode);
        await using var provider = ManagerHost.Build(TestHost.NewFakeTime(), store: _ => AFailingStore(new Failure(errorType)));
        await using var scope = provider.CreateAsyncScope();

        // Act
        await CallAsync(scope.ServiceProvider, "GetSubscriptions");

        // Assert
        var record = Assert.Single(ManagerRecords(provider));
        Assert.Equal((errorCode, level, 1125), (errorCode, record.Level, record.Id.Id));
    }

    [Theory]
    [InlineData("GetMessageTypes", 1122)]
    [InlineData("GetSubscriptions", 1124)]
    [InlineData("CountSubscriptions", 1142)]
    public async Task QueryWithFilters_Success_LogsTheIdsOfTheFilters_D37(string operation, int eventId)
    {
        // Arrange
        await using var provider = ManagerHost.Build(TestHost.NewFakeTime());
        await provider.SeedScenarioAsync();
        await using var scope = provider.CreateAsyncScope();

        // Act
        await CallWithFiltersAsync(scope.ServiceProvider, operation);

        // Assert
        AssertFilterIds(operation, eventId, Assert.Single(ManagerRecords(provider)));
    }

    [Theory]
    [InlineData("GetMessageTypes", 1123)]
    [InlineData("GetSubscriptions", 1125)]
    [InlineData("CountSubscriptions", 1143)]
    public async Task QueryWithFilters_ErrorOfTheStore_LogsTheIdsOfTheFilters_D37(string operation, int eventId)
    {
        // Arrange
        await using var provider = ManagerHost.Build(TestHost.NewFakeTime(), store: _ => AFailingStore(new Failure(FailureTypes.Unavailable)));
        await using var scope = provider.CreateAsyncScope();

        // Act
        await CallWithFiltersAsync(scope.ServiceProvider, operation);

        // Assert
        AssertFilterIds(operation, eventId, Assert.Single(ManagerRecords(provider)));
    }

    [Fact]
    public async Task GetSubscriptionAsync_Success_LogsTheTypeTheChannelAndTheOwner_D37()
    {
        // Arrange
        await using var provider = ManagerHost.Build(TestHost.NewFakeTime());
        await provider.SeedScenarioAsync();
        await using var scope = provider.CreateAsyncScope();
        var stored = Scenario.S6;

        // Act
        await scope.ServiceProvider.GetRequiredService<ISubscriptionQueries>().GetSubscriptionAsync(stored.Id, Ct);

        // Assert
        var record = Assert.Single(ManagerRecords(provider));
        Assert.Equal(
            (1126, stored.Type.Name, stored.Channel?.Name, stored.Owner.Company?.Value, stored.Owner.User?.Value),
            (record.Id.Id, record.GetStructuredStateValue("MessageType"), record.GetStructuredStateValue("Channel"),
                record.GetStructuredStateValue("CompanyId"), record.GetStructuredStateValue("UserId")));
    }

    [Theory]
    [InlineData("Create", 1128, "A")]
    [InlineData("Update", 1130, "B")]
    public async Task Command_Success_LogsTheTypeTheChannelAndTheOwnerOfTheDraft_D37(string operation, int eventId, string type)
    {
        // Arrange
        await using var provider = ManagerHost.Build(TestHost.NewFakeTime());
        await provider.SeedScenarioAsync();
        await using var scope = provider.CreateAsyncScope();

        // Act
        await CallAsync(scope.ServiceProvider, operation);

        // Assert
        AssertDraftIds(operation, eventId, type, Assert.Single(ManagerRecords(provider)));
    }

    [Theory]
    [InlineData("Create", 1129, "A")]
    [InlineData("Update", 1131, "B")]
    public async Task Command_ErrorOfTheStore_LogsTheTypeTheChannelAndTheOwnerOfTheDraft_D37(string operation, int eventId, string type)
    {
        // Arrange
        await using var provider = ManagerHost.Build(TestHost.NewFakeTime(), store: _ => AFailingStore(new Failure(FailureTypes.Unavailable)));
        await using var scope = provider.CreateAsyncScope();

        // Act
        await CallAsync(scope.ServiceProvider, operation);

        // Assert
        AssertDraftIds(operation, eventId, type, Assert.Single(ManagerRecords(provider)));
    }

    [Fact]
    public async Task GetSubscriptionsAsync_QueriesOfAKey_LogsTheTenantOfTheKey()
    {
        // Arrange
        await using var provider = ManagerHost.Build(TestHost.NewFakeTime());
        await using var scope = provider.CreateAsyncScope();

        // Act
        await scope.ServiceProvider.GetRequiredKeyedService<ISubscriptionQueries>(_t1).GetSubscriptionsAsync(new SubscriptionQuery {  }, Ct);

        // Assert
        Assert.Equal("t1", Assert.Single(ManagerRecords(provider)).GetStructuredStateValue("Tenant"));
    }

    [Fact]
    public async Task UseSubscriptions_EnableLoggingFalse_RegistersNoLoggingWrapperOfTheQueries()
    {
        // Arrange
        await using var provider = ManagerHost.Build(TestHost.NewFakeTime(), enableLogging: false);
        await using var scope = provider.CreateAsyncScope();

        // Act
        await scope.ServiceProvider.GetRequiredService<ISubscriptionQueries>().GetSubscriptionsAsync(new SubscriptionQuery {  }, Ct);

        // Assert
        Assert.Empty(ManagerRecords(provider));
    }

    [Fact]
    public async Task Operations_ProfilesWithEmailAddresses_NoLogRecordContainsAnAddress()
    {
        // Arrange
        await using var provider = ManagerHost.Build(TestHost.NewFakeTime());
        await provider.SeedScenarioAsync();
        await using var scope = provider.CreateAsyncScope();
        var queries = scope.ServiceProvider.GetRequiredService<ISubscriptionQueries>();
        var commands = scope.ServiceProvider.GetRequiredService<ISubscriptionCommands>();

        // Act
        await queries.GetMessageTypesAsync(new MessageTypeQuery { User = new UserId("1") }, Ct);
        await commands.CreateAsync(
            new SubscriptionDraft
            {
                Owner = SubscriptionOwner.ForCompany(Scenario.Acme),
                Type = new MessageType("A"),
                Kind = SubscriptionKind.Channel,
                Channel = EmailChannel.Id,
                Settings = new EmailChannelSettings(),
                Recipients = SubscriptionRecipients.ForUsers([new UserId("2")]),
            },
            Ct);

        // Assert
        Assert.Equal((2, false), (ManagerRecords(provider).Count, provider.LogRecords().Any(static record => record.ContainsText("@"))));
    }

    /// <summary>Asserts that the record holds the message type, the company, and the user of the filters of <see cref="CallWithFiltersAsync"/>.</summary>
    private static void AssertFilterIds(string operation, int eventId, FakeLogRecord record) =>
        Assert.Equal(
            (operation, eventId, _filters.Type.Name, _filters.Company.Value, _filters.User.Value),
            (operation, record.Id.Id, record.GetStructuredStateValue("MessageType"), record.GetStructuredStateValue("CompanyId"),
                record.GetStructuredStateValue("UserId")));

    /// <summary>Asserts that the record holds the given message type, and the channel and the owner of the draft of <see cref="CallAsync"/>.</summary>
    private static void AssertDraftIds(string operation, int eventId, string type, FakeLogRecord record) =>
        Assert.Equal(
            (operation, eventId, type, _draft.Channel!.Value.Name, (string?)null, _draft.Owner.User!.Value.Value),
            (operation, record.Id.Id, record.GetStructuredStateValue("MessageType"), record.GetStructuredStateValue("Channel"),
                record.GetStructuredStateValue("CompanyId"), record.GetStructuredStateValue("UserId")));

    private static async Task CallWithFiltersAsync(IServiceProvider services, string operation)
    {
        var queries = services.GetRequiredService<ISubscriptionQueries>();
        var query = new SubscriptionQuery { Type = _filters.Type, Company = _filters.Company, User = _filters.User };
        _ = operation switch
        {
            "GetMessageTypes" => (await queries.GetMessageTypesAsync(new MessageTypeQuery
            {
                Type = _filters.Type,
                Company = _filters.Company,
                User = _filters.User,
            }, Ct)).Failure,
            "GetSubscriptions" => (await queries.GetSubscriptionsAsync(query, Ct)).Failure,
            _ => (await queries.CountSubscriptionsAsync(query, Ct)).Failure,
        };
    }

    private static List<FakeLogRecord> ManagerRecords(IServiceProvider provider) =>
        [.. provider.LogRecords().Where(static record => record.Id.Id is (>= 1120 and <= 1133) or 1142 or 1143)];

    private static ISubscriptionStore AFailingStore(Failure error)
    {
        var store = Substitute.For<ISubscriptionStore>();
        store.FindForDeliveryAsync(default, default!, default!, default).ReturnsForAnyArgs(error);
        store.QueryAsync(default!, default).ReturnsForAnyArgs(error);
        store.CountAsync(default!, default).ReturnsForAnyArgs(error);
        store.GetAsync(default, default).ReturnsForAnyArgs(error);
        store.AddAsync(default!, default).ReturnsForAnyArgs(error);
        store.UpdateAsync(default!, default, default).ReturnsForAnyArgs(error);
        store.DeleteAsync(default, default).ReturnsForAnyArgs(error);
        return store;
    }

    private static async Task<Failure?> CallAsync(IServiceProvider services, string operation)
    {
        var queries = services.GetRequiredService<ISubscriptionQueries>();
        var commands = services.GetRequiredService<ISubscriptionCommands>();
        var draft = _draft;
        return operation switch
        {
            "GetChannels" => (await queries.GetChannelsAsync(Ct)).Failure,
            "GetMessageTypes" => (await queries.GetMessageTypesAsync(new MessageTypeQuery {  }, Ct)).Failure,
            "GetSubscriptions" => (await queries.GetSubscriptionsAsync(new SubscriptionQuery {  }, Ct)).Failure,
            "CountSubscriptions" => (await queries.CountSubscriptionsAsync(new SubscriptionQuery {  }, Ct)).Failure,
            "GetSubscription" => (await queries.GetSubscriptionAsync(Scenario.S6.Id, Ct)).Failure,
            "Create" => (await commands.CreateAsync(draft with { Type = new MessageType("A") }, Ct)).Failure,
            "Update" => (await commands.UpdateAsync(Scenario.S6.Id, 1, draft, Ct)).Failure,
            _ => await commands.DeleteAsync(Scenario.S7.Id, Ct),
        };
    }
}
