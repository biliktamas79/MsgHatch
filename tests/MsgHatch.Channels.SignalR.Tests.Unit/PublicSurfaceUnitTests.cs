using MsgHatch.Channels.SignalR.DependencyInjection;
using MsgHatch.Domain.Tests.Unit.TestTypes;

namespace MsgHatch.Channels.SignalR.Tests.Unit;

/// <summary>The public surface of the package (D380): only the SignalR transport is public of the parts that a setup method builds, because a host names it in <c>AddExceptionClassifier</c> (D141).</summary>
public sealed class PublicSurfaceUnitTests
{
    [Fact]
    public void GetExportedTypes_PartsThatOnlyASetupMethodBuilds_AreOnlyTheTransport_D380()
    {
        // Arrange
        var assembly = typeof(SignalRExtensions).Assembly;

        // Act
        var parts = PublicSurface.SetupPartsOf(assembly);

        // Assert
        Assert.Equal(["SignalRTransport"], parts);
    }
}
