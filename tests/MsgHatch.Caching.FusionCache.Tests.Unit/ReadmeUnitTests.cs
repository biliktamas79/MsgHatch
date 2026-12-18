using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MsgHatch.Caching.FusionCache.DependencyInjection;
using MsgHatch.Domain.Caching;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Tests.Unit.TestTypes;
using MsgHatch.Tests.Shared;

namespace MsgHatch.Caching.FusionCache.Tests.Unit;

/// <summary>The examples of the README of the package run as tests, and the README check compares them (D311).</summary>
public sealed class ReadmeUnitTests
{
    [Fact]
    public void Readme_Snippets_EqualTheirSources() => ReadmeCheck.AssertSnippets();

    [Fact]
    public void Readme_OptionsTables_NameEachOption() => ReadmeCheck.AssertOptionsTables(typeof(TenantCacheOptions));

    [Fact]
    public async Task UseFusionTenantCache_SettingsOfTheReadme_ResolvesTheBackendAndTheOptions()
    {
        // Arrange
        var services = TestHost.CreateServices(configuration: ReadmeCheck.ReadSettings("options.json"));

        // Act
        #region readme:setup
        services.AddMsgHatch()
            .UseInMemoryStores()
            .UseStoredTenants()
            .UseFusionTenantCache();
        #endregion
        await using var provider = services.Build();

        // Assert
        Assert.Equal("FusionCacheTenantBackend", provider.GetRequiredService<ITenantCacheBackend>().GetType().Name);
        var options = provider.GetRequiredService<IOptions<TenantCacheOptions>>().Value;
        Assert.Equal((TimeSpan.FromMinutes(1), "shop:tenants"), (options.Expiration, options.KeyPrefix));
    }
}
