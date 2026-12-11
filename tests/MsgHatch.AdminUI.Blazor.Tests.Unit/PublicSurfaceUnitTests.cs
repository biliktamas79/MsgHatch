using System.Reflection;
using Microsoft.AspNetCore.Components;
using MsgHatch.AdminUI.Blazor.DependencyInjection;

namespace MsgHatch.AdminUI.Blazor.Tests.Unit;

/// <summary>The public surface of the package (D380): each component is sealed, and each parameter that each use must set has <c>EditorRequired</c>.</summary>
public sealed class PublicSurfaceUnitTests
{
    [Fact]
    public void GetExportedTypes_Components_AreSealedOrAbstract_D380()
    {
        // Arrange
        var assembly = typeof(AdminUIExtensions).Assembly;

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

    [Theory]
    [InlineData(typeof(DeleteDialog), nameof(DeleteDialog.Confirmed))]
    [InlineData(typeof(AdminDialog), nameof(AdminDialog.Title))]
    [InlineData(typeof(AdminListPage), nameof(AdminListPage.Title))]
    [InlineData(typeof(AdminList<>), "Row")]
    public void Parameter_ThatEachUseMustSet_HasEditorRequired_D380(Type component, string parameter)
    {
        // Act
        var required = component.GetProperty(parameter)!.IsDefined(typeof(EditorRequiredAttribute));

        // Assert
        Assert.True(required);
    }
}
