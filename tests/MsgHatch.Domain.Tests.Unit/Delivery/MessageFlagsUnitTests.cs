using MsgHatch.Domain.Delivery;

namespace MsgHatch.Domain.Tests.Unit.Delivery;

/// <summary>The members of <see cref="MessageFlags"/>, which each store keeps as text (D375).</summary>
public sealed class MessageFlagsUnitTests
{
    [Fact]
    public void MessageFlags_Members_AreOnlyNoneAndTest_D375()
    {
        // Act
        string[] members = Enum.GetNames<MessageFlags>();

        // Assert
        Assert.True(
            members.SequenceEqual(["None", "Test"]),
            $"MessageFlags has the members {string.Join(", ", members)}. The stores keep the text of the flags, and find a test message by the text Test, " +
            "so a new flag needs a migration of each store before it ships (D375).");
    }
}
