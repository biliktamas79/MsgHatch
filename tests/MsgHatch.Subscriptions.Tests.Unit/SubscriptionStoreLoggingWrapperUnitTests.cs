using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Subscriptions.DependencyInjection;
using MsgHatch.Subscriptions.Tests.Unit.TestTypes;
using NSubstitute;

namespace MsgHatch.Subscriptions.Tests.Unit;

/// <summary>The standard logging wrapper tests for <see cref="ISubscriptionStore"/>.</summary>
public sealed class SubscriptionStoreLoggingWrapperUnitTests
{
    private static readonly TenantKey _t1 = TenantKey.For(new TenantId("t1"));
    private static readonly Subscription _subscription = TestSubscriptions.A();
    private static readonly IReadOnlyList<Subscription> _subscriptions = [_subscription, TestSubscriptions.A(type: "B")];
    private static readonly SubscriptionPage _page = new(_subscriptions, Next: null);
    private static readonly IReadOnlyList<SubscriptionCount> _counts = [new(new MessageType("A"), SubscriptionLevel.Default, 1)];
    private static readonly CompanyId[] _companies = [new("100")];
    private static readonly UserId[] _users = [new("1")];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static TheoryData<string, object?> SuccessRows => new()
    {
        { "FindForDelivery", _subscriptions },
        { "Query", _page },
        { "Count", _counts },
        { "Get", _subscription },
        { "Add", null },
        { "Update", null },
        { "Delete", null },
    };

    public static TheoryData<string, int> SuccessEventRows => new()
    {
        { "FindForDelivery", 1100 },
        { "Query", 1102 },
        { "Count", 1140 },
        { "Get", 1104 },
        { "Add", 1106 },
        { "Update", 1108 },
        { "Delete", 1110 },
    };

    public static TheoryData<string, int, LogLevel, int> ErrorRows
    {
        get
        {
            var rows = new TheoryData<string, int, LogLevel, int>();
            foreach (var (operation, eventId) in new[] { ("FindForDelivery", 1101), ("Query", 1103), ("Count", 1141), ("Get", 1105), ("Add", 1107), ("Update", 1109), ("Delete", 1111) })
            {
                rows.Add(operation, FailureTypes.Unavailable.Code, LogLevel.Warning, eventId);
                rows.Add(operation, FailureTypes.Conflict.Code, LogLevel.Error, eventId);
                rows.Add(operation, FailureTypes.OperationCancelled.Code, LogLevel.Information, eventId);
            }

            return rows;
        }
    }

    public static TheoryData<string, int> FailedEventRows => new()
    {
        { "FindForDelivery", 1101 },
        { "Query", 1103 },
        { "Count", 1141 },
        { "Get", 1105 },
        { "Add", 1107 },
        { "Update", 1109 },
        { "Delete", 1111 },
    };

    public static TheoryData<string> Operations =>["FindForDelivery", "Query", "Count", "Get", "Add", "Update", "Delete"];

    [Theory]
    [MemberData(nameof(SuccessRows))]
    public async Task Operation_InnerSuccess_ReturnsTheResultUnchanged(string operation, object? expected)
    {
        // Arrange
        var inner = AStore(error: null);
        await using var provider = BuildWith(inner);

        // Act
        var result = await CallAsync(provider.GetRequiredKeyedService<ISubscriptionStore>(_t1), operation);

        // Assert
        Assert.Equal((operation, true, (Failure?)null), (operation, ReferenceEquals(expected, result.Value), result.Failure));
        await ReceivedOneCallAsync(inner, operation);
    }

    [Theory]
    [MemberData(nameof(Operations))]
    public async Task Operation_InnerError_ReturnsTheSameError(string operation)
    {
        // Arrange
        var error = new Failure(FailureTypes.Conflict);
        var inner = AStore(error);
        await using var provider = BuildWith(inner);

        // Act
        var result = await CallAsync(provider.GetRequiredKeyedService<ISubscriptionStore>(_t1), operation);

        // Assert
        Assert.Equal((operation, true), (operation, ReferenceEquals(error, result.Failure)));
        await ReceivedOneCallAsync(inner, operation);
    }

