using MsgHatch.Data.EFCore.PostgreSql.DependencyInjection;
using MsgHatch.Domain.Tests.Unit.TestTypes;

namespace MsgHatch.Data.EFCore.PostgreSql.Tests.Unit;

/// <summary>The public surface of the package (D380): no options validator, settings validator, composer, transport, dispatch signal, or dispatch store is public, because only a setup method builds them.</summary>
public sealed class PublicSurfaceUnitTests
{
    [Fact]
    public void GetExportedTypes_PartsThatOnlyASetupMethodBuilds_AreNotPublic_D380()
    {
        // Arrange
        var assembly = typeof(EntityFrameworkPostgreSqlStoreExtensions).Assembly;

        // Act
        var parts = PublicSurface.SetupPartsOf(assembly);

        // Assert
        Assert.Empty(parts);
    }
}
