using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Persistence;
using MsgHatch.Domain.Tests.Unit.TestTypes;

namespace MsgHatch.Domain.Tests.Unit.Persistence;

/// <summary>The tenant source of the configuration (D392), through <c>UseConfiguredTenants</c>.</summary>
public sealed class ConfiguredTenantSourceUnitTests
{
    [Fact]
    public async Task GetTenantsAsync_ThreeIds_GivesTheOrderOfTheConfiguration()
    {
        // Arrange
        await using var provider = BuildWith("south", "north", "east");

        // Act
        var tenants = await provider.GetRequiredService<ITenantSource>().GetTenantsAsync(Ct);

        // Assert
        Assert.Equal([new TenantId("south"), new TenantId("north"), new TenantId("east")], tenants.Value);
    }

    [Theory]
    [InlineData("north", true)]
    [InlineData("North", false)]
    [InlineData("west", false)]
    public async Task ContainsAsync_IdOfTheConfigurationOrAnotherId_GivesTheResultOfTheOrdinalComparison(string id, bool expected)
    {
        // Arrange
        await using var provider = BuildWith("north", "south");

        // Act
        var known = await provider.GetRequiredService<ITenantSource>().ContainsAsync(new TenantId(id), Ct);

        // Assert
        Assert.Equal(expected, known.Value);
    }

    [Fact]
    public async Task ContainsAsync_ReloadThatAddsAnId_FindsTheNewId()
    {
        // Arrange
        await using var provider = BuildWith("north");
        var source = provider.GetRequiredService<ITenantSource>();
        var before = await source.ContainsAsync(new TenantId("west"), Ct);
        Reload(provider, "MsgHatch:Tenants:Ids:1", "west");

        // Act
        var after = await source.ContainsAsync(new TenantId("west"), Ct);

        // Assert
        Assert.Equal((false, true), (before.Value, after.Value));
    }

    [Fact]
    public async Task GetTenantsAsync_ReloadWithADuplicateId_GivesValidationFailed()
    {
        // Arrange
        await using var provider = BuildWith("north");
        var source = provider.GetRequiredService<ITenantSource>();
        await source.GetTenantsAsync(Ct);
        _ = Record.Exception(() => Reload(provider, "MsgHatch:Tenants:Ids:1", "north")); // the same id two times, which the options monitor also throws out of the reload

        // Act
        var tenants = await source.GetTenantsAsync(Ct);

        // Assert
        Assert.Equal(Errors.ValidationFailed, tenants.Error?.Type);
    }

    [Fact]
    public async Task UseConfiguredTenants_ConfigSectionPath_BindsTheIdsUnderTheRoot()
    {
        // Arrange
        var services = TestHost.CreateServices(configuration: new Dictionary<string, string?>
        {
            ["Messaging:Tenants:Ids:0"] = "root",
            ["MsgHatch:Tenants:Ids:0"] = "default",
        });
        services.AddMsgHatch(configSectionPath: "Messaging").UseConfiguredTenants();
        await using var provider = services.Build();

        // Act
        var tenants = await provider.GetRequiredService<ITenantSource>().GetTenantsAsync(Ct);

        // Assert
        Assert.Equal([new TenantId("root")], tenants.Value);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static void Reload(ServiceProvider provider, string key, string value)
    {
        var configuration = (IConfigurationRoot)provider.GetRequiredService<IConfiguration>();
        configuration.Providers.Single().Set(key, value);
        configuration.Reload();
    }

    private static ServiceProvider BuildWith(params string[] ids)
    {
        var services = TestHost.CreateServices(configuration: ids.Select(static (id, index) => (id, index))
            .ToDictionary(static row => $"MsgHatch:Tenants:Ids:{row.index}", static string? (row) => row.id));
        services.AddMsgHatch().UseConfiguredTenants();
        return services.Build();
    }
}
