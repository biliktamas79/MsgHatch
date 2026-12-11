using Microsoft.Extensions.Logging;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;
using MsgHatch.Domain.Outbox;
using MsgHatch.Tests.Unit.TestTypes;
using NSubstitute;
using NSubstitute.Core;
using NSubstitute.ExceptionExtensions;

namespace MsgHatch.Tests.Unit.Outbox;

/// <summary>The behavior of the outbox composite with a store for each tenant (D125, D173, section 4.5).</summary>
public sealed partial class TenantOutboxDispatchStoreUnitTests
{
    public static TheoryData<int, int> MaxPollIntervalRows => new()
    {
        { 29, 0 },
        { 30, 1 },
        { 31, 1 },
    };

    [Fact]
    public async Task AddAsync_TenantStoresOfTwoKeys_WriteOnlyIntoTheStoreOfTheirKey()
    {
        // Arrange
        var ofT1 = AMessage(T1);
        var ofT2 = AMessage(T2);

        // Act
        await TenantStore(T1).AddAsync([ofT1], Ct);
        await TenantStore(T2).AddAsync([ofT2], Ct);

        // Assert
        Assert.Equal([[ofT1.Delivery.Id], [ofT2.Delivery.Id]], [IdsIn(Stores.OutboxOf(T1)), IdsIn(Stores.OutboxOf(T2))]);
    }

    [Fact]
    public async Task ClaimDueAsync_MessagesOfTwoTenants_TakesTheTenantsInTurnFromTheOneAfterTheLastGiver()
    {
        // Arrange
        var firstOfT1 = await AddAsync(AMessage(T1));
        var secondOfT1 = await AddAsync(AMessage(T1));
        var firstOfT2 = await AddAsync(AMessage(T2));

        // Act
        var first = await ClaimAsync(maxCount: 1);
        var second = await ClaimAsync(maxCount: 1);
        var third = await ClaimAsync(maxCount: 1);

        // Assert
        Assert.Equal(
            [firstOfT1.Delivery.Id, firstOfT2.Delivery.Id, secondOfT1.Delivery.Id],
            first.Value.Messages.Concat(second.Value.Messages).Concat(third.Value.Messages).Select(static message => message.Delivery.Id));
    }

    [Fact]
    public async Task ClaimDueAsync_LastGiverThatTheSourceNoLongerGives_StartsTheTurnAtTheFirstTenant()
    {
        // Arrange
        var t3 = TenantKey.For(new TenantId("t3"));
        await AddAsync(AMessage(T1));
        var ofT2 = await AddAsync(AMessage(T2));
        await AddAsync(AMessage(t3));
        await ClaimAsync(maxCount: 1);
        Stores.Unlisted.Add(T1.Tenant!.Value);

        // Act
        var result = await ClaimAsync(maxCount: 1);

        // Assert
        Assert.Equal(ofT2.Delivery.Id, Assert.Single(result.Value.Messages).Delivery.Id);
    }

    [Fact]
    public async Task ClaimDueAsync_TenantThatGaveNoMessage_DoesNotMoveTheTurn()
    {
        // Arrange
        await AddAsync(AMessage(T1));
        await AddAsync(AMessage(T2, nextTryAtUtc: Now.AddMinutes(1)));
        await ClaimAsync();
        await AddAsync(AMessage(T1));
        var ofT2 = await AddAsync(AMessage(T2));

        // Act
        var result = await ClaimAsync(maxCount: 1);

        // Assert
        Assert.Equal(ofT2.Delivery.Id, Assert.Single(result.Value.Messages).Delivery.Id);
    }

    [Fact]
    public async Task ClaimDueAsync_MaxCountMessagesFromTheFirstTenant_AsksNoOtherTenantAndGivesNowAsTheNextDueTime()
    {
        // Arrange
        var ofT1 = await AddAsync(AMessage(T1));
        await AddAsync(AMessage(T2, nextTryAtUtc: Now.AddSeconds(10)));

        // Act
        var result = await ClaimAsync(maxCount: 1);

        // Assert
        Assert.Equal((ofT1.Delivery.Id, (DateTime?)Now), (Assert.Single(result.Value.Messages).Delivery.Id, result.Value.NextDueAtUtc));
        Assert.Empty(Stores.Provider.LogRecords());
    }

