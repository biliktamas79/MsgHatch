using Microsoft.Extensions.Logging;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Inbox;
using MsgHatch.Tests.Unit.TestTypes;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace MsgHatch.Tests.Unit.Inbox;

/// <summary>The behavior of the inbox composite with a store for each tenant (D125, D173, section 4.5).</summary>
public sealed partial class TenantInboxDispatchStoreUnitTests
{
    [Fact]
    public async Task AddAsync_TenantStoresOfTwoKeys_WriteOnlyIntoTheStoreOfTheirKey()
    {
        // Arrange
        var ofT1 = AMessage(T1);
        var ofT2 = AMessage(T2);

        // Act
        await TenantStore(T1).AddAsync(ofT1, Ct);
        await TenantStore(T2).AddAsync(ofT2, Ct);

        // Assert
        Assert.Equal([[ofT1.Delivery.Id], [ofT2.Delivery.Id]], [IdsIn(Stores.InboxOf(T1)), IdsIn(Stores.InboxOf(T2))]);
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
        await Store.FailAsync(claimed, "failed", Now, nextTryAtUtc: null, Ct);
        await ClaimAsync();
        await TenantStore(T1).RetryAsync([message.Delivery.Id], Now, 1, Ct);

        // Act
        var result = await ClaimAsync();

        // Assert
        Assert.Equal(message.Delivery.Id, Assert.Single(result.Value.Messages).Delivery.Id);
    }

    [Fact]
    public async Task CompleteAsync_MessageOfATenant_GoesOnlyToTheStoreOfThatTenant()
    {
        // Arrange
        var message = await AddAsync(AMessage(T1));
        var claimed = Assert.Single((await ClaimAsync()).Value.Messages);

        // Act
        var error = await Store.CompleteAsync(claimed, Now, Ct);

        // Assert
        Assert.Equal(
            ((Failure?)null, DeliveryStatus.Done, 0),
            (error, Assert.Single(Stores.InboxOf(T1).GetMessages()).Delivery.Status, Stores.InboxOf(TenantKey.None).GetMessages().Count));
        Assert.Equal(message.Delivery.Id, claimed.Delivery.Id);
    }

    [Fact]
    public async Task FailAsync_NextTryBeforeTheLeaseEnd_GoesToTheStoreOfTheTenantAndAsksItAtTheNextTryTime()
    {
        // Arrange
        var message = await AddAsync(AMessage(T1));
        var claimed = Assert.Single((await ClaimAsync()).Value.Messages);
        var error = await Store.FailAsync(claimed, "busy", Now, Now.AddSeconds(5), Ct);
        Time.Advance(TimeSpan.FromSeconds(5));

        // Act
        var result = await ClaimAsync();

        // Assert
        Assert.Equal(((Failure?)null, message.Delivery.Id), (error, Assert.Single(result.Value.Messages).Delivery.Id));
    }

    [Fact]
    public async Task ClaimDueAsync_StoreOfATenantFails_SkipsItLogsItsTenantWithNoChannelAndClaimsTheOtherStores()
    {
        // Arrange
        var failing = Substitute.For<IInboxDispatchStore>();
        failing.ClaimDueAsync(default, default, default, Ct)
            .ReturnsForAnyArgs(ValueTask.FromResult<FailureOr<ClaimResult<ReceivedMessage>>>(new Failure(FailureTypes.SerializationFailed)));
        Stores.Listed.Add(T1.Tenant!.Value);
        Stores.InboxDispatchStores[T1] = failing;
        var ofT2 = await AddAsync(AMessage(T2));

        // Act
        var result = await ClaimAsync();

        // Assert
        var record = Assert.Single(Stores.Provider.LogRecords());
        Assert.Equal(ofT2.Delivery.Id, Assert.Single(result.Value.Messages).Delivery.Id);
        Assert.Equal(
            (1502, LogLevel.Error, "t1", (string?)null),
            (record.Id.Id, record.Level, record.GetStructuredStateValue("TenantId"), record.GetStructuredStateValue("Channel")));
        _ = failing.Received(1).ClaimDueAsync(10, Now, TimeSpan.FromSeconds(30), Ct);
    }

