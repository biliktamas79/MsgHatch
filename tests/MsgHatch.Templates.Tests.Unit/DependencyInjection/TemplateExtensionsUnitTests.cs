using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Identity;
using MsgHatch.Templates.DependencyInjection;
using MsgHatch.Templates.Tests.Unit.TestTypes;

namespace MsgHatch.Templates.Tests.Unit.DependencyInjection;

/// <summary>
/// The options of <c>UseFileTemplates</c> under the root of the configuration sections (D328, D329), and the folder of
/// each tenant of <c>UseTenantFileTemplates</c> (D385).
/// </summary>
public sealed class TemplateExtensionsUnitTests(TemplateFolder folder) : IClassFixture<TemplateFolder>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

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
}