    [Theory]
    [MemberData(nameof(SuccessEventRows))]
    public async Task Operation_InnerSuccess_LogsADebugRecordWithItsEventIdAndTheTenantOfTheKey(string operation, int eventId)
    {
        // Arrange
        var inner = AStore(error: null);
        await using var provider = BuildWith(inner);

        // Act
        await CallAsync(provider.GetRequiredKeyedService<ISubscriptionStore>(_t1), operation);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal((operation, LogLevel.Debug, eventId, "t1"), (operation, record.Level, record.Id.Id, record.GetStructuredStateValue("Tenant")));
        await ReceivedOneCallAsync(inner, operation);
    }

    [Theory]
    [MemberData(nameof(ErrorRows))]
    public async Task Operation_InnerError_LogsTheLevelOfTheErrorWithItsEventId(string operation, int errorCode, LogLevel level, int eventId)
    {
        // Arrange
        var inner = AStore(new Failure(FailureTypeOf(errorCode)));
        await using var provider = BuildWith(inner);

        // Act
        await CallAsync(provider.GetRequiredKeyedService<ISubscriptionStore>(_t1), operation);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal((operation, errorCode, level, eventId), (operation, errorCode, record.Level, record.Id.Id));
        await ReceivedOneCallAsync(inner, operation);
    }

    [Theory]
    [InlineData("Query", 1102)]
    [InlineData("Count", 1140)]
    public async Task QueryOrCount_InnerSuccessWithFilters_LogsTheIdsOfTheFilters_D37(string operation, int eventId)
    {
        // Arrange
        var inner = AStore(error: null);
        await using var provider = BuildWith(inner);
        var query = new SubscriptionQuery { Type = new MessageType("A"), Company = new CompanyId("100"), User = new UserId("1") };

        // Act
        await CallWithQueryAsync(provider.GetRequiredKeyedService<ISubscriptionStore>(_t1), operation, query);

        // Assert
        AssertFilterIds(operation, eventId, query, Assert.Single(provider.LogRecords()));
    }

    [Theory]
    [InlineData("Query", 1103)]
    [InlineData("Count", 1141)]
    public async Task QueryOrCount_InnerErrorWithFilters_LogsTheIdsOfTheFilters_D37(string operation, int eventId)
    {
        // Arrange
        var inner = AStore(new Failure(FailureTypes.Unavailable));
        await using var provider = BuildWith(inner);
        var query = new SubscriptionQuery { Type = new MessageType("A"), Company = new CompanyId("100"), User = new UserId("1") };

        // Act
        await CallWithQueryAsync(provider.GetRequiredKeyedService<ISubscriptionStore>(_t1), operation, query);

        // Assert
        AssertFilterIds(operation, eventId, query, Assert.Single(provider.LogRecords()));
    }

    [Fact]
    public async Task GetAsync_SubscriptionOfAUser_LogsItsTypeItsChannelAndItsOwner_D37()
    {
        // Arrange
        var subscription = TestSubscriptions.A(owner: SubscriptionOwner.ForUser(new UserId("1")));
        var inner = AStore(error: null);
        inner.GetAsync(default, Ct).ReturnsForAnyArgs(FailureOr<Subscription?>.ForValue(subscription));
        await using var provider = BuildWith(inner);

        // Act
        await provider.GetRequiredKeyedService<ISubscriptionStore>(_t1).GetAsync(subscription.Id, Ct);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal(
            (1104, subscription.Type.Name, subscription.Channel!.Value.Name, (string?)null, subscription.Owner.User!.Value.Value),
            (record.Id.Id, record.GetStructuredStateValue("MessageType"), record.GetStructuredStateValue("Channel"),
                record.GetStructuredStateValue("CompanyId"), record.GetStructuredStateValue("UserId")));
        await inner.Received(1).GetAsync(subscription.Id, Ct);
    }

    [Theory]
    [InlineData("Add", 1106)]
    [InlineData("Update", 1108)]
    public async Task AddOrUpdate_InnerSuccessForACompany_LogsTheTypeTheChannelAndTheOwner_D37(string operation, int eventId)
    {
        // Arrange
        var subscription = TestSubscriptions.A(owner: SubscriptionOwner.ForCompany(new CompanyId("100")));
        var inner = AStore(error: null);
        await using var provider = BuildWith(inner);

        // Act
        await CallWithSubscriptionAsync(provider.GetRequiredKeyedService<ISubscriptionStore>(_t1), operation, subscription);

        // Assert
        AssertSubscriptionIds(operation, eventId, subscription, Assert.Single(provider.LogRecords()));
    }