    [Fact]
    public async Task ClaimDueAsync_PendingMessagesInThreeStores_GivesTheEarliestNextDueTimeOfAllStores()
    {
        // Arrange
        var earliest = Now.AddSeconds(5);
        await AddAsync(AMessage(TenantKey.None, nextTryAtUtc: Now.AddSeconds(20)));
        await AddAsync(AMessage(T1, nextTryAtUtc: Now.AddSeconds(10)));
        await AddAsync(AMessage(T2, nextTryAtUtc: earliest));

        // Act
        var result = await ClaimAsync();

        // Assert
        Assert.Equal((0, (DateTime?)earliest), (result.Value.Messages.Count, result.Value.NextDueAtUtc));
    }

    [Fact]
    public async Task ClaimDueAsync_TenantWithNoDueMessage_IsNotAskedBeforeItsNextDueTime()
    {
        // Arrange
        var nextDue = Now.AddSeconds(10);
        await AddAsync(AMessage(T1, nextTryAtUtc: nextDue));
        await ClaimAsync();
        await Stores.OutboxOf(T1).For(T1).AddAsync([AMessage(T1)], Ct);
        Time.Advance(TimeSpan.FromSeconds(5));

        // Act
        var result = await ClaimAsync();

        // Assert
        Assert.Equal((0, (DateTime?)nextDue), (result.Value.Messages.Count, result.Value.NextDueAtUtc));
    }

    [Fact]
    public async Task ClaimDueAsync_AfterAnAddThroughTheTenantStoreOfThatTenant_AsksTheTenantAgain()
    {
        // Arrange
        await AddAsync(AMessage(T1, nextTryAtUtc: Now.AddMinutes(1)));
        await ClaimAsync();
        var added = await AddAsync(AMessage(T1));

        // Act
        var result = await ClaimAsync();

        // Assert
        Assert.Equal(added.Delivery.Id, Assert.Single(result.Value.Messages).Delivery.Id);
    }

    [Fact]
    public async Task ClaimDueAsync_AfterARetryThroughTheTenantStoreOfThatTenant_AsksTheTenantAgain()
    {
        // Arrange
        var message = await AddAsync(AMessage(T1));
        var claimed = Assert.Single((await ClaimAsync()).Value.Messages);
        await Store.RecordTryAsync(claimed, ATry(claimed, PublishOutcome.PermanentError), nextTryAtUtc: null, Ct);
        await ClaimAsync();
        await TenantStore(T1).RetryAsync([message.Delivery.Id], Now, 1, Ct);

        // Act
        var result = await ClaimAsync();

        // Assert
        Assert.Equal(message.Delivery.Id, Assert.Single(result.Value.Messages).Delivery.Id);
    }

    [Theory]
    [MemberData(nameof(MaxPollIntervalRows))]
    public async Task ClaimDueAsync_MessageThatAnotherStoreInstanceAdds_IsFoundAfterMaxPollInterval(int seconds, int expected)
    {
        // Arrange
        Stores.Listed.Add(T1.Tenant!.Value);
        await ClaimAsync();
        await Stores.OutboxOf(T1).For(T1).AddAsync([AMessage(T1)], Ct);
        Time.Advance(TimeSpan.FromSeconds(seconds));

        // Act
        var result = await ClaimAsync();

        // Assert
        Assert.Equal(expected, result.Value.Messages.Count);
    }

    [Fact]
    public async Task ClaimDueAsync_AddThroughTheTenantStoreWhileTheClaimAsksTheTenant_AsksTheTenantAgainInTheNextClaim()
    {
        // Arrange
        var added = AMessage(T1);
        var inner = Stores.OutboxOf(T1);
        var store = Substitute.For<IOutboxDispatchStore>();
        store.ClaimDueAsync(default, default, default, default, Ct).ReturnsForAnyArgs(ClaimThenAddAsync);
        Stores.OutboxDispatchStores[T1] = store;
        await ClaimAsync();

        // Act
        var result = await ClaimAsync();

        // Assert
        Assert.Equal(added.Delivery.Id, Assert.Single(result.Value.Messages).Delivery.Id);
        _ = store.Received(2).ClaimDueAsync(TestChannel.Id, 10, Now, TimeSpan.FromSeconds(30), Ct);

        async ValueTask<FailureOr<ClaimResult<OutgoingMessage>>> ClaimThenAddAsync(CallInfo call)
        {
            var claim = await inner.ClaimDueAsync(call.ArgAt<ChannelId>(0), call.ArgAt<int>(1), call.ArgAt<DateTime>(2), call.ArgAt<TimeSpan>(3), Ct);
            await TenantStore(T1).AddAsync([added], Ct);
            return claim;
        }
    }

