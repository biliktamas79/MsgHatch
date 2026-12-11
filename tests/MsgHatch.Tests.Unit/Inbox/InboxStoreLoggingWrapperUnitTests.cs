using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;
using MsgHatch.Domain.Inbox;
using MsgHatch.Tests.Unit.TestTypes;
using NSubstitute;

namespace MsgHatch.Tests.Unit.Inbox;

/// <summary>The standard logging wrapper tests for <see cref="IInboxStore"/>. A received message has no channel address, so the row of the address checks the event.</summary>
public sealed class InboxStoreLoggingWrapperUnitTests
{
    private const string _eventText = "client1@example.com";
    private static readonly TenantKey _t1 = TenantKey.For(new TenantId("t1"));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AddAsync_InnerError_ReturnsTheSameError()
    {
        // Arrange
        var expected = new Failure(FailureTypes.Unavailable);
        var inner = AStore(expected);
        await using var provider = BuildWith(inner);
        var store = provider.GetRequiredKeyedService<IInboxStore>(_t1);
        var message = AMessage();

        // Act
        var error = await store.AddAsync(message, Ct);

        // Assert
        Assert.Same(expected, error);
        _ = inner.Received(1).AddAsync(message, Ct);
    }

    [Fact]
    public async Task AddAsync_TransientError_LogsAWarningWithItsEventId()
    {
        // Arrange
        var inner = AStore(new Failure(FailureTypes.Unavailable));
        await using var provider = BuildWith(inner);
        var store = provider.GetRequiredKeyedService<IInboxStore>(_t1);
        var message = AMessage();

        // Act
        await store.AddAsync(message, Ct);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal((LogLevel.Warning, 1201), (record.Level, record.Id.Id));
        _ = inner.Received(1).AddAsync(message, Ct);
    }

    [Fact]
    public async Task AddAsync_PermanentError_LogsAnErrorWithItsEventId()
    {
        // Arrange
        var inner = AStore(new Failure(FailureTypes.ValidationFailed));
        await using var provider = BuildWith(inner);
        var store = provider.GetRequiredKeyedService<IInboxStore>(_t1);
        var message = AMessage();

        // Act
        await store.AddAsync(message, Ct);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal((LogLevel.Error, 1201), (record.Level, record.Id.Id));
        _ = inner.Received(1).AddAsync(message, Ct);
    }

    [Fact]
    public async Task AddAsync_Success_LogsTheTenantOfTheKeyWithItsEventId()
    {
        // Arrange
        var inner = AStore(error: null);
        await using var provider = BuildWith(inner);
        var store = provider.GetRequiredKeyedService<IInboxStore>(_t1);
        var message = AMessage();

        // Act
        var error = await store.AddAsync(message, Ct);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal(((Failure?)null, LogLevel.Debug, 1200, "t1"), (error, record.Level, record.Id.Id, record.GetStructuredStateValue("Tenant")));
        _ = inner.Received(1).AddAsync(message, Ct);
    }

    [Fact]
    public async Task AddAsync_TestMessage_NoLogRecordContainsTheEvent()
    {
        // Arrange
        var inner = AStore(error: null);
        await using var provider = BuildWith(inner);
        var store = provider.GetRequiredKeyedService<IInboxStore>(_t1);
        var message = TestMessages.AReceivedMessage(new TestEvent(_eventText), _t1.Tenant, flags: MessageFlags.Test);

        // Act
        await store.AddAsync(message, Ct);

        // Assert
        Assert.NotEmpty(provider.LogRecords());
        Assert.DoesNotContain(provider.LogRecords(), static record => record.ContainsText(_eventText));
        _ = inner.Received(1).AddAsync(message, Ct);
    }

    [Fact]
    public async Task UseInboxStore_EnableLoggingFalse_RegistersNoLoggingWrapper()
    {
        // Arrange
        var inner = AStore(error: null);
        await using var provider = BuildWith(inner, enableLogging: false);

        // Act
        var store = provider.GetRequiredKeyedService<IInboxStore>(_t1);

        // Assert
        Assert.Same(inner, store);
    }

    public static TheoryData<string> ManagementMembers =>
    [
        nameof(IInboxStore.QueryAsync), nameof(IInboxStore.GetAsync), nameof(IInboxStore.CountAsync), nameof(IInboxStore.RetryAsync), nameof(IInboxStore.CancelAsync),
    ];

