using MsgHatch.Domain.Delivery;

namespace MsgHatch.Domain.Tests.Unit.Contracts;

public abstract partial class OutboxStoreTestsBase<TStore>
{
    /// <summary>A time after the lease of 30 seconds of <see cref="ClaimAsync"/>, with parts of a millisecond, so a store must keep the exact lease end.</summary>
    private static readonly TimeSpan _afterTheLease = TimeSpan.FromSeconds(31) + TimeSpan.FromTicks(1_234_567);

    [Fact]
    public async Task ReleaseAsync_ClaimedMessage_GivesOneAndMakesItDueAtOnceWithItsTriesKept_D457()
    {
        // Arrange
        var message = await AddAsync(AMessage(T1));
        var publishTry = ATry(message, 1, PublishOutcome.TransientError, errorMessage: "Ősz-űr");
        await Store.RecordTryAsync(message, publishTry, nextTryAtUtc: Now, Ct);
        var claimed = Assert.Single((await ClaimAsync()).Value.Messages);
        Time.Advance(TimeSpan.FromSeconds(2));

        // Act
        var released = await Store.ReleaseAsync([claimed], Now, Ct);

        // Assert
        var delivery = (await StoredAsync(message.Delivery.Id)).Delivery;
        var again = Assert.Single((await ClaimAsync()).Value.Messages);
        Assert.Equal(
            (1, DeliveryStatus.Pending, 1, (DateTime?)publishTry.FinishedAtUtc, (string?)"RateLimited: Ősz-űr", Now, (DateTime?)null,
                message.Delivery.Id, 1),
            (released.Value, delivery.Status, delivery.TryCount, delivery.LastTryAtUtc, delivery.LastError, delivery.NextTryAtUtc,
                delivery.LeaseUntilUtc, again.Delivery.Id, (await TestData.GetTriesAsync(message.Delivery.Id, Ct)).Count));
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
        OutgoingMessage[] claimed = [.. firstClaim, .. secondClaim];

        // Act
        var released = await Store.ReleaseAsync(claimed, Now, Ct);

        // Assert
        Guid[] againIds = [.. (await ClaimAsync()).Value.Messages.Select(static message => message.Delivery.Id).Order()];
        Assert.Equal(3, released.Value);
        Assert.Equal([.. claimed.Select(static message => message.Delivery.Id).Order()], againIds);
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
            (released.Value, (await StoredAsync(message.Delivery.Id)).Delivery.LeaseUntilUtc, (await ClaimAsync()).Value.Messages.Count));
    }

    [Fact]
    public async Task ReleaseAsync_AfterRecordTryAsyncOfTheSameClaim_GivesZeroAndChangesNothing_D457()
    {
        // Arrange
        var message = await AddAsync(AMessage(T1));
        var claimed = Assert.Single((await ClaimAsync()).Value.Messages);
        await Store.RecordTryAsync(claimed, ATry(claimed, 1, PublishOutcome.TransientError), Now.AddMinutes(1), Ct);
        var before = (await StoredAsync(message.Delivery.Id)).Delivery;

        // Act
        var released = await Store.ReleaseAsync([claimed], Now.AddSeconds(1), Ct);

        // Assert
        Assert.Equal((0, before), (released.Value, (await StoredAsync(message.Delivery.Id)).Delivery));
    }

    [Fact]
    public async Task ReleaseAsync_MessageWithNoLeaseEnd_GivesZeroAndChangesNothing_D457()
    {
        // Arrange
        var message = await AddAsync(AMessage(T1, nextTryAtUtc: Now.AddMinutes(5))); // as AddAsync stored it, with no lease end
        var before = (await StoredAsync(message.Delivery.Id)).Delivery;

        // Act
        var released = await Store.ReleaseAsync([message], Now, Ct);

        // Assert
        Assert.Equal((0, before), (released.Value, (await StoredAsync(message.Delivery.Id)).Delivery));
    }

    [Fact]
    public async Task ReleaseAsync_MessageThatIsNotStored_GivesZeroAndNoError_D457()
    {
        // Arrange
        var message = AMessage(T1);
        OutgoingMessage leased = message with { Delivery = message.Delivery with { LeaseUntilUtc = Now.AddSeconds(30) } };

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
        var stored = (await StoredAsync(message.Delivery.Id)).Delivery;
        var again = Assert.Single((await ClaimAsync()).Value.Messages);
        Assert.Equal((2, 1, 2), (claimed.Delivery.ClaimCount, stored.ClaimCount, again.Delivery.ClaimCount));
    }
}