    [Fact]
    public async Task RecordTryAsync_MessageOfATenant_GoesOnlyToTheStoreOfThatTenant()
    {
        // Arrange
        await AddAsync(AMessage(T1));
        var claimed = Assert.Single((await ClaimAsync()).Value.Messages);

        // Act
        var error = await Store.RecordTryAsync(claimed, ATry(claimed, PublishOutcome.Succeeded), nextTryAtUtc: null, Ct);

        // Assert
        Assert.Equal(((Failure?)null, 1, 0), (error, Stores.OutboxOf(T1).GetTries(claimed.Delivery.Id).Count, Stores.OutboxOf(TenantKey.None).GetMessages().Count));
    }

    [Fact]
    public async Task RecordTryAsync_NextTryBeforeTheLeaseEnd_AsksTheTenantAtTheNextTryTime()
    {
        // Arrange
        var message = await AddAsync(AMessage(T1));
        var claimed = Assert.Single((await ClaimAsync()).Value.Messages);
        await Store.RecordTryAsync(claimed, ATry(claimed, PublishOutcome.TransientError), Now.AddSeconds(5), Ct);
        Time.Advance(TimeSpan.FromSeconds(5));

        // Act
        var result = await ClaimAsync();

        // Assert
        Assert.Equal(message.Delivery.Id, Assert.Single(result.Value.Messages).Delivery.Id);
    }

    [Fact]
    public async Task ClaimDueAsync_DownStateInTheStoreOfNoTenant_ReturnsTheStateAndClaimsNoMessageOfATenant()
    {
        // Arrange
        var message = await AddAsync(AMessage(T1));
        var down = new ChannelDown
        {
            Channel = TestChannel.Id,
            Reason = ChannelDownReason.Operator,
            SinceUtc = Now,
            NextCheckAtUtc = null,
            ErrorCode = null,
            ErrorName = null,
            Note = "maintenance",
        };
        await Store.SetChannelDownAsync(down, Ct);

        // Act
        var result = await ClaimAsync();

        // Assert
        Assert.Equal((down, 0, (DateTime?)null), (result.Value.Down, result.Value.Messages.Count, (await StoredAsync(message.Delivery.Id)).Delivery.LeaseUntilUtc));
        Assert.Equal(
            [[down], []],
            [(await Stores.OutboxOf(TenantKey.None).GetDownChannelsAsync(Ct)).Value, (await Stores.OutboxOf(T1).GetDownChannelsAsync(Ct)).Value]);
    }

    [Fact]
    public async Task SetChannelDownAsync_Composite_AddsTheRowOnlyInTheStoreOfNoTenant()
    {
        // Arrange
        var down = new ChannelDown
        {
            Channel = TestChannel.Id,
            Reason = ChannelDownReason.Operator,
            SinceUtc = Now,
            NextCheckAtUtc = null,
            ErrorCode = null,
            ErrorName = null,
            Note = "maintenance",
        };

        // Act
        await Store.SetChannelDownAsync(down, Ct);

        // Assert
        Assert.Equal(
            [[down], [down], []],
            [
                (await Store.GetChannelStatesAsync(Now, Ct)).Value.Select(static row => row.ToDown()),
                (await Stores.OutboxOf(TenantKey.None).GetChannelStatesAsync(Now, Ct)).Value.Select(static row => row.ToDown()),
                (await Stores.OutboxOf(T1).GetChannelStatesAsync(Now, Ct)).Value.Select(static row => row.ToDown()),
            ]);
    }

