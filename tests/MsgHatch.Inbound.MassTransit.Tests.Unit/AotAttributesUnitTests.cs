using MsgHatch.Tests.Shared;

namespace MsgHatch.Inbound.MassTransit.Tests.Unit;

/// <summary>The trim and AOT attributes of the setup methods of the package, which MassTransit 8 blocks from AOT (D423).</summary>
public sealed class AotAttributesUnitTests
{
    [Fact]
    public void SetupMethods_PublicMethodOfASetupClass_HasBothAttributes_D423()
    {
        // Arrange
        const string package = "MsgHatch.Inbound.MassTransit";

        // Act
        var withoutTheAttributes = AotAttributesCheck.SetupMethodsWithoutTheAttributes(package);

        // Assert
        Assert.Empty(withoutTheAttributes);
    }
}
