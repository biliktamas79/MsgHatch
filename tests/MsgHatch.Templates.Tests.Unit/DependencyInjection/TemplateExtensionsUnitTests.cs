using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Templates.DependencyInjection;
using MsgHatch.Templates.Management;
using MsgHatch.Templates.Placeholders;
using MsgHatch.Templates.Tests.Unit.TestTypes;
using NSubstitute;

namespace MsgHatch.Templates.Tests.Unit.DependencyInjection;

/// <summary>
/// The options of <c>UseFileTemplates</c> and of the parse caches under the root of the configuration sections (D328, D329,
/// D500), and the folder of each tenant of <c>UseTenantFileTemplates</c> (D385).
/// </summary>
public sealed class TemplateExtensionsUnitTests(TemplateFolder folder) : IClassFixture<TemplateFolder>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static TheoryData<string, bool, bool, int> HostStoreDisposeRows => new()
    {
        { "UseTemplateStore", true, false, 1 },
        { "UseTemplateStore", false, false, 1 },
        { "UseTenantTemplateStore", true, true, 1 },
        { "UseTenantTemplateStore", false, true, 1 },
    };

    [Theory]
    [MemberData(nameof(HostStoreDisposeRows))]
    public async Task UseTemplateStore_StoreOfTheHostWithLoggingOn_GetsTheDisposesOfLoggingOff_D597(
        string row, bool enableLogging, bool storeOfEachTenant, int expectedDisposes)
    {
        // Arrange
        var store = (ITemplateStore)Substitute.For([typeof(ITemplateStore), typeof(IDisposable)], []);
        var services = TestHost.CreateServices();
        var builder = services.AddMsgHatch(o => o.EnableLogging = enableLogging);
        _ = storeOfEachTenant ? builder.UseTenantTemplateStore((_, _) => store) : builder.UseTemplateStore(_ => store);
        var provider = services.Build();
        _ = storeOfEachTenant ? provider.GetRequiredKeyedService<ITemplateStore>(TenantKey.None) : provider.GetRequiredService<ITemplateStore>();

        // Act
        await provider.DisposeAsync();

        // Assert
        Assert.Equal((row, enableLogging, expectedDisposes), (row, enableLogging, DisposesOf(store)));
    }

    public static TheoryData<string, bool, int> HostWritableStoreDisposeRows => new()
    {
        { "a store with a writer", true, 1 },
        { "a store with a writer", false, 1 },
    };

    [Theory]
    [MemberData(nameof(HostWritableStoreDisposeRows))]
    public async Task UseTemplateStore_StoreOfTheHostWithAWriterAndLoggingOn_GetsTheDisposesOfLoggingOff_D597(string row, bool enableLogging, int expectedDisposes)
    {
        // Arrange
        var store = (ITemplateStore)Substitute.For([typeof(ITemplateStore), typeof(ITemplateWriter), typeof(IDisposable)], []);
        var services = TestHost.CreateServices();
        services.AddMsgHatch(o => o.EnableLogging = enableLogging).UseTemplateStore(_ => store);
        var provider = services.Build();
        _ = provider.GetRequiredService<ITemplateStore>();

        // Act
        await provider.DisposeAsync();

        // Assert
        Assert.Equal((row, enableLogging, expectedDisposes), (row, enableLogging, DisposesOf(store)));
    }

    public static TheoryData<string, bool, int> HostManagementDisposeRows => new()
    {
        { "UseTemplateQueries", true, 2 },
        { "UseTemplateQueries", false, 2 },
        { "UseTemplateCommands", true, 2 },
        { "UseTemplateCommands", false, 2 },
    };

    [Theory]
    [MemberData(nameof(HostManagementDisposeRows))]
    public async Task Dispose_ManagementServiceOfTheHostWithLoggingOn_GetsTheDisposesOfLoggingOff_D597(string row, bool enableLogging, int expectedDisposes)
    {
        // Arrange
        var services = TestHost.CreateServices();
        var builder = services.AddMsgHatch(o => o.EnableLogging = enableLogging);
        var (host, resolve) = RegisterAManagementService(builder, row);
        var provider = services.Build();
        var scope = provider.CreateAsyncScope();
        _ = resolve(scope.ServiceProvider);

        // Act
        await scope.DisposeAsync();
        await provider.DisposeAsync();

        // Assert
        Assert.Equal((row, enableLogging, expectedDisposes), (row, enableLogging, DisposesOf(host)));
    }

    private static (object Host, Func<IServiceProvider, object> Resolve) RegisterAManagementService(MsgHatchBuilder builder, string row) => row switch
    {
        "UseTemplateQueries" => Registered<ITemplateQueries>(host => builder.UseTemplateQueries((_, _) => host), static p => p.GetRequiredService<ITemplateQueries>()),
        "UseTemplateCommands" => Registered<ITemplateCommands>(host => builder.UseTemplateCommands((_, _) => host), static p => p.GetRequiredService<ITemplateCommands>()),
        _ => throw new ArgumentOutOfRangeException(nameof(row), row, "The row has no registration."),
    };

    private static (object Host, Func<IServiceProvider, object> Resolve) Registered<T>(Action<T> register, Func<IServiceProvider, object> resolve)
        where T : class
    {
        var host = (T)Substitute.For([typeof(T), typeof(IDisposable)], []);
        register(host);
        return (host, resolve);
    }

    [Theory]
    [InlineData("..", "%2E%2E")] // a tenant id that names the folder above the root
    [InlineData("/var/www/site", "%2^fvar%2^fwww%2^fsite")] // a tenant id that is a rooted path
    [InlineData("North", "^north")]
    public async Task UseTenantFileTemplates_TenantId_ReadsTheTemplatesOfTheEscapedFolderUnderTheRoot_D385(string tenant, string tenantFolder)
    {
        // Arrange
        const string text = "Subject of the tenant";
        var root = Path.Combine(folder.Parent, "tenants");
        Directory.CreateDirectory(Path.Combine(root, tenantFolder));
        await File.WriteAllTextAsync(Path.Combine(root, tenantFolder, "TestEvent.en.subject.txt"), text, Ct);
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseTenantFileTemplates(root);
        await using var provider = services.Build();
        var store = provider.GetRequiredKeyedService<ITemplateStore>(TenantKey.For(new TenantId(tenant)));

        // Act
        var source = await store.FindAsync(new TemplateLookup(new MessageType("TestEvent"), "en", Scope: null, "subject", TemplatePartKind.PlainText), Ct);

        // Assert
        Assert.Equal(text, source.Value?.Text);
    }

    [Fact]
    public async Task UseTenantFileTemplates_TenantWithNoFolder_GivesAMiss()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseTenantFileTemplates(folder.Root); // the root folder exists, and the tenant has no folder
        await using var provider = services.Build();
        var store = provider.GetRequiredKeyedService<ITemplateStore>(TenantKey.For(new TenantId("new-tenant")));

        // Act
        var source = await store.FindAsync(new TemplateLookup(new MessageType("TestEvent"), "en", Scope: null, "subject", TemplatePartKind.PlainText), Ct);

        // Assert
        Assert.Equal((false, (TemplateSource?)null), (source.IsFailure, source.Value));
    }

    [Fact]
    public async Task UseTenantFileTemplates_NoRootFolder_GivesUnavailable()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseTenantFileTemplates(Path.Combine(folder.Parent, "not-mounted")); // the root folder does not exist
        await using var provider = services.Build();
        var store = provider.GetRequiredKeyedService<ITemplateStore>(TenantKey.For(new TenantId("north")));

        // Act
        var source = await store.FindAsync(new TemplateLookup(new MessageType("TestEvent"), "en", Scope: null, "subject", TemplatePartKind.PlainText), Ct);

        // Assert
        Assert.Equal(FailureTypes.Unavailable, source.Failure?.Type);
    }

    [Fact]
    public async Task UseTenantFileTemplates_KeyWithNoTenant_ThrowsInvalidOperationExceptionAtTheResolve_D385()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseTenantFileTemplates(folder.Root);
        await using var provider = services.Build();

        // Act
        var exception = Record.Exception(() => provider.GetRequiredKeyedService<ITemplateStore>(TenantKey.None));

        // Assert
        Assert.IsType<InvalidOperationException>(exception);
    }

    [Fact]
    public async Task AddTemplateEngine_ConfigSectionPath_BindsTheCacheOptionsUnderTheRoot_D500()
    {
        // Arrange
        var services = TestHost.CreateServices(configuration: new Dictionary<string, string?>
        {
            ["Messaging:TemplateCache:MaxEntries"] = "7",
            ["MsgHatch:TemplateCache:MaxEntries"] = "9",
        });
        services.AddMsgHatch(configSectionPath: "Messaging").UseTemplateStore(_ => Substitute.For<ITemplateStore>())
            .AddOrderEmailEngine(PlaceholderTemplates.Engine<OrderEmail>);
        await using var provider = services.Build();

        // Act
        var options = provider.GetRequiredService<IOptions<TemplateCacheOptions>>().Value;

        // Assert
        Assert.Equal(7, options.MaxEntries);
    }

    [Fact]
    public void AddTemplateEngine_TwoRegistrations_BindsTheCacheOptionsOneTime_D500()
    {
        // Arrange
        var services = TestHost.CreateServices();
        var builder = services.AddMsgHatch().UseTemplateStore(_ => Substitute.For<ITemplateStore>());

        // Act
        builder.AddOrderEmailEngine(PlaceholderTemplates.Engine<OrderEmail>).AddOrderEmailEngine(PlaceholderTemplates.Engine<OrderEmail>, messageType: "OtherEvent");

        // Assert
        Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(IConfigureOptions<TemplateCacheOptions>));
    }

    [Fact]
    public async Task UseFileTemplates_ConfigSectionPath_BindsTheOptionsUnderTheRoot()
    {
        // Arrange
        const string rootPath = "root-templates";
        var services = TestHost.CreateServices(configuration: new Dictionary<string, string?>
        {
            ["Messaging:FileTemplates:RootPath"] = rootPath,
            ["MsgHatch:FileTemplates:RootPath"] = "default-templates",
        });
        services.AddMsgHatch(configSectionPath: "Messaging").UseFileTemplates();
        await using var provider = services.Build();

        // Act
        var options = provider.GetRequiredService<IOptions<FileTemplateOptions>>().Value;

        // Assert
        Assert.Equal(rootPath, options.RootPath);
    }

    private static int DisposesOf(object host) =>
        host.ReceivedCalls().Count(static call => call.GetMethodInfo().Name == nameof(IDisposable.Dispose));
}