    [Fact]
    public async Task ClaimDueAsync_StoreOfATenantFails_SkipsItLogsItsTenantAndClaimsTheOtherStores()
    {
        // Arrange
        Stores.Listed.Add(T1.Tenant!.Value);
        var failing = AStoreThatFails(new Failure(FailureTypes.Unavailable));
        Stores.OutboxDispatchStores[T1] = failing;
        var ofT2 = await AddAsync(AMessage(T2));

        // Act
        var result = await ClaimAsync();

        // Assert
        var record = Assert.Single(Stores.Provider.LogRecords());
        Assert.Equal(ofT2.Delivery.Id, Assert.Single(result.Value.Messages).Delivery.Id);
        Assert.Equal(
            (1502, LogLevel.Warning, "t1", "Test"),
            (record.Id.Id, record.Level, record.GetStructuredStateValue("TenantId"), record.GetStructuredStateValue("Channel")));
        _ = failing.Received(1).ClaimDueAsync(TestChannel.Id, 10, Now, TimeSpan.FromSeconds(30), Ct);
    }

    [Fact]
    public async Task ClaimDueAsync_StoreOfATenantThrows_SkipsItLogsItsTenantAndClaimsTheOtherStores_A10()
    {
        // Arrange
        Stores.Listed.Add(T1.Tenant!.Value);
        var throwing = Substitute.For<IOutboxDispatchStore>();
        throwing.ClaimDueAsync(default, default, default, default, Ct).ThrowsAsyncForAnyArgs(new IOException("disk"));
        Stores.OutboxDispatchStores[T1] = throwing;
        var ofT2 = await AddAsync(AMessage(T2));

        // Act
        var result = await ClaimAsync();

        // Assert
        var record = Assert.Single(Stores.Provider.LogRecords());
        Assert.Equal(ofT2.Delivery.Id, Assert.Single(result.Value.Messages).Delivery.Id);
        Assert.Equal(
            (1502, LogLevel.Warning, "t1", "500"),
            (record.Id.Id, record.Level, record.GetStructuredStateValue("TenantId"), record.GetStructuredStateValue("ErrorCode")));
    }

    [Fact]
    public async Task ClaimDueAsync_StoreOfNoTenantFails_ReturnsItsErrorAndAsksNoTenant()
    {
        // Arrange
        var failing = AStoreThatFails(new Failure(FailureTypes.Unavailable));
        Stores.OutboxDispatchStores[TenantKey.None] = failing;
        var message = await AddAsync(AMessage(T2));

        // Act
        var result = await ClaimAsync();

        // Assert
        Assert.Equal((FailureTypes.Unavailable, (DateTime?)null), (result.Failure?.Type, (await StoredAsync(message.Delivery.Id)).Delivery.LeaseUntilUtc));
        _ = failing.Received(1).ClaimDueAsync(TestChannel.Id, 10, Now, TimeSpan.FromSeconds(30), Ct);
    }

    [Fact]
    public async Task ClaimDueAsync_StoreOfATenantIsCancelled_ReturnsOperationCancelled()
    {
        // Arrange
        Stores.Listed.Add(T1.Tenant!.Value);
        var failing = AStoreThatFails(new Failure(FailureTypes.OperationCancelled));
        Stores.OutboxDispatchStores[T1] = failing;
        await AddAsync(AMessage(T2));

        // Act
        var result = await ClaimAsync();

        // Assert
        Assert.Equal(FailureTypes.OperationCancelled, result.Failure?.Type);
        _ = failing.Received(1).ClaimDueAsync(TestChannel.Id, 10, Now, TimeSpan.FromSeconds(30), Ct);
    }

    [Fact]
    public async Task ClaimDueAsync_TenantSourceFails_ReturnsItsErrorAndClaimsNoMessage()
    {
        // Arrange
        var message = await AddAsync(AMessage(TenantKey.None));
        Stores.TenantsError = new Failure(FailureTypes.Unavailable);

        // Act
        var result = await ClaimAsync();

        // Assert
        Assert.Equal((FailureTypes.Unavailable, (DateTime?)null), (result.Failure?.Type, (await StoredAsync(message.Delivery.Id)).Delivery.LeaseUntilUtc));
    }

