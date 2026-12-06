using System.Reflection;

namespace AdminUiExample.Tests.Unit;

/// <summary>
/// The role check of <c>start-admin-ui.ps1</c> at the root of the repository: the token of AdminUiExample needs the role of
/// each policy of ExampleApp that an admin page calls (HB-08).
/// </summary>
public sealed class StartAdminUiScriptUnitTests
{
    [Fact]
    public void RequiredRoles_ScriptAtTheRoot_HaveTheRoleOfEachPolicyOfTheAdminPages()
    {
        // Arrange
        var script = File.ReadAllLines(Path.Combine(TestProjectDirectory(), "..", "..", "start-admin-ui.ps1"));

        // Act
        var line = Assert.Single(script, static text => text.StartsWith("$requiredRoles = ", StringComparison.Ordinal));

        // Assert
        Assert.Equal("$requiredRoles = 'TemplateAdmin', 'RegistryAdmin', 'TenantRegistryAdmin', 'DeliveryAdmin', 'DeliveryContent', 'SubscriptionAdmin'", line);
    }

    private static string TestProjectDirectory() =>
        typeof(StartAdminUiScriptUnitTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .Single(static attribute => attribute.Key == "MsgHatch.TestProjectDirectory").Value!;
}
