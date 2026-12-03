using MsgHatch.Subscriptions.DependencyInjection;

namespace MsgHatch.Subscriptions.Tests.Unit;

/// <summary>The public surface of the package (D380): no options validator is public, because only a setup method builds it.</summary>
public sealed class PublicSurfaceUnitTests
{
    [Fact]
    public void GetExportedTypes_OptionsValidators_AreNotPublic_D380()
    {
        // Arrange
        var assembly = typeof(SubscriptionExtensions).Assembly;

        // Act
        string[] validators = [.. assembly.GetExportedTypes().Where(static type => type.Name.EndsWith("OptionsValidator", StringComparison.Ordinal)).Select(static type => type.Name)];

        // Assert
        Assert.Empty(validators);
    }
}
