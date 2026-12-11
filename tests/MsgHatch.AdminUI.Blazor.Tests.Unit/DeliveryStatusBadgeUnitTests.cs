using Bunit;
using MsgHatch.Domain.Delivery;

namespace MsgHatch.AdminUI.Blazor.Tests.Unit;

public sealed class DeliveryStatusBadgeUnitTests : BunitContext
{
    [Fact]
    public void DeliveryStatusBadge_StatusThatTheEnumDoesNotDefine_ShowsUnknown()
    {
        // Arrange
        var delivery = new DeliveryState
        {
            Id = Guid.Parse("00000000-0000-0000-0000-000000000001"),
            Status = (DeliveryStatus)(-1), // the status of an unknown name in a response (D549)
            TryCount = 1,
            MaxTryCount = 8,
            CreatedAtUtc = new DateTime(2030, 1, 1, 10, 0, 0, DateTimeKind.Utc),
            LastTryAtUtc = null,
            NextTryAtUtc = new DateTime(2030, 1, 1, 10, 0, 0, DateTimeKind.Utc),
            LeaseUntilUtc = null,
            ExpiresAtUtc = null,
            LastError = null,
        };

        // Act
        var cut = Render<DeliveryStatusBadge>(p => p.Add(x => x.Delivery, delivery));

        // Assert
        var badge = cut.Find("[data-status]");
        Assert.Equal(("Unknown", "Unknown"), (badge.TextContent, badge.GetAttribute("data-status")));
    }
}
