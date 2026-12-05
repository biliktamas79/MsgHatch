using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Tests.Unit.TestTypes;

namespace MsgHatch.Domain.Tests.Unit.Delivery;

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
        Assert.Equal(state with { NextTryAtUtc = _nowUtc, LeaseUntilUtc = null }, released);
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
        new(
            Guid.NewGuid(), DeliveryStatus.Pending, TryCount: 2, MaxTryCount: 8, TestMessages.CreatedAtUtc,
            LastTryAtUtc: TestMessages.CreatedAtUtc.AddSeconds(5), NextTryAtUtc: _leaseUntilUtc, leaseUntilUtc,
            ExpiresAtUtc: TestMessages.CreatedAtUtc.AddDays(1), LastError: "Unavailable: text");
}
