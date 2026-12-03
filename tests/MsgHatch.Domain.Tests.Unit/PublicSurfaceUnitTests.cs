using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Tests.Unit.TestTypes;

namespace MsgHatch.Domain.Tests.Unit;

/// <summary>The public surface of the package (D380): only the default dispatch signal is public of the parts that a setup method builds, because the signal packages use it.</summary>
public sealed class PublicSurfaceUnitTests
{
    [Fact]
    public void GetExportedTypes_PartsThatOnlyASetupMethodBuilds_AreOnlyTheInProcessSignal_D380()
    {
        // Arrange
        var assembly = typeof(ServiceCollectionExtensions).Assembly;

        // Act
        var parts = PublicSurface.SetupPartsOf(assembly);

        // Assert
        Assert.Equal(["InProcessDispatchSignal"], parts);
    }
}