    [Theory]
    [InlineData("Add", 1107)]
    [InlineData("Update", 1109)]
    public async Task AddOrUpdate_InnerErrorForAUser_LogsTheTypeTheChannelAndTheOwner_D37(string operation, int eventId)
    {
        // Arrange
        var subscription = TestSubscriptions.A(owner: SubscriptionOwner.ForUser(new UserId("1")));
        var inner = AStore(new Failure(FailureTypes.Conflict));
        await using var provider = BuildWith(inner);

        // Act
        await CallWithSubscriptionAsync(provider.GetRequiredKeyedService<ISubscriptionStore>(_t1), operation, subscription);

        // Assert
        AssertSubscriptionIds(operation, eventId, subscription, Assert.Single(provider.LogRecords()));
    }

    [Fact]
    public async Task FindForDeliveryAsync_StoreOfNoTenant_LogsNoTenant()
    {
        // Arrange
        const string operation = "FindForDelivery";
        var inner = AStore(error: null);
        await using var provider = BuildWith(inner);

        // Act
        await CallAsync(provider.GetRequiredService<ISubscriptionStore>(), operation);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal(((string?)null, 1100), (record.GetStructuredStateValue("Tenant"), record.Id.Id));
        await ReceivedOneCallAsync(inner, operation);
    }

    [Fact]
    public async Task UseSubscriptionStore_EnableLoggingFalse_RegistersNoLoggingWrapper()
    {
        // Arrange
        var inner = AStore(error: null);
        await using var provider = BuildWith(inner, enableLogging: false);

        // Act
        var store = provider.GetRequiredKeyedService<ISubscriptionStore>(_t1);

        // Assert
        Assert.Same(inner, store);
    }

    [Theory]
    [MemberData(nameof(FailedEventRows))]
    public async Task Operation_StoreErrorWithAnException_LogsTheException(string operation, int eventId)
    {
        // Arrange
        var expected = new Failure(FailureTypes.Unavailable, "SqliteException (19)", new InvalidOperationException("The text of the provider."));
        var inner = AStore(expected);
        await using var provider = BuildWith(inner);

        // Act
        await CallAsync(provider.GetRequiredKeyedService<ISubscriptionStore>(_t1), operation);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal(
            (operation, expected.Exception, LogLevel.Warning, eventId, expected.Message),
            (operation, record.Exception, record.Level, record.Id.Id, record.GetStructuredStateValue("ErrorMessage")));
        await ReceivedOneCallAsync(inner, operation);
    }

    [Theory]
    [MemberData(nameof(FailedEventRows))]
    public async Task Operation_StoreErrorWithNoException_LogsNoException(string operation, int eventId)
    {
        // Arrange
        var inner = AStore(new Failure(FailureTypes.Unavailable, "SqliteException (19)"));
        await using var provider = BuildWith(inner);

        // Act
        await CallAsync(provider.GetRequiredKeyedService<ISubscriptionStore>(_t1), operation);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal((operation, (Exception?)null, eventId), (operation, record.Exception, record.Id.Id));
        await ReceivedOneCallAsync(inner, operation);
    }

    private static FailureType FailureTypeOf(int code) =>
        new[] { FailureTypes.Unavailable, FailureTypes.Conflict, FailureTypes.OperationCancelled }.Single(type => type.Code == code);

    private static ISubscriptionStore AStore(Failure? error)
    {
        var store = Substitute.For<ISubscriptionStore>();
        store.FindForDeliveryAsync(default, default!, default!, default)
            .ReturnsForAnyArgs(error is null ? FailureOr<IReadOnlyList<Subscription>>.ForValue(_subscriptions) : error);
        store.QueryAsync(default!, default)
            .ReturnsForAnyArgs(error is null ? FailureOr<SubscriptionPage>.ForValue(_page) : error);
        store.CountAsync(default!, default).ReturnsForAnyArgs(error is null ? FailureOr<IReadOnlyList<SubscriptionCount>>.ForValue(_counts) : error);
        store.GetAsync(default, default).ReturnsForAnyArgs(error is null ? FailureOr<Subscription?>.ForValue(_subscription) : error);
        store.AddAsync(default!, default).ReturnsForAnyArgs(error);
        store.UpdateAsync(default!, default, default).ReturnsForAnyArgs(error);
        store.DeleteAsync(default, default).ReturnsForAnyArgs(error);
        return store;
    }