    [Fact]
    public async Task CountAsync_TenantSourceFails_ReturnsItsError()
    {
        // Arrange
        Stores.TenantsError = new Failure(FailureTypes.Unavailable);

        // Act
        var result = await Store.CountAsync(new TrafficQuery {  }, Ct);

        // Assert
        Assert.Equal(FailureTypes.Unavailable, result.Failure?.Type);
    }

    [Fact]
    public async Task DeleteTestDataAsync_TenantSourceFails_ReturnsItsErrorAndDeletesNothing()
    {
        // Arrange
        var message = await AddAsync(AMessage(TenantKey.None, flags: MessageFlags.Test));
        Stores.TenantsError = new Failure(FailureTypes.Unavailable);

        // Act
        var result = await Store.DeleteTestDataAsync(Ct);

        // Assert
        Assert.Equal((FailureTypes.Unavailable, message.Delivery.Id), (result.Failure?.Type, (await StoredAsync(message.Delivery.Id)).Delivery.Id));
    }

    [Fact]
    public async Task CountAsync_StoreOfATenantFails_ReturnsItsError()
    {
        // Arrange
        Stores.Listed.Add(T1.Tenant!.Value);
        var failing = AStoreThatFails(new Failure(FailureTypes.Unavailable));
        Stores.OutboxDispatchStores[T1] = failing;

        // Act
        var result = await Store.CountAsync(new TrafficQuery {  }, Ct);

        // Assert
        Assert.Equal(FailureTypes.Unavailable, result.Failure?.Type);
        _ = failing.Received(1).CountAsync(new TrafficQuery {  }, Ct);
    }

    [Fact]
    public async Task PurgeAsync_StoreOfATenantFails_ReturnsItsError()
    {
        // Arrange
        Stores.Listed.Add(T1.Tenant!.Value);
        var failing = AStoreThatFails(new Failure(FailureTypes.Unavailable));
        Stores.OutboxDispatchStores[T1] = failing;

        // Act
        var result = await Store.PurgeAsync(Now, 10, Ct);

        // Assert
        Assert.Equal(FailureTypes.Unavailable, result.Failure?.Type);
        _ = failing.Received(1).PurgeAsync(Now, 10, Ct);
    }

    [Fact]
    public async Task ReleaseAsync_MessagesOfTwoTenantsAndOfNoTenant_CallsTheStoreOfEachKeyOneTimeWithOnlyItsMessages_D457()
    {
        // Arrange
        var t3 = TenantKey.For(new TenantId("t3"));
        Stores.Listed.UnionWith([T1.Tenant!.Value, T2.Tenant!.Value, t3.Tenant!.Value]);
        var (ofNone, ofT1, ofT2) = (AReleasingStore(1), AReleasingStore(1), AReleasingStore(2));
        var ofT3 = AReleasingStore(0);
        (Stores.OutboxDispatchStores[TenantKey.None], Stores.OutboxDispatchStores[T1]) = (ofNone, ofT1);
        (Stores.OutboxDispatchStores[T2], Stores.OutboxDispatchStores[t3]) = (ofT2, ofT3);
        var (first, second, third, fourth) = (AMessage(T2), AMessage(T1), AMessage(), AMessage(T2));

        // Act
        var released = await Store.ReleaseAsync([first, second, third, fourth], Now, Ct);

        // Assert
        Assert.Equal(4, released.Value);
        _ = ofT2.Received(1).ReleaseAsync(Arg.Is<IReadOnlyList<OutgoingMessage>>(own => own.Count == 2 && own[0] == first && own[1] == fourth), Now, Ct);
        _ = ofT1.Received(1).ReleaseAsync(Arg.Is<IReadOnlyList<OutgoingMessage>>(own => own.Count == 1 && own[0] == second), Now, Ct);
        _ = ofNone.Received(1).ReleaseAsync(Arg.Is<IReadOnlyList<OutgoingMessage>>(own => own.Count == 1 && own[0] == third), Now, Ct);
        _ = ofT3.DidNotReceiveWithAnyArgs().ReleaseAsync(default!, default, Ct);
    }

