using MsgHatch.Domain.Delivery;

namespace MsgHatch.Domain.Tests.Unit.Contracts;

public abstract partial class InboxStoreTestsBase<TStore>
{
    [Fact]
    public async Task ReleaseAsync_ClaimedMessage_GivesOneAndMakesItDueAtOnceWithItsTriesKept_D457()
    {
        // Arrange
        var message = await AddAsync(AMessage(T1));
        var first = Assert.Single((await ClaimAsync()).Value.Messages);
        var (triedAtUtc, text) = (Now.AddSeconds(1), "Unavailable: Ősz-űr");
        await Store.FailAsync(first, text, triedAtUtc, nextTryAtUtc: Now, Ct);
        var claimed = Assert.Single((await ClaimAsync()).Value.Messages);
        Time.Advance(TimeSpan.FromSeconds(2));

        // Act
        var released = await Store.ReleaseAsync([claimed], Now, Ct);

        // Assert
        var delivery = (await StoredAsync(message)).Delivery;
        var again = Assert.Single((await ClaimAsync()).Value.Messages);
        Assert.Equal(
            (1, DeliveryStatus.Pending, 1, (DateTime?)triedAtUtc, (string?)text, Now, (DateTime?)null, message.Delivery.Id),
            (released.Value, delivery.Status, delivery.TryCount, delivery.LastTryAtUtc, delivery.LastError, delivery.NextTryAtUtc,
                delivery.LeaseUntilUtc, again.Delivery.Id));
    }

    [Fact]
    public async Task ReleaseAsync_ThreeMessagesOfTwoClaimsWithTwoLeaseEnds_GivesThree_D457()
    {
        // Arrange
        await AddAsync(AMessage(T1));
        await AddAsync(AMessage(T2));
        var firstClaim = (await ClaimAsync()).Value.Messages;
        Time.Advance(TimeSpan.FromSeconds(1));
        await AddAsync(AMessage(T1));
        var secondClaim = (await ClaimAsync()).Value.Messages;
        ReceivedMessage[] claimed = [.. firstClaim, .. secondClaim];

        // Act
        var released = await Store.ReleaseAsync(claimed, Now, Ct);

        // Assert
        Guid[] againIds = [.. (await ClaimAsync()).Value.Messages.Select(static message => message.Delivery.Id).Order()];
        Assert.Equal(3, released.Value);
        Assert.Equal([.. claimed.Select(static message => message.Delivery.Id).Order()], againIds);
    }

    [Fact]
    public async Task ReleaseAsync_SameIdOfAnotherTenantInTheSameClaim_ReleasesOnlyTheMessageOfItsTenant_D457()
    {
        // Arrange
        var ofT1 = await AddAsync(AMessage(T1));
        var ofT2 = await AddAsync(AMessage(T2, id: ofT1.Delivery.Id));
        var claimed = (await ClaimAsync()).Value.Messages;
        var claimedOfT2 = claimed.Single(message => message.Tenant == T2.Tenant);

        // Act
        var released = await Store.ReleaseAsync([claimedOfT2], Now, Ct);

        // Assert
        Assert.Equal(
            (1, claimedOfT2.Delivery.LeaseUntilUtc, (DateTime?)null),
            (released.Value, (await StoredAsync(ofT1)).Delivery.LeaseUntilUtc, (await StoredAsync(ofT2)).Delivery.LeaseUntilUtc));
    }

    [Fact]
    public async Task ReleaseAsync_AfterTheLeaseEndedAndASecondClaim_GivesZeroAndKeepsTheLeaseOfTheSecondClaim_D457()
    {
        // Arrange
        var message = await AddAsync(AMessage(T1));
        var first = Assert.Single((await ClaimAsync()).Value.Messages);
        Time.Advance(_afterTheLease);
        var second = Assert.Single((await ClaimAsync()).Value.Messages);

        // Act
        var released = await Store.ReleaseAsync([first], Now, Ct);

        // Assert
        Assert.Equal(
            (0, second.Delivery.LeaseUntilUtc, 0),
            (released.Value, (await StoredAsync(message)).Delivery.LeaseUntilUtc, (await ClaimAsync()).Value.Messages.Count));
    }

