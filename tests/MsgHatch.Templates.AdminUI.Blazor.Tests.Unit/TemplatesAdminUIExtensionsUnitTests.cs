using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Templates.AdminUI.Blazor.DependencyInjection;
using MsgHatch.Templates.AdminUI.Blazor.Tests.Unit.TestTypes;

namespace MsgHatch.Templates.AdminUI.Blazor.Tests.Unit;

public sealed class TemplatesAdminUIExtensionsUnitTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    public void AddTemplateEditor_NoEngineName_Throws(string? engine)
    {
        // Act and assert
        Assert.ThrowsAny<ArgumentException>(() => new ServiceCollection().AddTemplateEditor<TestTemplateEditor>(engine!));
    }

    [Fact]
    public void ComponentTypes_OfTheLibrary_SetNoRenderMode()
    {
        // Act
        var withRenderMode = typeof(TemplateAdminRoutes).Assembly.GetTypes()
            .Where(static type => typeof(IComponent).IsAssignableFrom(type) && type.GetCustomAttribute<RenderModeAttribute>(inherit: true) is not null);

        // Assert
        Assert.Empty(withRenderMode);
    }

    [Fact]
    public void AddMsgHatchTemplatesAdminUI_DynamicDependencies_KeepEachPageTheirBaseClassAndThePlainEditor_D486()
    {
        // Act
        var pages = typeof(TemplateAdminRoutes).Assembly.GetTypes()
            .Where(static type => type.GetCustomAttributes<RouteAttribute>().Any())
            .Select(static type => type.Name)
            .Concat(["AdminPageBase", "PlainTemplateEditor"]);
        var kept = typeof(TemplatesAdminUIExtensions).GetMethod(nameof(TemplatesAdminUIExtensions.AddMsgHatchTemplatesAdminUI))!
            .GetCustomAttributes<DynamicDependencyAttribute>()
            .Select(static dependency => dependency.Type!.Name);

        // Assert
        Assert.Equal(pages.Order(StringComparer.Ordinal), kept.Order(StringComparer.Ordinal));
    }
}