    [Fact]
    public async Task ReleaseAsync_StoreOfATenantFails_CallsTheOtherStoresAndGivesTheError_D457()
    {
        // Arrange
        var (failing, other) = (AReleasingStore(new Failure(FailureTypes.Unavailable)), AReleasingStore(1));
        (Stores.OutboxDispatchStores[T1], Stores.OutboxDispatchStores[T2]) = (failing, other);

        // Act
        var released = await Store.ReleaseAsync([AMessage(T1), AMessage(T2)], Now, Ct);

        // Assert
        Assert.Equal(FailureTypes.Unavailable, released.Failure?.Type);
        _ = other.ReceivedWithAnyArgs(1).ReleaseAsync(default!, default, Ct);
    }

    [Fact]
    public async Task ClaimDueAsync_AfterAReleaseOfAMessageOfThatTenant_AsksTheTenantAgain_D457()
    {
        // Arrange
        var message = await AddAsync(AMessage(T1));
        var claimed = Assert.Single((await ClaimAsync()).Value.Messages);
        await Store.ReleaseAsync([claimed], Now, Ct);

        // Act
        var result = await ClaimAsync();

        // Assert
        Assert.Equal(message.Delivery.Id, Assert.Single(result.Value.Messages).Delivery.Id);
    }

    [Fact]
    public async Task ReleaseAsync_EmptyList_CallsNoStore_D457()
    {
        // Arrange
        var ofNone = AReleasingStore(0);
        Stores.OutboxDispatchStores[TenantKey.None] = ofNone;

        // Act
        var released = await Store.ReleaseAsync([], Now, Ct);

        // Assert
        Assert.Equal(0, released.Value);
        _ = ofNone.DidNotReceiveWithAnyArgs().ReleaseAsync(default!, default, Ct);
    }

    private static Guid[] IdsIn(InMemoryOutboxStore store) => [.. store.GetMessages().Select(static message => message.Delivery.Id)];

    [Fact]
    public async Task ReleaseAsync_StoreOfTheFirstTenantDoesNotAnswer_CallsTheStoresOfTheOtherTenantsBeforeItAnswers_D465()
    {
        // Arrange
        var t3 = TenantKey.For(new TenantId("t3"));
        var firstAnswers = new TaskCompletionSource<FailureOr<int>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var silent = Substitute.For<IOutboxDispatchStore>();
        silent.ReleaseAsync(default!, default, Ct).ReturnsForAnyArgs(new ValueTask<FailureOr<int>>(firstAnswers.Task));
        var (ofT2, ofT3) = (AStoreThatSignalsItsRelease(), AStoreThatSignalsItsRelease());
        (Stores.OutboxDispatchStores[T1], Stores.OutboxDispatchStores[T2], Stores.OutboxDispatchStores[t3]) = (silent, ofT2.Store, ofT3.Store);
        var releasing = Store.ReleaseAsync([AMessage(T1), AMessage(T2), AMessage(t3)], Now, Ct).AsTask();

        // Act
        await Task.WhenAll(ofT2.Called, ofT3.Called).WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);
        firstAnswers.SetResult(1);