    private static Guid[] IdsIn(InMemoryInboxStore store) => [.. store.GetMessages().Select(static message => message.Delivery.Id)];

    [Fact]
    public async Task CheckHealthAsync_FailedStoreOfATenant_GivesItsError()
    {
        // Arrange
        Stores.Listed.UnionWith([T1.Tenant!.Value, T2.Tenant!.Value]);
        Stores.InboxDispatchStores[T1] = AStoreWhoseChecksGive(new Failure(FailureTypes.Unavailable));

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
        Stores.InboxDispatchStores[T1] = AStoreWhoseChecksGive(new Failure(FailureTypes.Unavailable), new Failure(FailureTypes.Unavailable));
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
        Stores.InboxDispatchStores[T1] = AStoreWhoseChecksGive(new Failure(FailureTypes.Unavailable), (Failure?)null);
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
        var throwing = Substitute.For<IInboxDispatchStore>();
        throwing.CheckHealthAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("secret@example.com"));
        Stores.Listed.Add(T1.Tenant!.Value);
        Stores.InboxDispatchStores[T1] = throwing;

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

    [Fact]
    public async Task ReleaseAsync_MessagesOfTwoTenantsAndOfNoTenant_CallsTheStoreOfEachKeyOneTimeWithOnlyItsMessages_D457()
    {
        // Arrange
        var t3 = TenantKey.For(new TenantId("t3"));
        Stores.Listed.UnionWith([T1.Tenant!.Value, T2.Tenant!.Value, t3.Tenant!.Value]);
        var (ofNone, ofT1, ofT2) = (AReleasingStore(1), AReleasingStore(1), AReleasingStore(2));
        var ofT3 = AReleasingStore(0);
        (Stores.InboxDispatchStores[TenantKey.None], Stores.InboxDispatchStores[T1]) = (ofNone, ofT1);
        (Stores.InboxDispatchStores[T2], Stores.InboxDispatchStores[t3]) = (ofT2, ofT3);
        var (first, second, third, fourth) = (AMessage(T2), AMessage(T1), AMessage(), AMessage(T2));

        // Act
        var released = await Store.ReleaseAsync([first, second, third, fourth], Now, Ct);

        // Assert
        Assert.Equal(4, released.Value);
        _ = ofT2.Received(1).ReleaseAsync(Arg.Is<IReadOnlyList<ReceivedMessage>>(own => own.Count == 2 && own[0] == first && own[1] == fourth), Now, Ct);
        _ = ofT1.Received(1).ReleaseAsync(Arg.Is<IReadOnlyList<ReceivedMessage>>(own => own.Count == 1 && own[0] == second), Now, Ct);
        _ = ofNone.Received(1).ReleaseAsync(Arg.Is<IReadOnlyList<ReceivedMessage>>(own => own.Count == 1 && own[0] == third), Now, Ct);
        _ = ofT3.DidNotReceiveWithAnyArgs().ReleaseAsync(default!, default, Ct);
    }

    [Fact]
    public async Task ReleaseAsync_StoreOfATenantFails_CallsTheOtherStoresAndGivesTheError_D457()
    {
        // Arrange
        var (failing, other) = (AReleasingStore(new Failure(FailureTypes.Unavailable)), AReleasingStore(1));
        (Stores.InboxDispatchStores[T1], Stores.InboxDispatchStores[T2]) = (failing, other);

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
        Stores.InboxDispatchStores[TenantKey.None] = ofNone;

        // Act
        var released = await Store.ReleaseAsync([], Now, Ct);

        // Assert
        Assert.Equal(0, released.Value);
        _ = ofNone.DidNotReceiveWithAnyArgs().ReleaseAsync(default!, default, Ct);
    }

