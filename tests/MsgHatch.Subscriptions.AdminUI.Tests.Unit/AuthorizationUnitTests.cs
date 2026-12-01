using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;

namespace MsgHatch.Subscriptions.AdminUI.Tests.Unit;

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
}
