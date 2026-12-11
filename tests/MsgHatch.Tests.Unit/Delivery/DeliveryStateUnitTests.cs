using MsgHatch.Domain.Delivery;
using MsgHatch.Tests.Unit.TestTypes;

namespace MsgHatch.Tests.Unit.Delivery;

public sealed class DeliveryStateUnitTests
{
    private static readonly DateTime _leaseUntilUtc = new(2030, 1, 1, 0, 1, 0, DateTimeKind.Utc);
    private static readonly DateTime _nowUtc = new(2030, 1, 1, 0, 0, 20, DateTimeKind.Utc);

    public static TheoryData<string, DateTime?, DateTime?> SkippedReleaseRows => new()
    {
        { "another lease end", _leaseUntilUtc, _leaseUntilUtc.AddTicks(1) },
        { "no stored lease end", null, _leaseUntilUtc },
        { "no claimed lease end", _leaseUntilUtc, null },
        { "no lease end at all", null, null },
    };

    [Fact]
    public void ReleasedAt_SameLeaseEnd_GivesTheStateDueNowWithNoLeaseAndEachOtherValueKept_D457()
    {
        // Arrange
        var state = AClaimedState(_leaseUntilUtc);

        // Act
        var released = state.ReleasedAt(_leaseUntilUtc, _nowUtc);

        // Assert
        Assert.Equal(state with { NextTryAtUtc = _nowUtc, LeaseUntilUtc = null, ClaimCount = 3 }, released);
    }

    [Fact]
    public void RetriedAt_FailedStateWithMoreClaimsThanTries_SetsTheClaimCountToTheTryCount_D515()
    {
        // Arrange
        var state = AClaimedState(leaseUntilUtc: null) with { Status = DeliveryStatus.Failed, TryCount = 2, ClaimCount = 8 };

        // Act
        var retried = state.RetriedAt(_nowUtc, addedTries: 1);

        // Assert
        Assert.Equal(
            state with { Status = DeliveryStatus.Pending, NextTryAtUtc = _nowUtc, MaxTryCount = 3, ClaimCount = 2 }, retried);
    }

    [Fact]
    public void RetriedAt_PendingState_KeepsItsClaimCount_D515()
    {
        // Arrange
        var state = AClaimedState(leaseUntilUtc: null) with { TryCount = 2, ClaimCount = 4 };

        // Act
        var retried = state.RetriedAt(_nowUtc, addedTries: 1);

        // Assert
        Assert.Equal(state with { NextTryAtUtc = _nowUtc }, retried);
    }

    [Theory]
    [MemberData(nameof(SkippedReleaseRows))]
    public void ReleasedAt_NoSameLeaseEnd_GivesNull_D457(string row, DateTime? storedLeaseUntilUtc, DateTime? claimedLeaseUntilUtc)
    {
        // Arrange
        var state = AClaimedState(storedLeaseUntilUtc);

        // Act
        var released = state.ReleasedAt(claimedLeaseUntilUtc, _nowUtc);

        // Assert
        Assert.Equal((row, (DeliveryState?)null), (row, released));
    }

    private static DeliveryState AClaimedState(DateTime? leaseUntilUtc) =>
        new()
        {
            Id = Guid.NewGuid(),
            Status = DeliveryStatus.Pending,
            TryCount = 2,
            MaxTryCount = 8,
            CreatedAtUtc = TestMessages.CreatedAtUtc,
            LastTryAtUtc = TestMessages.CreatedAtUtc.AddSeconds(5),
            NextTryAtUtc = _leaseUntilUtc,
            LeaseUntilUtc = leaseUntilUtc,
            ExpiresAtUtc = TestMessages.CreatedAtUtc.AddDays(1),
            LastError = "Unavailable: text",
            ClaimCount = 4,
        };
}
