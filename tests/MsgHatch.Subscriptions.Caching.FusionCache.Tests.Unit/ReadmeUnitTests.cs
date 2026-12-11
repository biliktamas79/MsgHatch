using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Subscriptions.Caching;
using MsgHatch.Subscriptions.Caching.FusionCache.DependencyInjection;
using MsgHatch.Subscriptions.DependencyInjection;
using MsgHatch.Subscriptions.Caching.FusionCache.Tests.Unit.TestTypes;
using MsgHatch.Subscriptions.Tests.Unit.TestTypes;
using MsgHatch.Tests.Shared;
using ZiggyCreatures.Caching.Fusion;

namespace MsgHatch.Subscriptions.Caching.FusionCache.Tests.Unit;

/// <summary>The examples of the README of the package run as tests, and the README check compares them (D311).</summary>
public sealed class ReadmeUnitTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void Readme_Snippets_EqualTheirSources() => ReadmeCheck.AssertSnippets();

    [Fact]
    public void Readme_OptionsTables_NameEachOption() => ReadmeCheck.AssertOptionsTables(typeof(SubscriptionCacheOptions));

    [Fact]
    public async Task UseFusionSubscriptionCache_SettingsOfTheReadme_ResolvesTheCache()
    {
        // Arrange
        var services = TestHost.CreateServices(configuration: ReadmeCheck.ReadSettings("options.json"));
        services.AddMsgHatch().UseInMemoryStores();

        // Act
        #region readme:setup
        services.AddMsgHatch()
            .UseSubscriptions()
            .UseInMemorySubscriptionStore()
            .UseFusionSubscriptionCache();
        #endregion
        await using var provider = services.Build();

        // Assert
        Assert.NotNull(provider.GetRequiredService<ISubscriptionCache>());
        Assert.Equal(TimeSpan.FromMinutes(1), provider.GetRequiredService<IOptions<SubscriptionCacheOptions>>().Value.Expiration);
    }

    [Fact]
    public async Task UseFusionSubscriptionCache_LogSettingsOfTheReadme_HideTheCallRecordsOfFusionCache()
    {
        // Arrange
        var settings = new ConfigurationBuilder().AddInMemoryCollection(ReadmeCheck.ReadSettings("logging.json")).Build();
        var services = TestHost.CreateServices();
        services.AddLogging(logging => logging.AddConfiguration(settings.GetSection("Logging")));
        services.AddMsgHatch().UseInMemoryStores();
        services.AddMsgHatch().UseSubscriptions().UseInMemorySubscriptionStore().UseFusionSubscriptionCache();
        await using var provider = services.Build();
        var cache = provider.GetRequiredService<IFusionCacheProvider>().GetCache(FusionCacheSubscriptionBackendTestData.CacheName);

        // Act
        await cache.TryGetAsync<string>("msghatch:sub:n:A:d", token: Ct);

        // Assert
        Assert.DoesNotContain(provider.LogRecords(), static record => record.Category?.StartsWith("ZiggyCreatures.Caching.Fusion", StringComparison.Ordinal) == true);
    }

    [Fact]
    public async Task UseFusionSubscriptionCache_ExpirationInCode_UsesTheValueOfTheCode()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseInMemoryStores();

        // Act
        #region readme:setup-code
        services.AddMsgHatch()
            .UseSubscriptions()
            .UseInMemorySubscriptionStore()
            .UseFusionSubscriptionCache(o => o.Expiration = TimeSpan.FromMinutes(5));
        #endregion
        await using var provider = services.Build();

        // Assert
        Assert.Equal(TimeSpan.FromMinutes(5), provider.GetRequiredService<IOptions<SubscriptionCacheOptions>>().Value.Expiration);
    }
}
