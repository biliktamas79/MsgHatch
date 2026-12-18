using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MsgHatch.Templates.DependencyInjection;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Templates;
using MsgHatch.Templates.Tests.Unit.TestTypes;
using NSubstitute;

namespace MsgHatch.Templates.Tests.Unit;

/// <summary>The standard logging wrapper tests for <see cref="ITemplateStore"/>, as the shared and as the tenant template store.</summary>
public sealed class TemplateStoreLoggingWrapperUnitTests
{
    private const string _address = "client1@example.com";
    private static readonly TenantKey _t1 = TenantKey.For(new TenantId("t1"));
    private const string _scope = "100";
    private static readonly TemplateLookup _lookup = new(new MessageType("TestEvent"), "en", _scope, "subject", TemplatePartKind.PlainText);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task FindAsync_InnerSource_ReturnsItUnchanged()
    {
        // Arrange
        var source = ASource("Order shipped");
        var inner = AStore(FailureOr<TemplateSource?>.ForValue(source));
        await using var provider = BuildWithSharedStore(inner);

        // Act
        var result = await provider.GetRequiredService<ITemplateStore>().FindAsync(_lookup, Ct);

        // Assert
        Assert.Same(source, result.Value);
        await inner.Received(1).FindAsync(_lookup, Ct);
    }

    [Fact]
    public async Task FindAsync_InnerError_ReturnsTheSameError()
    {
        // Arrange
        var error = new Failure(FailureTypes.Unavailable);
        var inner = AStore(error);
        await using var provider = BuildWithSharedStore(inner);

        // Act
        var result = await provider.GetRequiredService<ITemplateStore>().FindAsync(_lookup, Ct);

        // Assert
        Assert.Same(error, result.Failure);
        await inner.Received(1).FindAsync(_lookup, Ct);
    }

    [Fact]
    public async Task FindAsync_TransientError_LogsAWarningWithItsEventId()
    {
        // Arrange
        var inner = AStore(new Failure(FailureTypes.Unavailable));
        await using var provider = BuildWithSharedStore(inner);

        // Act
        await provider.GetRequiredService<ITemplateStore>().FindAsync(_lookup, Ct);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal((LogLevel.Warning, 2001), (record.Level, record.Id.Id));
        await inner.Received(1).FindAsync(_lookup, Ct);
    }

    [Fact]
    public async Task FindAsync_PermanentError_LogsAnErrorWithItsEventId()
    {
        // Arrange
        var inner = AStore(new Failure(FailureTypes.SerializationFailed));
        await using var provider = BuildWithSharedStore(inner);

        // Act
        await provider.GetRequiredService<ITemplateStore>().FindAsync(_lookup, Ct);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal((LogLevel.Error, 2001), (record.Level, record.Id.Id));
        await inner.Received(1).FindAsync(_lookup, Ct);
    }

    [Fact]
    public async Task FindAsync_CancelledError_LogsInformationWithItsEventId()
    {
        // Arrange
        var inner = AStore(new Failure(FailureTypes.OperationCancelled));
        await using var provider = BuildWithSharedStore(inner);

        // Act
        await provider.GetRequiredService<ITemplateStore>().FindAsync(_lookup, Ct);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal((LogLevel.Information, 2001, _scope), (record.Level, record.Id.Id, record.GetStructuredStateValue("CompanyId")));
        await inner.Received(1).FindAsync(_lookup, Ct);
    }

    [Fact]
    public async Task UseTemplateStore_HostWithNoLoggingServices_GivesTheResultOfTheInnerStore()
    {
        // Arrange
        var source = ASource("Order shipped");
        var inner = AStore(FailureOr<TemplateSource?>.ForValue(source));
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        services.AddSingleton<TimeProvider>(TestHost.NewFakeTime());
        services.AddMsgHatch().UseTemplateStore(_ => inner);
        await using var provider = services.Build();

        // Act
        var result = await provider.GetRequiredService<ITemplateStore>().FindAsync(_lookup, Ct);

        // Assert
        Assert.Same(source, result.Value);
        await inner.Received(1).FindAsync(_lookup, Ct);
    }

