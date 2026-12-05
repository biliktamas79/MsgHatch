using MsgHatch.Domain.Tests.Unit.TestTypes;
using MsgHatch.Inbound.MassTransit.DependencyInjection;

namespace MsgHatch.Inbound.MassTransit.Tests.Unit;

/// <summary>The public surface of the package (D380): no options validator or consumer is public, because only a setup method builds them.</summary>
public sealed class PublicSurfaceUnitTests
{
    [Fact]
    public void GetExportedTypes_PartsThatOnlyASetupMethodBuilds_AreNotPublic_D380()
    {
        // Arrange
        var assembly = typeof(MassTransitInboundExtensions).Assembly;

        // Act
        var parts = PublicSurface.SetupPartsOf(assembly);

        // Assert
        Assert.Empty(parts);
    }
}