    [Fact]
    public async Task ReleaseAsync_AfterCompleteAsyncOfTheSameClaim_GivesZeroAndChangesNothing_D457()
    {
        // Arrange
        var message = await AddAsync(AMessage(T1));
        var claimed = Assert.Single((await ClaimAsync()).Value.Messages);
        await Store.CompleteAsync(claimed, Now, Ct);
        var before = (await StoredAsync(message)).Delivery;

        // Act
        var released = await Store.ReleaseAsync([claimed], Now.AddSeconds(1), Ct);

        // Assert
        Assert.Equal((0, before), (released.Value, (await StoredAsync(message)).Delivery));
    }

    [Fact]
    public async Task ReleaseAsync_AfterFailAsyncOfTheSameClaim_GivesZeroAndChangesNothing_D457()
    {
        // Arrange
        var message = await AddAsync(AMessage(T1));
        var claimed = Assert.Single((await ClaimAsync()).Value.Messages);
        await Store.FailAsync(claimed, "Unavailable", Now, Now.AddMinutes(1), Ct);
        var before = (await StoredAsync(message)).Delivery;

        // Act
        var released = await Store.ReleaseAsync([claimed], Now.AddSeconds(1), Ct);

        // Assert
        Assert.Equal((0, before), (released.Value, (await StoredAsync(message)).Delivery));
    }

    [Fact]
    public async Task ReleaseAsync_MessageWithNoLeaseEnd_GivesZeroAndChangesNothing_D457()
    {
        // Arrange
        var message = await AddAsync(AMessage(T1, nextTryAtUtc: Now.AddMinutes(5))); // as AddAsync stored it, with no lease end
        var before = (await StoredAsync(message)).Delivery;

        // Act
        var released = await Store.ReleaseAsync([message], Now, Ct);

        // Assert
        Assert.Equal((0, before), (released.Value, (await StoredAsync(message)).Delivery));
    }

    [Fact]
    public async Task ReleaseAsync_MessageThatIsNotStored_GivesZeroAndNoError_D457()
    {
        // Arrange
        var message = AMessage(T1);
        ReceivedMessage leased = message with { Delivery = message.Delivery with { LeaseUntilUtc = Now.AddSeconds(30) } };

        // Act
        var released = await Store.ReleaseAsync([leased], Now, Ct);

        // Assert
        Assert.Equal((false, 0, 0), (released.IsError, released.Value, (await TestData.GetStoredAsync(Ct)).Count));
    }

    [Fact]
    public async Task ReleaseAsync_EmptyList_GivesZero_D457()
    {
        // Act
        var released = await Store.ReleaseAsync([], Now, Ct);

        // Assert
        Assert.Equal((false, 0), (released.IsError, released.Value));
    }

    [Fact]
    public async Task ReleaseAsync_NullList_ThrowsArgumentNullException()
    {
        // Act
        var exception = await Record.ExceptionAsync(async () => await Store.ReleaseAsync(null!, Now, Ct));

        // Assert
        Assert.IsType<ArgumentNullException>(exception);
    }

    [Fact]
    public async Task ReleaseAsync_ClaimedMessage_LowersItsClaimCountBy1()
    {
        // Arrange
        var message = await AddAsync(AMessage(T1));
        await ClaimAsync();
        Time.Advance(TimeSpan.FromSeconds(31));
        var claimed = Assert.Single((await ClaimAsync()).Value.Messages);

        // Act
        await Store.ReleaseAsync([claimed], Now, Ct);

        // Assert
        var stored = (await StoredAsync(message)).Delivery;
        var again = Assert.Single((await ClaimAsync()).Value.Messages);
        Assert.Equal((2, 1, 2), (claimed.Delivery.ClaimCount, stored.ClaimCount, again.Delivery.ClaimCount));
    }
}