        // Assert
        var released = await releasing.WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);
        Assert.Equal(3, released.Value);
    }

    [Fact]
    public async Task ReleaseAsync_StoreOfATenantThrows_ReleasesInTheOtherStoresAndGivesErrorsException_D465()
    {
        // Arrange
        var t3 = TenantKey.For(new TenantId("t3"));
        var throwing = Substitute.For<IOutboxDispatchStore>();
        throwing.ReleaseAsync(default!, default, Ct).ThrowsAsyncForAnyArgs(new IOException("disk"));
        var (ofT2, ofT3) = (AReleasingStore(1), AReleasingStore(1));
        (Stores.OutboxDispatchStores[T1], Stores.OutboxDispatchStores[T2], Stores.OutboxDispatchStores[t3]) = (throwing, ofT2, ofT3);

        // Act
        var released = await Store.ReleaseAsync([AMessage(T1), AMessage(T2), AMessage(t3)], Now, Ct);

        // Assert
        Assert.Equal(FailureTypes.Exception, released.Failure?.Type);
        _ = ofT2.ReceivedWithAnyArgs(1).ReleaseAsync(default!, default, Ct);
        _ = ofT3.ReceivedWithAnyArgs(1).ReleaseAsync(default!, default, Ct);
    }

    [Fact]
    public async Task ClaimDueAsync_StoreOfTheSecondTenantGivesOperationCancelled_GivesTheMessagesOfTheFirstTenantWithNoError_D465()
    {
        // Arrange
        var ofT1 = await AddAsync(AMessage(T1));
        var cancelled = Substitute.For<IOutboxDispatchStore>();
        cancelled.ClaimDueAsync(default, default, default, default, Ct).ReturnsForAnyArgs(ValueTask.FromResult<FailureOr<ClaimResult<OutgoingMessage>>>(new Failure(FailureTypes.OperationCancelled)));
        Stores.Listed.Add(T2.Tenant!.Value);
        Stores.OutboxDispatchStores[T2] = cancelled;

        // Act
        var result = await ClaimAsync();

        // Assert
        Assert.Equal(ofT1.Delivery.Id, Assert.Single(result.Value.Messages).Delivery.Id);
    }

    [Fact]
    public async Task ClaimDueAsync_StoreOfTheSecondTenantThrowsTheCancelOfTheStop_GivesTheMessagesOfTheFirstTenantWithNoError_D465()
    {
        // Arrange
        var ofT1 = await AddAsync(AMessage(T1));
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        Stores.Listed.Add(T2.Tenant!.Value);
        Stores.OutboxDispatchStores[T2] = AStoreThatCancelsTheStopAtItsClaim(stop);

        // Act
        var result = await Store.ClaimDueAsync(TestChannel.Id, 10, Now, TimeSpan.FromSeconds(30), stop.Token);

        // Assert
        Assert.Equal(ofT1.Delivery.Id, Assert.Single(result.Value.Messages).Delivery.Id);
    }

    [Fact]
    public async Task ClaimDueAsync_StoreOfTheFirstTenantThrowsTheCancelOfTheStop_ThrowsTheCancel_D465()
    {
        // Arrange
        await AddAsync(AMessage(T2));
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        Stores.Listed.Add(T1.Tenant!.Value);
        Stores.OutboxDispatchStores[T1] = AStoreThatCancelsTheStopAtItsClaim(stop);

        // Act
        var exception = await Record.ExceptionAsync(() => Store.ClaimDueAsync(TestChannel.Id, 10, Now, TimeSpan.FromSeconds(30), stop.Token).AsTask());

        // Assert
        Assert.IsAssignableFrom<OperationCanceledException>(exception);
    }

    private static (IOutboxDispatchStore Store, Task Called) AStoreThatSignalsItsRelease()
    {
        var called = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var store = Substitute.For<IOutboxDispatchStore>();
        store.ReleaseAsync(default!, default, default).ReturnsForAnyArgs(_ =>
        {
            called.TrySetResult();
            return ValueTask.FromResult(FailureOr<int>.ForValue(1));
        });
        return (store, called.Task);
    }

    /// <summary>A store whose claim cancels the stop, and then gives the cancel of the stop token as an exception.</summary>
    private static IOutboxDispatchStore AStoreThatCancelsTheStopAtItsClaim(CancellationTokenSource stop)
    {
        var store = Substitute.For<IOutboxDispatchStore>();
        store.ClaimDueAsync(default, default, default, default, default).ReturnsForAnyArgs(_ =>
        {
            stop.Cancel();
            return ValueTask.FromCanceled<FailureOr<ClaimResult<OutgoingMessage>>>(stop.Token);
        });
        return store;
    }

    private static IOutboxDispatchStore AReleasingStore(FailureOr<int> result)
    {
        var store = Substitute.For<IOutboxDispatchStore>();
        store.ReleaseAsync(default!, default, default).ReturnsForAnyArgs(ValueTask.FromResult(result));
        return store;
    }

    private static IOutboxDispatchStore AStoreThatFails(Failure error)
    {
        var store = Substitute.For<IOutboxDispatchStore>();
        store.ClaimDueAsync(default, default, default, default, default)
            .ReturnsForAnyArgs(ValueTask.FromResult<FailureOr<ClaimResult<OutgoingMessage>>>(error));
        store.CountAsync(default!, default).ReturnsForAnyArgs(ValueTask.FromResult<FailureOr<IReadOnlyList<MessageCount>>>(error));
        store.PurgeAsync(default, default, default).ReturnsForAnyArgs(ValueTask.FromResult<FailureOr<int>>(error));
        return store;
    }

    private PublishTry ATry(OutgoingMessage message, PublishOutcome outcome) =>
        new()
        {
            OutgoingMessageId = message.Delivery.Id,
            TryNumber = message.Delivery.TryCount + 1,
            StartedAtUtc = Now,
            FinishedAtUtc = Now,
            Outcome = outcome,
            ProviderMessageId = null,
            ErrorCode = outcome == PublishOutcome.Succeeded ? null : 503,
            ErrorName = outcome == PublishOutcome.Succeeded ? null : "Unavailable",
            ErrorMessage = null,
        };

    [Fact]
    public async Task CheckHealthAsync_FailedStoreOfATenant_GivesItsError()
    {
        // Arrange
        Stores.Listed.UnionWith([T1.Tenant!.Value, T2.Tenant!.Value]);
        Stores.OutboxDispatchStores[T1] = AStoreWhoseChecksGive(new Failure(FailureTypes.Unavailable));

        // Act
        var error = await Store.CheckHealthAsync(Ct);

        // Assert
        Assert.Equal(FailureTypes.Unavailable, error?.Type);
    }

    [Fact]
    public async Task CheckHealthAsync_TwoChecksOfTheSameFailedStore_WritesTheEvent1505OneTimeWithTheTenant_D438()
    {
        // Arrange
        Stores.Listed.Add(T1.Tenant!.Value);
        Stores.OutboxDispatchStores[T1] = AStoreWhoseChecksGive(new Failure(FailureTypes.Unavailable), new Failure(FailureTypes.Unavailable));
        await Store.CheckHealthAsync(Ct);

        // Act
        await Store.CheckHealthAsync(Ct);

        // Assert
        var record = Assert.Single(Stores.Provider.LogRecords());
        Assert.Equal((1505, LogLevel.Warning, "t1"), (record.Id.Id, record.Level, record.GetStructuredStateValue("TenantId")));
    }

    [Fact]
    public async Task CheckHealthAsync_CheckAfterTheRecovery_WritesTheEvent1506WithTheTenant_D438()
    {
        // Arrange
        Stores.Listed.Add(T1.Tenant!.Value);
        Stores.OutboxDispatchStores[T1] = AStoreWhoseChecksGive(new Failure(FailureTypes.Unavailable), (Failure?)null);
        await Store.CheckHealthAsync(Ct);

        // Act
        var error = await Store.CheckHealthAsync(Ct);

        // Assert
        Assert.Null(error);
        Assert.Equal(
            [(1505, LogLevel.Warning, "t1"), (1506, LogLevel.Information, "t1")],
            Stores.Provider.LogRecords().Select(static record => (record.Id.Id, record.Level, record.GetStructuredStateValue("TenantId"))));
    }

    [Fact]
    public async Task CheckHealthAsync_StoreOfATenantThrows_GivesErrorsException_D368()
    {
        // Arrange
        var throwing = Substitute.For<IOutboxDispatchStore>();
        throwing.CheckHealthAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("secret@example.com"));
        Stores.Listed.Add(T1.Tenant!.Value);
        Stores.OutboxDispatchStores[T1] = throwing;

        // Act
        var error = await Store.CheckHealthAsync(Ct);

        // Assert
        Assert.Equal((FailureTypes.Exception, nameof(InvalidOperationException)), (error?.Type, error?.Message));
    }

    [Fact]
    public async Task CheckHealthAsync_TenantSourceFails_GivesItsError()
    {
        // Arrange
        Stores.TenantsError = new Failure(FailureTypes.RateLimited);

        // Act
        var error = await Store.CheckHealthAsync(Ct);

        // Assert
        Assert.Equal(FailureTypes.RateLimited, error?.Type);
    }

    private static IOutboxDispatchStore AStoreWhoseChecksGive(Failure? first, params Failure?[] then)
    {
        var store = Substitute.For<IOutboxDispatchStore>();
        store.CheckHealthAsync(default).ReturnsForAnyArgs(
            ValueTask.FromResult(first), [.. then.Select(static error => ValueTask.FromResult(error))]);
        return store;
    }
}
