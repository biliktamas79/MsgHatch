using Microsoft.AspNetCore.Components;
using MsgHatch.Subscriptions.AdminUI.Blazor.DependencyInjection;

namespace MsgHatch.Subscriptions.AdminUI.Blazor.Tests.Unit;

/// <summary>The public surface of the package (D380): each component is sealed.</summary>
public sealed class PublicSurfaceUnitTests
{
    [Fact]
    public void GetExportedTypes_Components_AreSealedOrAbstract_D380()
    {
        // Arrange
        var assembly = typeof(SubscriptionsAdminUIExtensions).Assembly;

        // Act
        string[] open =
        [
            .. assembly.GetExportedTypes()
                .Where(static type => typeof(IComponent).IsAssignableFrom(type) && type is { IsAbstract: false, IsSealed: false })
                .Select(static type => type.Name),
        ];

        // Assert
        Assert.Empty(open);
    }
}
