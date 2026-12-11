using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;
using MsgHatch.Domain.Outbox;
using MsgHatch.Domain.Routing;
using MsgHatch.Tests.Unit.TestTypes;
using NSubstitute;

namespace MsgHatch.Tests.Unit.Outbox;

/// <summary>
/// The standard logging wrapper tests for <see cref="IOutboxDispatchStore"/>. It is not a tenant service, so it logs
/// the tenant of a message, where a member gets one.
/// </summary>
public sealed class OutboxDispatchStoreLoggingWrapperUnitTests
{
    [Fact]
    public async Task DeleteTestDataAsync_InnerCount_ReturnsTheCountUnchanged()
    {
        // Arrange
        const int count = 3;
        var inner = AStore(count);
        await using var provider = BuildWith(inner);
        var store = provider.GetRequiredService<IOutboxDispatchStore>();

        // Act
        var deleted = await store.DeleteTestDataAsync(TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(count, deleted.Value);
        _ = inner.Received(1).DeleteTestDataAsync(Ct);
    }

    [Fact]
    public async Task DeleteTestDataAsync_InnerError_ReturnsTheSameError()
    {
        // Arrange
        var expected = new Failure(FailureTypes.Unavailable);
        var inner = AStore(expected);
        await using var provider = BuildWith(inner);
        var store = provider.GetRequiredService<IOutboxDispatchStore>();

        // Act
        var deleted = await store.DeleteTestDataAsync(TestContext.Current.CancellationToken);

        // Assert
        Assert.Same(expected, deleted.Failure);
        _ = inner.Received(1).DeleteTestDataAsync(Ct);
    }

    [Fact]
    public async Task DeleteTestDataAsync_TransientError_LogsAWarningWithItsEventId()
    {
        // Arrange
        var inner = AStore(new Failure(FailureTypes.Unavailable));
        await using var provider = BuildWith(inner);
        var store = provider.GetRequiredService<IOutboxDispatchStore>();

        // Act
        await store.DeleteTestDataAsync(TestContext.Current.CancellationToken);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal((LogLevel.Warning, 1303), (record.Level, record.Id.Id));
        _ = inner.Received(1).DeleteTestDataAsync(Ct);
    }

    [Fact]
    public async Task DeleteTestDataAsync_PermanentError_LogsAnErrorWithItsEventId()
    {
        // Arrange
        var inner = AStore(new Failure(FailureTypes.ValidationFailed));
        await using var provider = BuildWith(inner);
        var store = provider.GetRequiredService<IOutboxDispatchStore>();

        // Act
        await store.DeleteTestDataAsync(TestContext.Current.CancellationToken);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal((LogLevel.Error, 1303), (record.Level, record.Id.Id));
        _ = inner.Received(1).DeleteTestDataAsync(Ct);
    }

    [Fact]
    public async Task UseOutboxDispatchStore_EnableLoggingFalse_RegistersNoLoggingWrapper()
    {
        // Arrange
        var inner = AStore(0);
        await using var provider = BuildWith(inner, enableLogging: false);

        // Act
        var store = provider.GetRequiredService<IOutboxDispatchStore>();

        // Assert
        Assert.Same(inner, store);
    }

    public static TheoryData<string, int> FailedEventRows => new()
    {
        { nameof(IOutboxDispatchStore.ClaimDueAsync), 1305 },
        { nameof(IOutboxDispatchStore.RecordTryAsync), 1307 },
        { nameof(IOutboxDispatchStore.GetDownChannelsAsync), 1309 },
        { nameof(IOutboxDispatchStore.SetChannelDownAsync), 1311 },
        { nameof(IOutboxDispatchStore.SetChannelUpAsync), 1311 },
        { nameof(IOutboxDispatchStore.TryStartChannelCheckAsync), 1311 },
        { nameof(IOutboxDispatchStore.GetChannelStatesAsync), 1321 },
        { nameof(IOutboxDispatchStore.CountAsync), 1317 },
        { nameof(IOutboxDispatchStore.PurgeAsync), 1317 },
        { nameof(IOutboxDispatchStore.ReleaseAsync), 1317 },
        { nameof(IOutboxDispatchStore.CheckHealthAsync), 1317 },
    };

    public static TheoryData<string, int> SucceededEventRows => new()
    {
        { nameof(IOutboxDispatchStore.ClaimDueAsync), 1304 },
        { nameof(IOutboxDispatchStore.RecordTryAsync), 1306 },
        { nameof(IOutboxDispatchStore.GetDownChannelsAsync), 1308 },
        { nameof(IOutboxDispatchStore.SetChannelDownAsync), 1310 },
        { nameof(IOutboxDispatchStore.SetChannelUpAsync), 1310 },
        { nameof(IOutboxDispatchStore.TryStartChannelCheckAsync), 1310 },
        { nameof(IOutboxDispatchStore.GetChannelStatesAsync), 1320 },
        { nameof(IOutboxDispatchStore.CountAsync), 1316 },
        { nameof(IOutboxDispatchStore.PurgeAsync), 1316 },
        { nameof(IOutboxDispatchStore.ReleaseAsync), 1316 },
        { nameof(IOutboxDispatchStore.CheckHealthAsync), 1316 },
    };

    [Theory]
    [MemberData(nameof(FailedEventRows))]
    public async Task Member_TransientError_ReturnsTheSameErrorAndLogsAWarningWithItsEventId(string member, int eventId)
    {
        // Arrange
        var expected = new Failure(FailureTypes.Unavailable);
        var inner = AStoreOf(expected);
        await using var provider = BuildWith(inner);
        var store = provider.GetRequiredService<IOutboxDispatchStore>();
        var message = TestMessages.AnOutgoingMessage();

        // Act
        var error = await CallAsync(store, member, message);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal((expected, LogLevel.Warning, eventId), (error, record.Level, record.Id.Id));
        AssertForwardedOnce(inner, member, message);
    }

    [Theory]
    [MemberData(nameof(FailedEventRows))]
    public async Task Member_PermanentError_LogsAnErrorWithItsEventId(string member, int eventId)
    {
        // Arrange
        var inner = AStoreOf(new Failure(FailureTypes.ValidationFailed));
        await using var provider = BuildWith(inner);
        var store = provider.GetRequiredService<IOutboxDispatchStore>();
        var message = TestMessages.AnOutgoingMessage();

        // Act
        await CallAsync(store, member, message);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal((LogLevel.Error, eventId), (record.Level, record.Id.Id));
        AssertForwardedOnce(inner, member, message);
    }

    [Theory]
    [MemberData(nameof(SucceededEventRows))]
    public async Task Member_Success_LogsADebugRecordWithItsEventId(string member, int eventId)
    {
        // Arrange
        var inner = AStoreOf(error: null);
        await using var provider = BuildWith(inner);
        var store = provider.GetRequiredService<IOutboxDispatchStore>();
        var message = TestMessages.AnOutgoingMessage();

        // Act
        var error = await CallAsync(store, member, message);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal(((Failure?)null, LogLevel.Debug, eventId), (error, record.Level, record.Id.Id));
        AssertForwardedOnce(inner, member, message);
    }

    [Fact]
    public async Task ClaimDueAsync_InnerResult_ReturnsTheResultUnchanged()
    {
        // Arrange
        var claimed = new ClaimResult<OutgoingMessage>([TestMessages.AnOutgoingMessage()], TestMessages.CreatedAtUtc);
        var inner = AStoreOf(error: null);
        inner.ClaimDueAsync(default, default, default, default, Ct)
            .ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<ClaimResult<OutgoingMessage>>.ForValue(claimed)));
        await using var provider = BuildWith(inner);
        var store = provider.GetRequiredService<IOutboxDispatchStore>();

