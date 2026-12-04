using MsgHatch.Tests.Shared;

namespace MsgHatch.Subscriptions.Data.EFCore.PostgreSql.Tests.Unit;

/// <summary>The trim and AOT attributes of the setup methods of the package, which a dependency blocks from AOT (D400).</summary>
public sealed class AotAttributesUnitTests
{
    [Fact]
    public void SetupMethods_PublicMethodOfASetupClass_HasBothAttributes_D400()
    {
        // Arrange
        const string package = "MsgHatch.Subscriptions.Data.EFCore.PostgreSql";

        // Act
        var withoutTheAttributes = AotAttributesCheck.SetupMethodsWithoutTheAttributes(package);

        // Assert
        Assert.Empty(withoutTheAttributes);
    }
}