    [Fact]
    public async Task FindAsync_TenantTemplateStoreOfAKey_LogsTheTenantOfTheKeyAndTheCompanyOfTheScope_D37()
    {
        // Arrange
        var inner = AStore(FailureOr<TemplateSource?>.ForValue(null));
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseTenantTemplateStore((_, _) => inner);
        await using var provider = services.Build();

        // Act
        await provider.GetRequiredKeyedService<ITemplateStore>(_t1).FindAsync(_lookup, Ct);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal(("t1", _scope, 2000), (record.GetStructuredStateValue("Tenant"), record.GetStructuredStateValue("CompanyId"), record.Id.Id));
        await inner.Received(1).FindAsync(_lookup, Ct);
    }

    [Fact]
    public async Task FindAsync_TemplateWithAnAddressInItsText_NoLogRecordContainsTheText()
    {
        // Arrange
        var inner = AStore(FailureOr<TemplateSource?>.ForValue(ASource($"Order for {_address}")));
        await using var provider = BuildWithSharedStore(inner);

        // Act
        await provider.GetRequiredService<ITemplateStore>().FindAsync(_lookup, Ct);

        // Assert
        Assert.NotEmpty(provider.LogRecords());
        Assert.DoesNotContain(provider.LogRecords(), static record => record.ContainsText(_address));
        await inner.Received(1).FindAsync(_lookup, Ct);
    }

    [Fact]
    public async Task UseTemplateStore_EnableLoggingFalse_RegistersNoLoggingWrapper()
    {
        // Arrange
        var inner = AStore(FailureOr<TemplateSource?>.ForValue(null));
        await using var provider = BuildWithSharedStore(inner, enableLogging: false);

        // Act
        var store = provider.GetRequiredService<ITemplateStore>();

        // Assert
        Assert.Same(inner, store);
    }

    [Fact]
    public async Task RenderVersion_InnerStore_GivesTheTextOfTheInnerStore()
    {
        // Arrange
        const long version = 7;
        const string versionText = "Version seven";
        var inner = AStore(FailureOr<TemplateSource?>.ForValue(null));
        inner.RenderVersion(version).Returns(versionText);
        await using var provider = BuildWithSharedStore(inner);

        // Act
        var text = provider.GetRequiredService<ITemplateStore>().RenderVersion(version);

        // Assert
        Assert.Equal(versionText, text);
    }

    [Fact]
    public void RenderVersion_StoreWithNoTextOfItsOwn_GivesTheNumberInTheInvariantCulture()
    {
        // Act
        var text = ((ITemplateStore)new EmptyTemplateStore()).RenderVersion(1_234_567);

        // Assert
        Assert.Equal("1234567", text);
    }

    [Fact]
    public async Task FindAsync_StoreErrorWithAnException_LogsTheException()
    {
        // Arrange
        var expected = new Failure(FailureTypes.Unavailable, "IOException (0x80070020)", new IOException("The text of the provider."));
        var inner = AStore(expected);
        await using var provider = BuildWithSharedStore(inner);

        // Act
        await provider.GetRequiredService<ITemplateStore>().FindAsync(_lookup, Ct);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal(
            (expected.Exception, LogLevel.Warning, 2001, expected.Message),
            (record.Exception, record.Level, record.Id.Id, record.GetStructuredStateValue("ErrorMessage")));
        await inner.Received(1).FindAsync(_lookup, Ct);
    }

    [Fact]
    public async Task FindAsync_StoreErrorWithNoException_LogsNoException()
    {
        // Arrange
        var inner = AStore(new Failure(FailureTypes.Unavailable, "IOException (0x80070020)"));
        await using var provider = BuildWithSharedStore(inner);

        // Act
        await provider.GetRequiredService<ITemplateStore>().FindAsync(_lookup, Ct);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal(((Exception?)null, 2001), (record.Exception, record.Id.Id));
        await inner.Received(1).FindAsync(_lookup, Ct);
    }