    [Theory]
    [MemberData(nameof(ManagementMembers))]
    public async Task ManagementMember_TransientError_ReturnsTheSameErrorAndLogsAWarningWithItsEventId(string member)
    {
        // Arrange
        var expected = new Failure(FailureTypes.Unavailable);
        var inner = AManagedStore(expected);
        await using var provider = BuildWith(inner);
        var store = provider.GetRequiredKeyedService<IInboxStore>(_t1);
        Guid[] ids = [Guid.NewGuid()];

        // Act
        var error = await CallAsync(store, member, ids);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal((expected, LogLevel.Warning, 1215), (error, record.Level, record.Id.Id));
        AssertForwardedOnce(inner, member, ids);
    }

    [Theory]
    [MemberData(nameof(ManagementMembers))]
    public async Task ManagementMember_PermanentError_LogsAnErrorWithItsEventId(string member)
    {
        // Arrange
        var inner = AManagedStore(new Failure(FailureTypes.ValidationFailed));
        await using var provider = BuildWith(inner);
        var store = provider.GetRequiredKeyedService<IInboxStore>(_t1);
        Guid[] ids = [Guid.NewGuid()];

        // Act
        await CallAsync(store, member, ids);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal((LogLevel.Error, 1215), (record.Level, record.Id.Id));
        AssertForwardedOnce(inner, member, ids);
    }

    [Theory]
    [MemberData(nameof(ManagementMembers))]
    public async Task ManagementMember_Success_LogsTheTenantOfTheKeyWithItsEventId(string member)
    {
        // Arrange
        var inner = AManagedStore(error: null);
        await using var provider = BuildWith(inner);
        var store = provider.GetRequiredKeyedService<IInboxStore>(_t1);
        Guid[] ids = [Guid.NewGuid()];

        // Act
        var error = await CallAsync(store, member, ids);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal(((Failure?)null, LogLevel.Debug, 1214, "t1"), (error, record.Level, record.Id.Id, record.GetStructuredStateValue("Tenant")));
        AssertForwardedOnce(inner, member, ids);
    }

    [Fact]
    public async Task QueryAsync_OneIdAndAType_LogsTheMessageAndTheType_D37()
    {
        // Arrange
        var inner = AManagedStore(error: null);
        await using var provider = BuildWith(inner);
        var store = provider.GetRequiredKeyedService<IInboxStore>(_t1);
        var query = new InboxQuery { Ids = [Guid.NewGuid()], Type = new MessageType("TestEvent") };

        // Act
        await store.QueryAsync(query, Ct);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal(
            (1214, query.Ids![0].ToString(), query.Type!.Value.Name),
            (record.Id.Id, record.GetStructuredStateValue("MessageId"), record.GetStructuredStateValue("MessageType")));
        _ = inner.Received(1).QueryAsync(query, Ct);
    }

    [Fact]
    public async Task GetAsync_Error_LogsTheIdOfTheMessage_D37()
    {
        // Arrange
        var inner = AManagedStore(new Failure(FailureTypes.Unavailable));
        await using var provider = BuildWith(inner);
        var store = provider.GetRequiredKeyedService<IInboxStore>(_t1);
        var id = Guid.NewGuid();

        // Act
        await store.GetAsync(id, Ct);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal((1215, id.ToString()), (record.Id.Id, record.GetStructuredStateValue("MessageId")));
        _ = inner.Received(1).GetAsync(id, Ct);
    }

    [Theory]
    [InlineData(new[] { "00000000-0000-0000-0000-000000000001" }, "00000000-0000-0000-0000-000000000001")]
    [InlineData(new[] { "00000000-0000-0000-0000-000000000001", "00000000-0000-0000-0000-000000000002" }, null)]
    public async Task RetryAsync_IdsOfACount_LogsTheIdOfOneMessageOnly_D37(string[] texts, string? messageId)
    {
        // Arrange
        var inner = AManagedStore(error: null);
        await using var provider = BuildWith(inner);
        var store = provider.GetRequiredKeyedService<IInboxStore>(_t1);
        Guid[] ids = [.. texts.Select(Guid.Parse)];

        // Act
        await store.RetryAsync(ids, TestMessages.CreatedAtUtc, 3, Ct);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal((texts.Length, 1214, messageId), (texts.Length, record.Id.Id, record.GetStructuredStateValue("MessageId")));
        _ = inner.Received(1).RetryAsync(ids, TestMessages.CreatedAtUtc, 3, Ct);
    }

