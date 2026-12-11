using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using MsgHatch.AdminUI.Blazor;

namespace MsgHatch.Subscriptions.AdminUI.Blazor.Tests.Unit;

public sealed class AuthorizationUnitTests
{
    [Fact]
    public void PageTypes_OfTheLibrary_RequireThePolicyOfTheAdminUI_D358()
    {
        // Act
        var policies = typeof(SubscriptionListPage).Assembly.GetTypes()
            .Where(static type => type.GetCustomAttribute<RouteAttribute>() is not null)
            .Select(static type => type.GetCustomAttribute<AuthorizeAttribute>()?.Policy)
            .Distinct();

        // Assert
        Assert.Equal(["MsgHatchAdmin"], policies);
    }

    [Fact]
    public void PageTypes_OfTheLibrary_DeriveFromAdminPageBase_D486()
    {
        // Act
        Type[] pages = [.. typeof(SubscriptionListPage).Assembly.GetTypes().Where(static type => type.GetCustomAttributes<RouteAttribute>().Any())];

        // Assert
        Assert.NotEmpty(pages);
        Assert.Empty(pages.Where(static page => !page.IsSubclassOf(typeof(AdminPageBase))).Select(static page => page.Name));
    }
}
