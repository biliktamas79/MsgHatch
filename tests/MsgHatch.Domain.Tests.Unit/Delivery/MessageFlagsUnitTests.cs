using MsgHatch.Domain.Delivery;

namespace MsgHatch.Domain.Tests.Unit.Delivery;

/// <summary>
/// The members of <see cref="MessageFlags"/>, which each store keeps as a signed 64-bit number, and finds a test message by
/// its bit (D375).
/// </summary>
public sealed class MessageFlagsUnitTests
{
    [Fact]
    public void MessageFlags_UnderlyingType_IsLong_D375()
    {
        // Act
        var type = Enum.GetUnderlyingType(typeof(MessageFlags));

        // Assert
        Assert.Equal(typeof(long), type);
    }

    [Fact]
    public void MessageFlags_NoneAndTest_KeepTheValuesOfTheStoredData_D375()
    {
        // Act
        var values = ((long)MessageFlags.None, (long)MessageFlags.Test);

        // Assert
        Assert.Equal((0L, 1L), values);
    }

    [Fact]
    public void MessageFlags_EachMemberOtherThanNone_IsOneBitBelowTheSignBit_D375()
    {
        // Act
        string[] wrong = [.. Enum.GetValues<MessageFlags>()
            .Where(static flag => flag != MessageFlags.None && !long.IsPow2((long)flag))
            .Select(static flag => $"{flag} = {(long)flag}")];

        // Assert
        Assert.True(
            wrong.Length == 0,
            $"Each member of MessageFlags other than None must be one bit from bit 0 to bit 62. The members {string.Join(", ", wrong)} are not. " +
            "The stores keep the flags in a signed 64-bit column, and the sign bit gives a negative value (D375).");
    }
}