        // Act
        var result = await store.ClaimDueAsync(TestChannel.Id, 1, TestMessages.CreatedAtUtc, TimeSpan.FromSeconds(30), Ct);

        // Assert
        Assert.Same(claimed, result.Value);
        _ = inner.Received(1).ClaimDueAsync(TestChannel.Id, 1, TestMessages.CreatedAtUtc, TimeSpan.FromSeconds(30), Ct);
    }

    [Fact]
    public async Task CountAsync_InnerRows_ReturnsTheRowsUnchanged()
    {
        // Arrange
        IReadOnlyList<MessageCount> rows =
        [
            new()
            {
                Type = new MessageType("TestEvent"),
                Channel = TestChannel.Id,
                Status = DeliveryStatus.Pending,
                Test = false,
                Count = 2,
                OldestDueAtUtc = TestMessages.CreatedAtUtc,
            },
            new()
            {
                Type = new MessageType("TestEvent"),
                Channel = TestChannel.Id,
                Status = DeliveryStatus.Done,
                Test = true,
                Count = 1,
                OldestDueAtUtc = null,
            },
        ];
        var inner = AStoreOf(error: null);
        inner.CountAsync(default!, Ct).ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<IReadOnlyList<MessageCount>>.ForValue(rows)));
        await using var provider = BuildWith(inner);
        var store = provider.GetRequiredService<IOutboxDispatchStore>();

        // Act
        var counts = await store.CountAsync(new TrafficQuery {  }, Ct);

        // Assert
        Assert.Same(rows, counts.Value);
        _ = inner.Received(1).CountAsync(new TrafficQuery {  }, Ct);
    }

    [Fact]
    public async Task PurgeAsync_InnerCount_ReturnsTheCountUnchanged()
    {
        // Arrange
        var inner = AStoreOf(error: null);
        inner.PurgeAsync(default, default, Ct).ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<int>.ForValue(7)));
        await using var provider = BuildWith(inner);
        var store = provider.GetRequiredService<IOutboxDispatchStore>();

        // Act
        var purged = await store.PurgeAsync(TestMessages.CreatedAtUtc, 10, Ct);

        // Assert
        Assert.Equal(7, purged.Value);
        _ = inner.Received(1).PurgeAsync(TestMessages.CreatedAtUtc, 10, Ct);
    }

    [Fact]
    public async Task ReleaseAsync_InnerCount_ReturnsTheCountAndLogsItWithTheOperation_D457()
    {
        // Arrange
        var inner = AStoreOf(error: null);
        inner.ReleaseAsync(default!, default, Ct).ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<int>.ForValue(3)));
        await using var provider = BuildWith(inner);
        var store = provider.GetRequiredService<IOutboxDispatchStore>();
        OutgoingMessage[] messages = [TestMessages.AnOutgoingMessage(), TestMessages.AnOutgoingMessage(), TestMessages.AnOutgoingMessage()];

        // Act
        var released = await store.ReleaseAsync(messages, TestMessages.CreatedAtUtc, Ct);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal(
            (3, nameof(IOutboxDispatchStore.ReleaseAsync), "3"),
            (released.Value, record.GetStructuredStateValue("Operation"), record.GetStructuredStateValue("Count")));
    }

    [Fact]
    public async Task RecordTryAsync_TestMessageOfATenant_LogsTheTenantAndTheTestFlagAndNoChannelAddress()
    {
        // Arrange
        var inner = AStoreOf(error: null);
        await using var provider = BuildWith(inner);
        var store = provider.GetRequiredService<IOutboxDispatchStore>();
        var message = TestMessages.AnOutgoingMessage(new TestEnvelope(_address), tenant: new TenantId("t1"), flags: MessageFlags.Test);

        // Act
        await store.RecordTryAsync(message, ATry(message), nextTryAtUtc: null, Ct);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal(("t1", "Test"), (record.GetStructuredStateValue("Tenant"), record.GetStructuredStateValue("MessageFlags")));
        Assert.False(record.ContainsText(_address));
        _ = inner.Received(1).RecordTryAsync(message, ATry(message), null, Ct);
    }

    [Fact]
    public async Task RecordTryAsync_SuccessForAUser_LogsTheReceivedMessageTheTypeAndTheTarget_D37()
    {
        // Arrange
        var inner = AStoreOf(error: null);
        await using var provider = BuildWith(inner);
        var store = provider.GetRequiredService<IOutboxDispatchStore>();
        var message = TestMessages.AnOutgoingMessage(targetKind: DeliveryTargetKind.User, targetId: "u7");

        // Act
        await store.RecordTryAsync(message, ATry(message), nextTryAtUtc: null, Ct);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal(
            (1306, message.SourceMessageId.ToString(), message.Type.Name, message.Target.Id, (string?)null),
            (record.Id.Id, record.GetStructuredStateValue("MessageId"), record.GetStructuredStateValue("MessageType"),
                record.GetStructuredStateValue("UserId"), record.GetStructuredStateValue("CompanyId")));
        _ = inner.Received(1).RecordTryAsync(message, ATry(message), null, Ct);
    }

    [Fact]
    public async Task RecordTryAsync_ErrorForACompany_LogsTheReceivedMessageTheTypeAndTheTarget_D37()
    {
        // Arrange
        var inner = AStoreOf(new Failure(FailureTypes.Unavailable));
        await using var provider = BuildWith(inner);
        var store = provider.GetRequiredService<IOutboxDispatchStore>();
        var message = TestMessages.AnOutgoingMessage(targetKind: DeliveryTargetKind.Company, targetId: "c7");

        // Act
        await store.RecordTryAsync(message, ATry(message), nextTryAtUtc: null, Ct);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal(
            (1307, message.SourceMessageId.ToString(), message.Type.Name, (string?)null, message.Target.Id),
            (record.Id.Id, record.GetStructuredStateValue("MessageId"), record.GetStructuredStateValue("MessageType"),
                record.GetStructuredStateValue("UserId"), record.GetStructuredStateValue("CompanyId")));
        _ = inner.Received(1).RecordTryAsync(message, ATry(message), null, Ct);
    }

    [Fact]
    public async Task SetChannelDownAsync_PauseWithANote_NoLogRecordContainsTheNote()
    {
        // Arrange
        const string note = "call client1@example.com";
        var inner = AStoreOf(error: null);
        await using var provider = BuildWith(inner);
        var store = provider.GetRequiredService<IOutboxDispatchStore>();

        // Act
        await store.SetChannelDownAsync(APause(note), Ct);

        // Assert
        Assert.False(Assert.Single(provider.LogRecords()).ContainsText(note));
        _ = inner.Received(1).SetChannelDownAsync(APause(note), Ct);
    }

    [Theory]
    [MemberData(nameof(FailedEventRows))]
    public async Task Member_StoreErrorWithAnException_LogsTheException(string member, int eventId)
    {
        // Arrange
        var expected = AStoreErrorWithAnException();
        var inner = AStoreOf(expected);
        await using var provider = BuildWith(inner);
        var store = provider.GetRequiredService<IOutboxDispatchStore>();
        var message = TestMessages.AnOutgoingMessage();

        // Act
        await CallAsync(store, member, message);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal(
            (expected.Exception, LogLevel.Warning, eventId, expected.Message),
            (record.Exception, record.Level, record.Id.Id, record.GetStructuredStateValue("ErrorMessage")));
        AssertForwardedOnce(inner, member, message);
    }

    [Theory]
    [MemberData(nameof(FailedEventRows))]
    public async Task Member_StoreErrorWithNoException_LogsNoException(string member, int eventId)
    {
        // Arrange
        var inner = AStoreOf(new Failure(FailureTypes.Unavailable, "SqliteException (19)"));
        await using var provider = BuildWith(inner);
        var store = provider.GetRequiredService<IOutboxDispatchStore>();
        var message = TestMessages.AnOutgoingMessage();

        // Act
        await CallAsync(store, member, message);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal(((Exception?)null, eventId), (record.Exception, record.Id.Id));
        AssertForwardedOnce(inner, member, message);
    }

    [Fact]
    public async Task DeleteTestDataAsync_StoreErrorWithAnException_LogsTheException()
    {
        // Arrange
        var expected = AStoreErrorWithAnException();
        var inner = AStore(expected);
        await using var provider = BuildWith(inner);
        var store = provider.GetRequiredService<IOutboxDispatchStore>();

        // Act
        await store.DeleteTestDataAsync(Ct);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal(
            (expected.Exception, LogLevel.Warning, 1303, expected.Message),
            (record.Exception, record.Level, record.Id.Id, record.GetStructuredStateValue("ErrorMessage")));
        _ = inner.Received(1).DeleteTestDataAsync(Ct);
    }

    [Fact]
    public async Task DeleteTestDataAsync_StoreErrorWithNoException_LogsNoException()
    {
        // Arrange
        var inner = AStore(new Failure(FailureTypes.Unavailable, "SqliteException (19)"));
        await using var provider = BuildWith(inner);
        var store = provider.GetRequiredService<IOutboxDispatchStore>();

        // Act
        await store.DeleteTestDataAsync(Ct);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal(((Exception?)null, 1303), (record.Exception, record.Id.Id));
        _ = inner.Received(1).DeleteTestDataAsync(Ct);
    }

    private const string _address = "client1@example.com";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Failure AStoreErrorWithAnException() =>
        new(FailureTypes.Unavailable, "SqliteException (19)", new InvalidOperationException("The text of the provider."));

    private static ChannelDown APause(string note) =>
        new()
        {
            Channel = TestChannel.Id,
            Reason = ChannelDownReason.Operator,
            SinceUtc = TestMessages.CreatedAtUtc,
            NextCheckAtUtc = null,
            ErrorCode = null,
            ErrorName = null,
            Note = note,
        };

    private static PublishTry ATry(OutgoingMessage message) =>
        new()
        {
            OutgoingMessageId = message.Delivery.Id,
            TryNumber = 1,
            StartedAtUtc = TestMessages.CreatedAtUtc,
            FinishedAtUtc = TestMessages.CreatedAtUtc,
            Outcome = PublishOutcome.Succeeded,
            ProviderMessageId = "provider-1",
            ErrorCode = null,
            ErrorName = null,
            ErrorMessage = null,
        };

    private static async Task<Failure?> CallAsync(IOutboxDispatchStore store, string member, OutgoingMessage message)
    {
        var now = TestMessages.CreatedAtUtc;
        return member switch
        {
            nameof(IOutboxDispatchStore.ClaimDueAsync) => (await store.ClaimDueAsync(TestChannel.Id, 1, now, TimeSpan.FromSeconds(30), Ct)).Failure,
            nameof(IOutboxDispatchStore.RecordTryAsync) => await store.RecordTryAsync(message, ATry(message), nextTryAtUtc: null, Ct),
            nameof(IOutboxDispatchStore.GetDownChannelsAsync) => (await store.GetDownChannelsAsync(Ct)).Failure,
            nameof(IOutboxDispatchStore.SetChannelDownAsync) => (await store.SetChannelDownAsync(APause("note"), Ct)).Failure,
            nameof(IOutboxDispatchStore.SetChannelUpAsync) => (await store.SetChannelUpAsync(TestChannel.Id, reason: null, now, Ct)).Failure,
            nameof(IOutboxDispatchStore.GetChannelStatesAsync) => (await store.GetChannelStatesAsync(now, Ct)).Failure,
            nameof(IOutboxDispatchStore.TryStartChannelCheckAsync) => (await store.TryStartChannelCheckAsync(TestChannel.Id, now, now.AddSeconds(30), Ct)).Failure,
            nameof(IOutboxDispatchStore.CountAsync) => (await store.CountAsync(new TrafficQuery {  }, Ct)).Failure,
            nameof(IOutboxDispatchStore.CheckHealthAsync) => await store.CheckHealthAsync(Ct),
            nameof(IOutboxDispatchStore.ReleaseAsync) => (await store.ReleaseAsync([message], now, Ct)).Failure,
            _ => (await store.PurgeAsync(now, 10, Ct)).Failure,
        };
    }

    /// <summary>Asserts that the wrapper called the member of <see cref="CallAsync"/> on the inner store one time with the same arguments, and no other member.</summary>
    private static void AssertForwardedOnce(IOutboxDispatchStore inner, string member, OutgoingMessage message)
    {
        var now = TestMessages.CreatedAtUtc;
        Assert.Single(inner.ReceivedCalls());
        switch (member)
        {
            case nameof(IOutboxDispatchStore.ClaimDueAsync):
                _ = inner.Received(1).ClaimDueAsync(TestChannel.Id, 1, now, TimeSpan.FromSeconds(30), Ct);
                break;
            case nameof(IOutboxDispatchStore.RecordTryAsync):
                _ = inner.Received(1).RecordTryAsync(message, ATry(message), null, Ct);
                break;
            case nameof(IOutboxDispatchStore.GetDownChannelsAsync):
                _ = inner.Received(1).GetDownChannelsAsync(Ct);
                break;
            case nameof(IOutboxDispatchStore.SetChannelDownAsync):
                _ = inner.Received(1).SetChannelDownAsync(APause("note"), Ct);
                break;
            case nameof(IOutboxDispatchStore.SetChannelUpAsync):
                _ = inner.Received(1).SetChannelUpAsync(TestChannel.Id, null, now, Ct);
                break;
            case nameof(IOutboxDispatchStore.GetChannelStatesAsync):
                _ = inner.Received(1).GetChannelStatesAsync(now, Ct);
                break;
            case nameof(IOutboxDispatchStore.TryStartChannelCheckAsync):
                _ = inner.Received(1).TryStartChannelCheckAsync(TestChannel.Id, now, now.AddSeconds(30), Ct);
                break;
            case nameof(IOutboxDispatchStore.CountAsync):
                _ = inner.Received(1).CountAsync(new TrafficQuery {  }, Ct);
                break;
            case nameof(IOutboxDispatchStore.CheckHealthAsync):
                _ = inner.Received(1).CheckHealthAsync(Ct);
                break;
            case nameof(IOutboxDispatchStore.ReleaseAsync):
                _ = inner.Received(1).ReleaseAsync(Arg.Is<IReadOnlyList<OutgoingMessage>>(messages => messages.Count == 1 && messages[0] == message), now, Ct);
                break;
            default:
                _ = inner.Received(1).PurgeAsync(now, 10, Ct);
                break;
        }
    }

    private static IOutboxDispatchStore AStoreOf(Failure? error)
    {
        var store = Substitute.For<IOutboxDispatchStore>();
        store.ClaimDueAsync(default, default, default, default, default).ReturnsForAnyArgs(ValueTask.FromResult(error is null
            ? FailureOr<ClaimResult<OutgoingMessage>>.ForValue(new ClaimResult<OutgoingMessage>([], null))
            : FailureOr<ClaimResult<OutgoingMessage>>.ForFailure(error)));
        store.RecordTryAsync(default!, default!, default, default).ReturnsForAnyArgs(ValueTask.FromResult(error));
        store.GetDownChannelsAsync(default).ReturnsForAnyArgs(ValueTask.FromResult(error is null
            ? FailureOr<IReadOnlyList<ChannelDown>>.ForValue([])
            : FailureOr<IReadOnlyList<ChannelDown>>.ForFailure(error)));
        var changed = ValueTask.FromResult(error is null ? FailureOr<bool>.ForValue(true) : FailureOr<bool>.ForFailure(error));
        store.SetChannelDownAsync(default!, default).ReturnsForAnyArgs(changed);
        store.SetChannelUpAsync(default, default, default, default).ReturnsForAnyArgs(changed);
        store.GetChannelStatesAsync(default, default).ReturnsForAnyArgs(ValueTask.FromResult(error is null
            ? FailureOr<IReadOnlyList<ChannelState>>.ForValue([])
            : FailureOr<IReadOnlyList<ChannelState>>.ForFailure(error)));
        store.TryStartChannelCheckAsync(default, default, default, default).ReturnsForAnyArgs(changed);
        store.CountAsync(default!, default).ReturnsForAnyArgs(ValueTask.FromResult(error is null
            ? FailureOr<IReadOnlyList<MessageCount>>.ForValue([])
            : FailureOr<IReadOnlyList<MessageCount>>.ForFailure(error)));
        store.PurgeAsync(default, default, default).ReturnsForAnyArgs(ValueTask.FromResult(
            error is null ? FailureOr<int>.ForValue(0) : FailureOr<int>.ForFailure(error)));
        store.ReleaseAsync(default!, default, default).ReturnsForAnyArgs(ValueTask.FromResult(
            error is null ? FailureOr<int>.ForValue(0) : FailureOr<int>.ForFailure(error)));
        store.CheckHealthAsync(default).ReturnsForAnyArgs(ValueTask.FromResult(error));
        return store;
    }

    private static IOutboxDispatchStore AStore(FailureOr<int> result)
    {
        var store = Substitute.For<IOutboxDispatchStore>();
        store.DeleteTestDataAsync(default).ReturnsForAnyArgs(ValueTask.FromResult(result));
        return store;
    }

    private static ServiceProvider BuildWith(IOutboxDispatchStore inner, bool enableLogging = true)
    {
        var services = TestHost.CreateServices();
        services.AddMsgHatch(o => o.EnableLogging = enableLogging).UseOutboxDispatchStore(_ => inner);
        return services.Build();
    }
}