    private static async Task<(object? Value, Failure? Failure)> CallAsync(ISubscriptionStore store, string operation) => operation switch
    {
        "FindForDelivery" => Of(await store.FindForDeliveryAsync(new MessageType("A"), _companies, _users, Ct)),
        "Query" => Of(await store.QueryAsync(new SubscriptionQuery {  }, Ct)),
        "Count" => Of(await store.CountAsync(new SubscriptionQuery {  }, Ct)),
        "Get" => Of(await store.GetAsync(_subscription.Id, Ct)),
        "Add" => (null, await store.AddAsync(_subscription, Ct)),
        "Update" => (null, await store.UpdateAsync(_subscription with { Revision = 2 }, 1, Ct)),
        _ => (null, await store.DeleteAsync(_subscription.Id, Ct)),
    };

    private static async Task ReceivedOneCallAsync(ISubscriptionStore inner, string operation)
    {
        switch (operation)
        {
            case "FindForDelivery":
                await inner.Received(1).FindForDeliveryAsync(new MessageType("A"), _companies, _users, Ct);
                break;
            case "Query":
                await inner.Received(1).QueryAsync(new SubscriptionQuery {  }, Ct);
                break;
            case "Count":
                await inner.Received(1).CountAsync(new SubscriptionQuery {  }, Ct);
                break;
            case "Get":
                await inner.Received(1).GetAsync(_subscription.Id, Ct);
                break;
            case "Add":
                await inner.Received(1).AddAsync(_subscription, Ct);
                break;
            case "Update":
                await inner.Received(1).UpdateAsync(_subscription with { Revision = 2 }, 1, Ct);
                break;
            default:
                await inner.Received(1).DeleteAsync(_subscription.Id, Ct);
                break;
        }
    }

    private static async Task CallWithQueryAsync(ISubscriptionStore store, string operation, SubscriptionQuery query) =>
        _ = operation == "Query" ? (await store.QueryAsync(query, Ct)).Failure : (await store.CountAsync(query, Ct)).Failure;

    private static async Task CallWithSubscriptionAsync(ISubscriptionStore store, string operation, Subscription subscription) =>
        _ = operation == "Add" ? await store.AddAsync(subscription, Ct) : await store.UpdateAsync(subscription, 1, Ct);

    /// <summary>Asserts that the record holds the message type, the company, and the user of the filters of the query.</summary>
    private static void AssertFilterIds(string operation, int eventId, SubscriptionQuery query, FakeLogRecord record) =>
        Assert.Equal(
            (operation, eventId, query.Type!.Value.Name, query.Company!.Value.Value, query.User!.Value.Value),
            (operation, record.Id.Id, record.GetStructuredStateValue("MessageType"), record.GetStructuredStateValue("CompanyId"),
                record.GetStructuredStateValue("UserId")));

    /// <summary>Asserts that the record holds the message type, the channel, and the company and the user of the owner of the subscription.</summary>
    private static void AssertSubscriptionIds(
        string operation, int eventId, Subscription subscription, FakeLogRecord record) =>
        Assert.Equal(
            (operation, eventId, subscription.Type.Name, subscription.Channel!.Value.Name, subscription.Owner.Company?.Value,
                subscription.Owner.User?.Value),
            (operation, record.Id.Id, record.GetStructuredStateValue("MessageType"), record.GetStructuredStateValue("Channel"),
                record.GetStructuredStateValue("CompanyId"), record.GetStructuredStateValue("UserId")));

    private static (object? Value, Failure? Failure) Of<T>(FailureOr<T> result) => result.IsFailure ? (null, result.Failure) : (result.Value, null);

    private static ServiceProvider BuildWith(ISubscriptionStore inner, bool enableLogging = true)
    {
        var services = TestHost.CreateServices();
        services.AddMsgHatch(o => o.EnableLogging = enableLogging).UseSubscriptionStore((_, _) => inner);
        return services.Build();
    }
}
