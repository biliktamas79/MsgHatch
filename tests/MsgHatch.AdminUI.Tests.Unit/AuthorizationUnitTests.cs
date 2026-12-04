using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;

namespace MsgHatch.AdminUI.Tests.Unit;

public sealed class AuthorizationUnitTests
{
    [Fact]
    public void PageTypes_OfTheLibrary_RequireThePolicyOfTheAdminUI_D358()
    {
        // Act
        var policies = typeof(AdminErrors).Assembly.GetTypes()
            .Where(static type => type.GetCustomAttributes<RouteAttribute>().Any())
            .Select(static type => type.GetCustomAttribute<AuthorizeAttribute>()?.Policy)
            .Distinct();

        // Assert
        Assert.Equal(["MsgHatchAdmin"], policies);
    }
}
