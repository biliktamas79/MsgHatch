using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MsgHatch.Domain.Caching;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Inbox;
using MsgHatch.Domain.Management;
using MsgHatch.Domain.Outbox;
using MsgHatch.Domain.Persistence;
using MsgHatch.Tests.Unit.TestTypes;
using NSubstitute;

namespace MsgHatch.Tests.Unit.DependencyInjection;

/// <summary>The selection of the tenant source apart from the storage (D393).</summary>
public sealed partial class MsgHatchBuilderUnitTests
{
    [Fact]
    public async Task UseTenantSource_AndAStorageWithASourceOfItsOwn_NamesBothSetupMethods_D393()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddSingleton(new FixedTenants([]));
        services.AddMsgHatch().UseTenantSource<FixedTenantSource>().UseStorageForEachTenant<FixedTenantSource>(
            static (_, key) => new InMemoryInboxStore().For(key), static (_, _) => new InMemoryInboxStore(),
            static (_, key) => new InMemoryOutboxStore().For(key), static (_, _) => new InMemoryOutboxStore());
        await using var provider = services.Build();

        // Act
        var exception = Record.Exception(provider.GetRequiredService<IStartupValidator>().Validate);

        // Assert
        Assert.Single(
            Assert.IsType<OptionsValidationException>(exception).Failures,
            static failure => failure.StartsWith("UseTenantSource and UseStorageForEachTenant select an implementation of ITenantSource.", StringComparison.Ordinal));
    }

    [Fact]
    public async Task UseConfiguredTenants_AndUseTenantSource_NamesBothSetupMethods_D393()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseInMemoryStores().UseConfiguredTenants().UseTenantSource(static _ => Substitute.For<ITenantSource>());
        await using var provider = services.Build();

        // Act
        var exception = Record.Exception(provider.GetRequiredService<IStartupValidator>().Validate);

        // Assert
        Assert.Single(
            Assert.IsType<OptionsValidationException>(exception).Failures,
            static failure => failure.StartsWith("UseConfiguredTenants and UseTenantSource select an implementation of ITenantSource.", StringComparison.Ordinal));
    }

    [Fact]
    public async Task UseConfiguredTenants_LoggingEnabled_ResolvesTheSourceAsItsLoggingWrapper()
    {
        // Arrange
        var services = TestHost.CreateServices(configuration: new Dictionary<string, string?> { ["MsgHatch:Tenants:Ids:0"] = "t1" });
        services.AddMsgHatch().UseInMemoryStores().UseConfiguredTenants();
        await using var provider = services.Build();

        // Act
        var tenants = await provider.GetRequiredService<ITenantSource>().GetTenantsAsync(Ct);

        // Assert
        Assert.Equal([_t1.Tenant!.Value], tenants.Value);
        Assert.Equal(1500, Assert.Single(provider.LogRecords()).Id.Id);
    }

    [Fact]
    public async Task UseStoredTenants_NoTenantRegistryStore_FailsTheStartupValidation_D391()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseStoredTenants(); // no tenant registry store
        await using var provider = services.Build();

        // Act
        var exception = Record.Exception(provider.GetRequiredService<IStartupValidator>().Validate);

        // Assert
        Assert.Single(
            Assert.IsType<OptionsValidationException>(exception).Failures,
            static failure => failure.StartsWith("UseStoredTenants needs a tenant registry store", StringComparison.Ordinal));
    }

    [Fact]
    public async Task UseStoredTenants_AndUseConfiguredTenants_NamesBothSetupMethods_D393()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseInMemoryStores().UseStoredTenants().UseConfiguredTenants();
        await using var provider = services.Build();

        // Act
        var exception = Record.Exception(provider.GetRequiredService<IStartupValidator>().Validate);

        // Assert
        Assert.Single(
            Assert.IsType<OptionsValidationException>(exception).Failures,
            static failure => failure.StartsWith("UseStoredTenants and UseConfiguredTenants select an implementation of ITenantSource.", StringComparison.Ordinal));
    }

    [Fact]
    public async Task UseStoredTenants_InMemoryStoresAndLoggingEnabled_LogsTheCallsThatReachTheCachingWrapperAndTheResultsOfTheCache_D412()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseInMemoryStores().UseStoredTenants();
        await using var provider = services.Build();
        var entry = new TenantEntry { Tenant = _t1.Tenant!.Value, DisplayName = null, Description = null, Revision = 1, LastModifiedAtUtc = Now };
        await provider.GetRequiredService<ITenantRegistryStore>().SaveTenantAsync(entry, Ct);

        // Act
        var known = await provider.GetRequiredService<ITenantSource>().ContainsAsync(_t1.Tenant!.Value, Ct);

        // Assert
        Assert.True(known.Value);
        Assert.Equal([1503, 2921, 2923, 2933, 2934], provider.LogRecords().Select(static record => record.Id.Id).Order());
    }

    [Fact]
    public async Task UseStoredTenants_ATenantThatTheRegistryGets_CountsAtOnce_D391()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch(static o => o.EnableLogging = false).UseInMemoryStores().UseStoredTenants();
        await using var provider = services.Build();
        var source = provider.GetRequiredService<ITenantSource>();
        var before = await source.GetTenantsAsync(Ct);
        await provider.GetRequiredService<ITenantRegistryStore>().SaveTenantAsync(new TenantEntry
        {
            Tenant = _t1.Tenant!.Value,
            DisplayName = null,
            Description = null,
            Revision = 1,
            LastModifiedAtUtc = Now,
        }, Ct);

        // Act
        var after = await source.GetTenantsAsync(Ct);

        // Assert
        Assert.Empty(before.Value);
        Assert.Equal([_t1.Tenant!.Value], after.Value);
    }

    [Fact]
    public async Task UseTenantQueriesAndUseTenantCommands_TwoSelectionsEach_NameBothSetupMethods_D394()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseInMemoryStores()
            .UseTenantQueries(static (_, _) => Substitute.For<ITenantQueries>(), "UseFirstClient")
            .UseTenantQueries(static (_, _) => Substitute.For<ITenantQueries>(), "UseSecondClient")
            .UseTenantCommands(static (_, _) => Substitute.For<ITenantCommands>(), "UseFirstClient")
            .UseTenantCommands(static (_, _) => Substitute.For<ITenantCommands>(), "UseSecondClient");
        await using var provider = services.Build();

        // Act
        var exception = Record.Exception(provider.GetRequiredService<IStartupValidator>().Validate);

        // Assert
        Assert.Equal(
            ["ITenantCommands", "ITenantQueries"],
            Assert.IsType<OptionsValidationException>(exception).Failures
                .Where(static failure => failure.StartsWith("UseFirstClient and UseSecondClient select an implementation of ", StringComparison.Ordinal))
                .Select(static failure => failure["UseFirstClient and UseSecondClient select an implementation of ".Length..failure.IndexOf('.', StringComparison.Ordinal)])
                .Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task UseStorageForEachTenant_NoTenantSource_FailsTheStartupValidation_D393()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseStorageForEachTenant(
            static (_, key) => new InMemoryInboxStore().For(key), static (_, _) => new InMemoryInboxStore(),
            static (_, key) => new InMemoryOutboxStore().For(key), static (_, _) => new InMemoryOutboxStore()); // no tenant source
        await using var provider = services.Build();

        // Act
        var exception = Record.Exception(provider.GetRequiredService<IStartupValidator>().Validate);

        // Assert
        Assert.Single(
            Assert.IsType<OptionsValidationException>(exception).Failures,
            static failure => failure.StartsWith("UseStorageForEachTenant needs a tenant source", StringComparison.Ordinal));
    }

    [Fact]
    public async Task UseStorageForEachTenant_WithTheSelectedSource_ClaimsTheTenantsOfThatSource_D393()
    {
        // Arrange
        var source = ATenantSourceOfT1();
        var services = TestHost.CreateServices();
        services.AddKeyedSingleton(KeyedService.AnyKey, static (_, _) => new InMemoryInboxStore());
        services.AddKeyedSingleton(KeyedService.AnyKey, static (_, _) => new InMemoryOutboxStore());
        services.AddMsgHatch(static o => o.EnableLogging = false).UseTenantSource(_ => source).UseStorageForEachTenant(
            static (tenantServices, key) => tenantServices.GetRequiredKeyedService<InMemoryInboxStore>(key).For(key),
            static (services, key) => services.GetRequiredKeyedService<InMemoryInboxStore>(key),
            static (tenantServices, key) => tenantServices.GetRequiredKeyedService<InMemoryOutboxStore>(key).For(key),
            static (services, key) => services.GetRequiredKeyedService<InMemoryOutboxStore>(key));
        await using var provider = services.Build();
        await provider.GetRequiredKeyedService<IOutboxStore>(_t1).AddAsync([TestMessages.AnOutgoingMessage(tenant: _t1.Tenant, channel: TestChannel.Id)], Ct);

        // Act
        var claim = await provider.GetRequiredService<IOutboxDispatchStore>().ClaimDueAsync(TestChannel.Id, 10, Now, TimeSpan.FromSeconds(30), Ct);

        // Assert
        Assert.Equal(_t1.Tenant, Assert.Single(claim.Value.Messages).Tenant);
        _ = source.Received(1).GetTenantsAsync(Ct);
    }

    [Fact]
    public async Task UseTenantSource_OneSharedStorage_PassesTheStartupValidation_D393()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch(static o => o.Roles = MsgHatchRoles.Consumer).UseInMemoryStores().UseTenantSource(static _ => Substitute.For<ITenantSource>());
        await using var provider = services.Build();

        // Act
        var exception = Record.Exception(provider.GetRequiredService<IStartupValidator>().Validate);

        // Assert
        Assert.Null(exception);
    }

    [Fact]
    public async Task UseTenantSource_LoggingEnabled_ResolvesTheSourceAsItsLoggingWrapper()
    {
        // Arrange
        var source = ATenantSourceOfT1();
        source.ContainsAsync(_t1.Tenant!.Value, Arg.Any<CancellationToken>()).Returns(FailureOr<bool>.ForValue(true));
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseInMemoryStores().UseTenantSource(_ => source);
        await using var provider = services.Build();

        // Act
        var known = await provider.GetRequiredService<ITenantSource>().ContainsAsync(_t1.Tenant!.Value, Ct);

        // Assert
        Assert.Equal((true, 1503), (known.Value, Assert.Single(provider.LogRecords()).Id.Id));
    }

    [Fact]
    public async Task UseTenantSource_TypeOfTheHost_CreatesThatTypeWithTheServicesOfTheHost()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddSingleton(new FixedTenants([_t1.Tenant!.Value]));
        services.AddMsgHatch(static o => o.EnableLogging = false).UseInMemoryStores().UseTenantSource<FixedTenantSource>();
        await using var provider = services.Build();
        var source = provider.GetRequiredService<ITenantSource>();

        // Act
        var tenants = await source.GetTenantsAsync(Ct);

        // Assert
        Assert.IsType<FixedTenantSource>(source);
        Assert.Equal([_t1.Tenant!.Value], tenants.Value);
    }

    [Fact]
    public async Task UseTenantCacheThenUseStoredTenants_ValueInCodeAndInTheConfiguration_TheValueInCodeWins()
    {
        // Arrange
        var services = TestHost.CreateServices(configuration: TenantCacheConfiguration());
        services.AddMsgHatch().UseInMemoryStores()
            .UseTenantCache(static _ => Substitute.For<ITenantCacheBackend>(), static o => o.Expiration = TimeSpan.FromSeconds(10))
            .UseStoredTenants();
        await using var provider = services.Build();

        // Act
        var options = provider.GetRequiredService<IOptions<TenantCacheOptions>>().Value;

        // Assert
        Assert.Equal((TimeSpan.FromSeconds(10), "configured:tenants"), (options.Expiration, options.KeyPrefix));
    }

    [Fact]
    public async Task UseStoredTenantsThenUseTenantCache_ValueInCodeAndInTheConfiguration_TheValueInCodeWins()
    {
        // Arrange
        var services = TestHost.CreateServices(configuration: TenantCacheConfiguration());
        services.AddMsgHatch().UseInMemoryStores()
            .UseStoredTenants()
            .UseTenantCache(static _ => Substitute.For<ITenantCacheBackend>(), static o => o.Expiration = TimeSpan.FromSeconds(10));
        await using var provider = services.Build();

        // Act
        var options = provider.GetRequiredService<IOptions<TenantCacheOptions>>().Value;

        // Assert
        Assert.Equal((TimeSpan.FromSeconds(10), "configured:tenants"), (options.Expiration, options.KeyPrefix));
    }

    private static Dictionary<string, string?> TenantCacheConfiguration() => new()
    {
        ["MsgHatch:TenantCache:Expiration"] = "00:00:05",
        ["MsgHatch:TenantCache:KeyPrefix"] = "configured:tenants",
    };
}