    private static TemplateSource ASource(string subject) =>
        PlaceholderTemplateTestData.ASource(subject);

    private static ITemplateStore AStore(FailureOr<TemplateSource?> result)
    {
        var store = Substitute.For<ITemplateStore>();
        store.FindAsync(default, Ct).ReturnsForAnyArgs(ValueTask.FromResult(result));
        return store;
    }

    private static ServiceProvider BuildWithSharedStore(ITemplateStore inner, bool enableLogging = true)
    {
        var services = TestHost.CreateServices();
        services.AddMsgHatch(o => o.EnableLogging = enableLogging).UseTemplateStore(_ => inner);
        return services.Build();
    }

    [Fact]
    public async Task FindFileAsync_InnerFile_ReturnsItUnchanged()
    {
        // Arrange
        var file = new TemplateFile(new TemplateKey("terms", 1), new byte[] { 1, 2 });
        var inner = AFileStore(FailureOr<TemplateFile?>.ForValue(file));
        await using var provider = BuildWithSharedStore(inner);

        // Act
        var result = await provider.GetRequiredService<ITemplateStore>().FindFileAsync(_fileLookup, Ct);

        // Assert
        Assert.Same(file, result.Value);
        await inner.Received(1).FindFileAsync(_fileLookup, Ct);
    }

    [Fact]
    public async Task FindFileAsync_TenantTemplateStoreOfAKey_LogsTheTenantTheCompanyAndTheFoundFlagAtTheDebugLevel_D37()
    {
        // Arrange
        var inner = AFileStore(FailureOr<TemplateFile?>.ForValue(null));
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseTenantTemplateStore((_, _) => inner);
        await using var provider = services.Build();

        // Act
        await provider.GetRequiredKeyedService<ITemplateStore>(_t1).FindFileAsync(_fileLookup, Ct);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal(
            ("t1", _scope, "False", LogLevel.Debug, 2033),
            (record.GetStructuredStateValue("Tenant"), record.GetStructuredStateValue("CompanyId"), record.GetStructuredStateValue("Found"), record.Level, record.Id.Id));
        await inner.Received(1).FindFileAsync(_fileLookup, Ct);
    }

    [Fact]
    public async Task FindFileAsync_TransientErrorWithAnException_LogsAWarningWithTheException()
    {
        // Arrange
        var error = new Failure(FailureTypes.Unavailable, "IOException (0x80070020)", new IOException("The text of the provider."));
        var inner = AFileStore(error);
        await using var provider = BuildWithSharedStore(inner);

        // Act
        var result = await provider.GetRequiredService<ITemplateStore>().FindFileAsync(_fileLookup, Ct);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal((error, error.Exception, LogLevel.Warning, 2034), (result.Failure, record.Exception, record.Level, record.Id.Id));
        await inner.Received(1).FindFileAsync(_fileLookup, Ct);
    }

    [Fact]
    public async Task FindFileAsync_NameAndLanguageOfTheLookup_NoLogRecordContainsThem()
    {
        // Arrange
        var lookup = _fileLookup with { Language = "hu-HU", Part = "client-secret-name.pdf" };
        var inner = AFileStore(FailureOr<TemplateFile?>.ForValue(null));
        await using var provider = BuildWithSharedStore(inner);

        // Act
        await provider.GetRequiredService<ITemplateStore>().FindFileAsync(lookup, Ct);

        // Assert
        Assert.NotEmpty(provider.LogRecords());
        Assert.DoesNotContain(provider.LogRecords(), static record => record.ContainsText("client-secret-name") || record.ContainsText("hu-HU"));
        await inner.Received(1).FindFileAsync(lookup, Ct);
    }

    private static readonly TemplateLookup _fileLookup = new(TemplateAttachments.Type, "en", _scope, "terms.pdf", TemplatePartKind.File);

    private static ITemplateStore AFileStore(FailureOr<TemplateFile?> result)
    {
        var store = Substitute.For<ITemplateStore>();
        store.FindFileAsync(default, Ct).ReturnsForAnyArgs(ValueTask.FromResult(result));
        return store;
    }
}
