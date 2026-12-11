using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Tests.Unit.Contracts;

public abstract partial class InboxStoreTestsBase<TStore>
{
    /// <summary>A time after the lease of 30 seconds of <see cref="ClaimAsync"/>, with parts of a millisecond, so a store must keep the exact lease end.</summary>
    private static readonly TimeSpan _afterTheLease = TimeSpan.FromSeconds(31) + TimeSpan.FromTicks(1_234_567);

    [Fact]
    public async Task CompleteAsync_ClaimedMessage_MarksItDoneAddsATryAndEndsTheLease()
    {
        // Arrange
        var message = await AddAsync(AMessage(T1));
        var claimed = Assert.Single((await ClaimAsync()).Value.Messages);
        var triedAtUtc = Now.AddSeconds(1);

        // Act
        var error = await Store.CompleteAsync(claimed, triedAtUtc, Ct);

        // Assert
        Assert.Null(error);
        var delivery = (await StoredAsync(message)).Delivery;
        Assert.Equal(
            (DeliveryStatus.Done, 1, (DateTime?)triedAtUtc, (DateTime?)null),
            (delivery.Status, delivery.TryCount, delivery.LastTryAtUtc, delivery.LeaseUntilUtc));
    }

    [Fact]
    public async Task FailAsync_ClaimedMessageWithANextTryTime_KeepsItPendingUntilThatTime()
    {
        // Arrange
        var message = await AddAsync(AMessage(T1));
        var claimed = Assert.Single((await ClaimAsync()).Value.Messages);
        var (triedAtUtc, nextTryAtUtc) = (Now.AddSeconds(1), Now.AddMinutes(1));
        const string text = "RateLimited: Ősz-űr \"quoted\" <tag> & more";

        // Act
        var error = await Store.FailAsync(claimed, text, triedAtUtc, nextTryAtUtc, Ct);

        // Assert
        Assert.Null(error);
        var delivery = (await StoredAsync(message)).Delivery;
        Assert.Equal(
            (DeliveryStatus.Pending, 1, (DateTime?)triedAtUtc, nextTryAtUtc, (DateTime?)null, text),
            (delivery.Status, delivery.TryCount, delivery.LastTryAtUtc, delivery.NextTryAtUtc, delivery.LeaseUntilUtc, delivery.LastError));
    }

    [Fact]
    public async Task FailAsync_NoNextTryTime_FailsTheMessagePermanently()
    {
        // Arrange
        var message = await AddAsync(AMessage(T1));

        // Act
        await Store.FailAsync(message, "ValidationFailed", Now, nextTryAtUtc: null, Ct);

        // Assert
        Assert.Equal(DeliveryStatus.Failed, (await StoredAsync(message)).Delivery.Status);
    }

    [Fact]
    public async Task FailAsync_SameIdOfAnotherTenant_ChangesOnlyTheMessageOfItsTenant()
    {
        // Arrange
        var ofT1 = await AddAsync(AMessage(T1));
        var ofT2 = await AddAsync(AMessage(T2, id: ofT1.Delivery.Id));

        // Act
        await Store.FailAsync(ofT2, "ValidationFailed", Now, nextTryAtUtc: null, Ct);

        // Assert
        Assert.Equal(
            [DeliveryStatus.Pending, DeliveryStatus.Failed],
            [(await StoredAsync(ofT1)).Delivery.Status, (await StoredAsync(ofT2)).Delivery.Status]);
    }

    [Fact]
    public async Task FailAsync_SameIdOfATenantThatDiffersOnlyInCase_ChangesOnlyTheMessageOfItsTenant()
    {
        // Arrange
        var ofUpperCaseT1 = await AddAsync(AMessage(UpperCaseT1));
        var ofT1 = await AddAsync(AMessage(T1, id: ofUpperCaseT1.Delivery.Id));

        // Act
        await Store.FailAsync(ofT1, "ValidationFailed", Now, nextTryAtUtc: null, Ct);

        // Assert
        Assert.Equal(
            [DeliveryStatus.Pending, DeliveryStatus.Failed],
            [(await StoredAsync(ofUpperCaseT1)).Delivery.Status, (await StoredAsync(ofT1)).Delivery.Status]);
    }