    [Fact]
    public async Task ReleaseAsync_StoreOfTheFirstTenantDoesNotAnswer_CallsTheStoresOfTheOtherTenantsBeforeItAnswers_D465()
    {
        // Arrange
        var t3 = TenantKey.For(new TenantId("t3"));
        var firstAnswers = new TaskCompletionSource<FailureOr<int>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var silent = Substitute.For<IInboxDispatchStore>();
        silent.ReleaseAsync(default!, default, Ct).ReturnsForAnyArgs(new ValueTask<FailureOr<int>>(firstAnswers.Task));
        var (ofT2, ofT3) = (AStoreThatSignalsItsRelease(), AStoreThatSignalsItsRelease());
        (Stores.InboxDispatchStores[T1], Stores.InboxDispatchStores[T2], Stores.InboxDispatchStores[t3]) = (silent, ofT2.Store, ofT3.Store);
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
        var throwing = Substitute.For<IInboxDispatchStore>();
        throwing.ReleaseAsync(default!, default, Ct).ThrowsAsyncForAnyArgs(new IOException("disk"));
        var (ofT2, ofT3) = (AReleasingStore(1), AReleasingStore(1));
        (Stores.InboxDispatchStores[T1], Stores.InboxDispatchStores[T2], Stores.InboxDispatchStores[t3]) = (throwing, ofT2, ofT3);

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
        var cancelled = Substitute.For<IInboxDispatchStore>();
        cancelled.ClaimDueAsync(default, default, default, Ct).ReturnsForAnyArgs(ValueTask.FromResult<FailureOr<ClaimResult<ReceivedMessage>>>(new Failure(FailureTypes.OperationCancelled)));
        Stores.Listed.Add(T2.Tenant!.Value);
        Stores.InboxDispatchStores[T2] = cancelled;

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
        Stores.InboxDispatchStores[T2] = AStoreThatCancelsTheStopAtItsClaim(stop);

        // Act
        var result = await Store.ClaimDueAsync(10, Now, TimeSpan.FromSeconds(30), stop.Token);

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
        Stores.InboxDispatchStores[T1] = AStoreThatCancelsTheStopAtItsClaim(stop);

        // Act
        var exception = await Record.ExceptionAsync(() => Store.ClaimDueAsync(10, Now, TimeSpan.FromSeconds(30), stop.Token).AsTask());

        // Assert
        Assert.IsAssignableFrom<OperationCanceledException>(exception);
    }

    private static (IInboxDispatchStore Store, Task Called) AStoreThatSignalsItsRelease()
    {
        var called = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var store = Substitute.For<IInboxDispatchStore>();
        store.ReleaseAsync(default!, default, default).ReturnsForAnyArgs(_ =>
        {
            called.TrySetResult();
            return ValueTask.FromResult(FailureOr<int>.ForValue(1));
        });
        return (store, called.Task);
    }

    /// <summary>A store whose claim cancels the stop, and then gives the cancel of the stop token as an exception.</summary>
    private static IInboxDispatchStore AStoreThatCancelsTheStopAtItsClaim(CancellationTokenSource stop)
    {
        var store = Substitute.For<IInboxDispatchStore>();
        store.ClaimDueAsync(default, default, default, default).ReturnsForAnyArgs(_ =>
        {
            stop.Cancel();
            return ValueTask.FromCanceled<FailureOr<ClaimResult<ReceivedMessage>>>(stop.Token);
        });
        return store;
    }

    private static IInboxDispatchStore AReleasingStore(FailureOr<int> result)
    {
        var store = Substitute.For<IInboxDispatchStore>();
        store.ReleaseAsync(default!, default, default).ReturnsForAnyArgs(ValueTask.FromResult(result));
        return store;
    }

    private static IInboxDispatchStore AStoreWhoseChecksGive(Failure? first, params Failure?[] then)
    {
        var store = Substitute.For<IInboxDispatchStore>();
        store.CheckHealthAsync(default).ReturnsForAnyArgs(
            ValueTask.FromResult(first), [.. then.Select(static error => ValueTask.FromResult(error))]);
        return store;
    }
}