    [Fact]
    public async Task RetryAsync_InnerCount_ReturnsTheCountUnchanged()
    {
        // Arrange
        var inner = AManagedStore(error: null);
        inner.RetryAsync(default!, default, default, Ct).ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<int>.ForValue(4)));
        await using var provider = BuildWith(inner);
        var store = provider.GetRequiredKeyedService<IInboxStore>(_t1);
        Guid[] ids = [Guid.NewGuid()];

        // Act
        var changed = await store.RetryAsync(ids, TestMessages.CreatedAtUtc, 3, Ct);

        // Assert
        Assert.Equal(4, changed.Value);
        _ = inner.Received(1).RetryAsync(ids, TestMessages.CreatedAtUtc, 3, Ct);
    }

    [Fact]
    public async Task GetAsync_InnerResult_ReturnsTheSameResult()
    {
        // Arrange
        var expected = (ReceivedMessage)AMessage();
        var inner = AManagedStore(error: null);
        inner.GetAsync(default, Ct).ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<ReceivedMessage?>.ForValue(expected)));
        await using var provider = BuildWith(inner);
        var store = provider.GetRequiredKeyedService<IInboxStore>(_t1);
        var id = Guid.NewGuid();

        // Act
        var result = await store.GetAsync(id, Ct);

        // Assert
        Assert.Same(expected, result.Value);
        _ = inner.Received(1).GetAsync(id, Ct);
    }

    [Fact]
    public async Task AddAsync_StoreErrorWithAnException_LogsTheException()
    {
        // Arrange
        var expected = AStoreErrorWithAnException();
        var inner = AStore(expected);
        await using var provider = BuildWith(inner);
        var store = provider.GetRequiredKeyedService<IInboxStore>(_t1);
        var message = AMessage();

        // Act
        await store.AddAsync(message, Ct);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal(
            (expected.Exception, LogLevel.Warning, 1201, expected.Message),
            (record.Exception, record.Level, record.Id.Id, record.GetStructuredStateValue("ErrorMessage")));
        _ = inner.Received(1).AddAsync(message, Ct);
    }

    [Fact]
    public async Task AddAsync_StoreErrorWithNoException_LogsNoException()
    {
        // Arrange
        var inner = AStore(new Failure(FailureTypes.Unavailable, "SqliteException (19)"));
        await using var provider = BuildWith(inner);
        var store = provider.GetRequiredKeyedService<IInboxStore>(_t1);
        var message = AMessage();

        // Act
        await store.AddAsync(message, Ct);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal(((Exception?)null, 1201), (record.Exception, record.Id.Id));
        _ = inner.Received(1).AddAsync(message, Ct);
    }

    [Theory]
    [MemberData(nameof(ManagementMembers))]
    public async Task ManagementMember_StoreErrorWithAnException_LogsTheException(string member)
    {
        // Arrange
        var expected = AStoreErrorWithAnException();
        var inner = AManagedStore(expected);
        await using var provider = BuildWith(inner);
        var store = provider.GetRequiredKeyedService<IInboxStore>(_t1);
        Guid[] ids = [Guid.NewGuid()];

        // Act
        await CallAsync(store, member, ids);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal(
            (expected.Exception, LogLevel.Warning, 1215, expected.Message),
            (record.Exception, record.Level, record.Id.Id, record.GetStructuredStateValue("ErrorMessage")));
        AssertForwardedOnce(inner, member, ids);
    }

    [Theory]
    [MemberData(nameof(ManagementMembers))]
    public async Task ManagementMember_StoreErrorWithNoException_LogsNoException(string member)
    {
        // Arrange
        var inner = AManagedStore(new Failure(FailureTypes.Unavailable, "SqliteException (19)"));
        await using var provider = BuildWith(inner);
        var store = provider.GetRequiredKeyedService<IInboxStore>(_t1);
        Guid[] ids = [Guid.NewGuid()];

        // Act
        await CallAsync(store, member, ids);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal(((Exception?)null, 1215), (record.Exception, record.Id.Id));
        AssertForwardedOnce(inner, member, ids);
    }

    private static Failure AStoreErrorWithAnException() =>
        new(FailureTypes.Unavailable, "SqliteException (19)", new InvalidOperationException("The text of the provider."));

    private static async Task<Failure?> CallAsync(IInboxStore store, string member, Guid[] ids) => member switch
    {
        nameof(IInboxStore.QueryAsync) => (await store.QueryAsync(new InboxQuery {  }, Ct)).Failure,
        nameof(IInboxStore.GetAsync) => (await store.GetAsync(ids[0], Ct)).Failure,
        nameof(IInboxStore.CountAsync) => (await store.CountAsync(new TrafficQuery {  }, Ct)).Failure,
        nameof(IInboxStore.RetryAsync) => (await store.RetryAsync(ids, TestMessages.CreatedAtUtc, 3, Ct)).Failure,
        _ => (await store.CancelAsync(ids, TestMessages.CreatedAtUtc, Ct)).Failure,
    };

    /// <summary>Asserts that the wrapper called the member of <see cref="CallAsync"/> on the inner store one time with the same arguments, and no other member.</summary>
    private static void AssertForwardedOnce(IInboxStore inner, string member, Guid[] ids)
    {
        Assert.Single(inner.ReceivedCalls());
        switch (member)
        {
            case nameof(IInboxStore.QueryAsync):
                _ = inner.Received(1).QueryAsync(new InboxQuery {  }, Ct);
                break;
            case nameof(IInboxStore.GetAsync):
                _ = inner.Received(1).GetAsync(ids[0], Ct);
                break;
            case nameof(IInboxStore.CountAsync):
                _ = inner.Received(1).CountAsync(new TrafficQuery {  }, Ct);
                break;
            case nameof(IInboxStore.RetryAsync):
                _ = inner.Received(1).RetryAsync(ids, TestMessages.CreatedAtUtc, 3, Ct);
                break;
            default:
                _ = inner.Received(1).CancelAsync(ids, TestMessages.CreatedAtUtc, Ct);
                break;
        }
    }

    private static IInboxStore AManagedStore(Failure? error)
    {
        var store = Substitute.For<IInboxStore>();
        store.QueryAsync(default!, default).ReturnsForAnyArgs(ValueTask.FromResult(error is null
            ? FailureOr<MessagePage<ReceivedMessageSummary>>.ForValue(new MessagePage<ReceivedMessageSummary>([], Next: null))
            : FailureOr<MessagePage<ReceivedMessageSummary>>.ForFailure(error)));
        store.GetAsync(default, default).ReturnsForAnyArgs(ValueTask.FromResult(
            error is null ? FailureOr<ReceivedMessage?>.ForValue(null) : FailureOr<ReceivedMessage?>.ForFailure(error)));
        store.CountAsync(default!, default).ReturnsForAnyArgs(ValueTask.FromResult(error is null
            ? FailureOr<IReadOnlyList<MessageCount>>.ForValue([])
            : FailureOr<IReadOnlyList<MessageCount>>.ForFailure(error)));
        var changed = ValueTask.FromResult(error is null ? FailureOr<int>.ForValue(0) : FailureOr<int>.ForFailure(error));
        store.RetryAsync(default!, default, default, default).ReturnsForAnyArgs(changed);
        store.CancelAsync(default!, default, default).ReturnsForAnyArgs(changed);
        return store;
    }

    private static IInboxStore AStore(Failure? error)
    {
        var store = Substitute.For<IInboxStore>();
        store.AddAsync(default!, default).ReturnsForAnyArgs(ValueTask.FromResult(error));
        return store;
    }

    private static ReceivedMessage<TestEvent> AMessage() => TestMessages.AReceivedMessage(new TestEvent("text"), _t1.Tenant);

    private static ServiceProvider BuildWith(IInboxStore inner, bool enableLogging = true)
    {
        var services = TestHost.CreateServices();
        services.AddMsgHatch(o => o.EnableLogging = enableLogging).UseInboxStore((_, _) => inner);
        return services.Build();
    }
}