    [Fact]
    public async Task CompleteAsync_TenantIdWithSpecialCharacters_CompletesTheMessageWithItsTenantUnchanged()
    {
        // Arrange
        var key = TenantKey.For(new TenantId("Ősz-Űr|a/b:c*?\"<>^%"));
        var message = await AddAsync(AMessage(key));
        var claimed = Assert.Single((await ClaimAsync()).Value.Messages);

        // Act
        var error = await Store.CompleteAsync(claimed, Now, Ct);

        // Assert
        Assert.Null(error);
        var stored = await StoredAsync(message);
        Assert.Equal((key.Tenant, DeliveryStatus.Done), (stored.Tenant, stored.Delivery.Status));
    }

    [Fact]
    public async Task CompleteAsync_NoTenantAndAnIdWhoseTextIsTheNameOfATenant_LeavesTheMessageOfTheTenantPending()
    {
        // Arrange
        var id = Guid.NewGuid();
        var ofTheTenant = await AddAsync(AMessage(TenantKey.For(new TenantId(id.ToString("D")))));

        // Act
        await Store.CompleteAsync(AMessage(id: id), Now, Ct);

        // Assert
        Assert.Equal(DeliveryStatus.Pending, (await StoredAsync(ofTheTenant)).Delivery.Status);
    }

    [Fact]
    public async Task CompleteAsync_AfterASecondClaim_ReturnsConflictAndLeavesTheMessageOfTheSecondClaimUnchanged_D373()
    {
        // Arrange
        var message = await AddAsync(AMessage(T1));
        var first = Assert.Single((await ClaimAsync()).Value.Messages);
        Time.Advance(_afterTheLease);
        var second = Assert.Single((await ClaimAsync()).Value.Messages);

        // Act
        var error = await Store.CompleteAsync(first, Now, Ct);

        // Assert
        var delivery = (await StoredAsync(message)).Delivery;
        Assert.Equal(
            (FailureTypes.Conflict, DeliveryStatus.Pending, 0, second.Delivery.LeaseUntilUtc),
            (error?.Type, delivery.Status, delivery.TryCount, delivery.LeaseUntilUtc));
    }

    [Fact]
    public async Task FailAsync_AfterASecondClaim_ReturnsConflictAndLeavesTheMessageOfTheSecondClaimUnchanged_D373()
    {
        // Arrange
        var message = await AddAsync(AMessage(T1));
        var first = Assert.Single((await ClaimAsync()).Value.Messages);
        Time.Advance(_afterTheLease);
        var second = Assert.Single((await ClaimAsync()).Value.Messages);

        // Act
        var error = await Store.FailAsync(first, "Unavailable", Now, Now.AddMinutes(1), Ct);

        // Assert
        var delivery = (await StoredAsync(message)).Delivery;
        Assert.Equal(
            (FailureTypes.Conflict, DeliveryStatus.Pending, 0, second.Delivery.LeaseUntilUtc, (string?)null),
            (error?.Type, delivery.Status, delivery.TryCount, delivery.LeaseUntilUtc, delivery.LastError));
    }

    [Fact]
    public async Task FailAsync_AfterTheSecondClaimCompleted_ReturnsConflictAndKeepsTheMessageDone_D373()
    {
        // Arrange
        var message = await AddAsync(AMessage(T1));
        var first = Assert.Single((await ClaimAsync()).Value.Messages);
        Time.Advance(_afterTheLease);
        var second = Assert.Single((await ClaimAsync()).Value.Messages);
        var completed = await Store.CompleteAsync(second, Now, Ct);

        // Act
        var error = await Store.FailAsync(first, "Unavailable", Now, Now.AddMinutes(1), Ct);

        // Assert
        var delivery = (await StoredAsync(message)).Delivery;
        Assert.Equal(
            ((FailureType?)null, FailureTypes.Conflict, DeliveryStatus.Done, 1),
            (completed?.Type, error?.Type, delivery.Status, delivery.TryCount));
    }

    [Fact]
    public async Task CompleteAsync_MessageThatIsNotStored_ReturnsNotFound()
    {
        // Act
        var error = await Store.CompleteAsync(AMessage(T1), Now, Ct);

        // Assert
        Assert.Equal(FailureTypes.NotFound, error?.Type);
    }
}
