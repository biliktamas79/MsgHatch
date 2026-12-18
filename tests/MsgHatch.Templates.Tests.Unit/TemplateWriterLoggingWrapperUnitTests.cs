using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Templates;
using MsgHatch.Templates.DependencyInjection;
using MsgHatch.Templates.Tests.Unit.TestTypes;
using NSubstitute;

namespace MsgHatch.Templates.Tests.Unit;

/// <summary>
/// The standard logging wrapper tests for <see cref="ITemplateWriter"/> (D218): the wrapper of a writable store is a
/// writer too, and the wrapper of a read-only store is not.
/// </summary>
public sealed class TemplateWriterLoggingWrapperUnitTests
{
    private const string _text = "Order for client1@example.com";
    private static readonly TenantKey _t1 = TenantKey.For(new TenantId("t1"));
    private const string _scope = "100";
    private static readonly TemplateLookup _lookup = new(new MessageType("TestEvent"), "en", _scope, "subject", TemplatePartKind.PlainText);
    private static readonly TemplateQuery _query = new() { Type = _lookup.Type, Scope = _scope };
    private static readonly TemplateEntry _entry = new(_lookup, 638_000_000_000_000_001);
    private static readonly TemplateLookup _fileLookup = new(TemplateAttachments.Type, "hu-HU", _scope, "terms.pdf", TemplatePartKind.File);
    private static readonly byte[] _fileBytes = [0x25, 0x50, 0x44];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UseTemplateStore_WritableStore_ResolvesAsAWriterThatGivesTheResultOfTheInnerWriter(bool enableLogging)
    {
        // Arrange
        var inner = AWritableStore();
        await using var provider = BuildWithSharedStore(inner, enableLogging);

        // Act
        var result = await ((ITemplateWriter)provider.GetRequiredService<ITemplateStore>()).SaveAsync(_lookup, _text, 0, Ct);

        // Assert
        Assert.Same(_entry, result.Value);
        await ((ITemplateWriter)inner).Received(1).SaveAsync(_lookup, _text, 0, Ct);
    }

    [Fact]
    public async Task UseTemplateStore_ReadOnlyStore_ResolvesAsNoWriter()
    {
        // Arrange
        await using var provider = BuildWithSharedStore(Substitute.For<ITemplateStore>());

        // Act
        var store = provider.GetRequiredService<ITemplateStore>();

        // Assert
        Assert.False(store is ITemplateWriter);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UseFileTemplates_LoggingOnOrOff_ResolvesTheSharedStoreAsAWriter(bool enableLogging)
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch(o => o.EnableLogging = enableLogging).UseFileTemplates(Path.Combine(Path.GetTempPath(), "msghatch-tests", "writer"));
        await using var provider = services.Build();

        // Act
        var store = provider.GetRequiredService<ITemplateStore>();

        // Assert
        Assert.True(store is ITemplateWriter);
    }

    [Fact]
    public async Task UseEmbeddedTemplates_SharedStore_ResolvesAsNoWriter()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseEmbeddedTemplates(Assembly.GetExecutingAssembly(), "MsgHatch.Templates.Tests.Unit.TemplateFiles");
        await using var provider = services.Build();

        // Act
        var store = provider.GetRequiredService<ITemplateStore>();

        // Assert
        Assert.False(store is ITemplateWriter);
    }

    [Fact]
    public async Task UseTenantTemplateStore_FileStoreOfATenant_ResolvesAsAWriter()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseTenantTemplateStore(static (_, key) =>
            new FileSystemTemplateStore(Path.Combine(Path.GetTempPath(), "msghatch-tests", key.Tenant!.Value.Value)));
        await using var provider = services.Build();

        // Act
        var store = provider.GetRequiredKeyedService<ITemplateStore>(_t1);

        // Assert
        Assert.True(store is ITemplateWriter);
    }

    [Fact]
    public async Task SaveAsync_Entry_LogsInformationWithItsEventIdAndTheVersionAndNotTheText()
    {
        // Arrange
        var inner = AWritableStore();
        await using var provider = BuildWithSharedStore(inner);

        // Act
        await Writer(provider).SaveAsync(_lookup, _text, 0, Ct);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal(
            (LogLevel.Information, 2010, _entry.Version.ToString(System.Globalization.CultureInfo.InvariantCulture), false, _scope),
            (record.Level, record.Id.Id, record.GetStructuredStateValue("Version"), record.ContainsText(_text), record.GetStructuredStateValue("CompanyId")));
        await ((ITemplateWriter)inner).Received(1).SaveAsync(_lookup, _text, 0, Ct);
    }

    [Fact]
    public async Task SaveAsync_Conflict_LogsAnErrorWithItsEventId()
    {
        // Arrange
        var inner = AWritableStore();
        ((ITemplateWriter)inner).SaveAsync(default, default!, default, Ct)
            .ReturnsForAnyArgs(ValueTask.FromResult<FailureOr<TemplateEntry>>(new Failure(FailureTypes.Conflict)));
        await using var provider = BuildWithSharedStore(inner);

        // Act
        await Writer(provider).SaveAsync(_lookup, _text, 0, Ct);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal(
            (LogLevel.Error, 2011, false, _scope), (record.Level, record.Id.Id, record.ContainsText(_text), record.GetStructuredStateValue("CompanyId")));
        await ((ITemplateWriter)inner).Received(1).SaveAsync(_lookup, _text, 0, Ct);
    }

    [Fact]
    public async Task SaveFileAsync_Entry_LogsInformationWithItsEventIdTheLanguageTheNameTheVersionAndTheBytes_D617()
    {
        // Arrange
        var inner = AWritableStore();
        await using var provider = BuildWithSharedStore(inner);

        // Act
        await Writer(provider).SaveFileAsync(_fileLookup, _fileBytes, 0, Ct);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal(
            (LogLevel.Information, 2035, "hu-HU", "terms.pdf", "638000000000000001", "3", _scope),
            (record.Level, record.Id.Id, record.GetStructuredStateValue("Language"), record.GetStructuredStateValue("Name"), record.GetStructuredStateValue("Version"),
                record.GetStructuredStateValue("Bytes"), record.GetStructuredStateValue("CompanyId")));
        await ((ITemplateWriter)inner).Received(1).SaveFileAsync(_fileLookup, Arg.Any<ReadOnlyMemory<byte>>(), 0, Ct);
    }

    [Fact]
    public async Task DeleteFileAsync_NoError_LogsInformationWithItsEventId_D617()
    {
        // Arrange
        var inner = AWritableStore();
        await using var provider = BuildWithSharedStore(inner);

        // Act
        var error = await Writer(provider).DeleteFileAsync(_fileLookup, Ct);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal((null, LogLevel.Information, 2037, "terms.pdf"), (error, record.Level, record.Id.Id, record.GetStructuredStateValue("Name")));
        await ((ITemplateWriter)inner).Received(1).DeleteFileAsync(_fileLookup, Ct);
    }

    [Fact]
    public async Task DeleteAsync_NoError_LogsInformationWithItsEventId()
    {
        // Arrange
        var inner = AWritableStore();
        await using var provider = BuildWithSharedStore(inner);

        // Act
        var error = await Writer(provider).DeleteAsync(_lookup, Ct);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal((null, LogLevel.Information, 2012, _scope), (error, record.Level, record.Id.Id, record.GetStructuredStateValue("CompanyId")));
        await ((ITemplateWriter)inner).Received(1).DeleteAsync(_lookup, Ct);
    }

    [Fact]
    public async Task DeleteAsync_TransientError_ReturnsTheSameErrorAndLogsAWarningWithItsEventId()
    {
        // Arrange
        var error = new Failure(FailureTypes.Unavailable);
        var inner = AWritableStore();
        ((ITemplateWriter)inner).DeleteAsync(default, Ct).ReturnsForAnyArgs(ValueTask.FromResult<Failure?>(error));
        await using var provider = BuildWithSharedStore(inner);

        // Act
        var result = await Writer(provider).DeleteAsync(_lookup, Ct);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal((error, LogLevel.Warning, 2013, _scope), (result, record.Level, record.Id.Id, record.GetStructuredStateValue("CompanyId")));
        await ((ITemplateWriter)inner).Received(1).DeleteAsync(_lookup, Ct);
    }

    [Fact]
    public async Task ListAsync_Entries_ReturnsThemAndLogsDebugWithTheCount()
    {
        // Arrange
        var inner = AWritableStore();
        await using var provider = BuildWithSharedStore(inner);

        // Act
        var entries = await Writer(provider).ListAsync(_query, Ct);

        // Assert
        Assert.Equal([_entry, _entry], entries.Value);
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal(
            (LogLevel.Debug, 2014, "2", _query.Type!.Value.Name, _scope),
            (record.Level, record.Id.Id, record.GetStructuredStateValue("Count"), record.GetStructuredStateValue("MessageType"),
                record.GetStructuredStateValue("CompanyId")));
        await ((ITemplateWriter)inner).Received(1).ListAsync(_query, Ct);
    }

    [Fact]
    public async Task ListAsync_TransientError_LogsAWarningWithItsEventId()
    {
        // Arrange
        var inner = AWritableStore();
        ((ITemplateWriter)inner).ListAsync(default!, Ct)
            .ReturnsForAnyArgs(ValueTask.FromResult<FailureOr<IReadOnlyList<TemplateEntry>>>(new Failure(FailureTypes.Unavailable)));
        await using var provider = BuildWithSharedStore(inner);

        // Act
        await Writer(provider).ListAsync(_query, Ct);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal(
            (LogLevel.Warning, 2015, _query.Type!.Value.Name, _scope),
            (record.Level, record.Id.Id, record.GetStructuredStateValue("MessageType"), record.GetStructuredStateValue("CompanyId")));
        await ((ITemplateWriter)inner).Received(1).ListAsync(_query, Ct);
    }

    [Fact]
    public async Task SaveAsync_TenantTemplateStoreOfAKey_LogsTheTenantOfTheKey()
    {
        // Arrange
        var inner = AWritableStore();
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseTenantTemplateStore((_, _) => inner);
        await using var provider = services.Build();

        // Act
        await ((ITemplateWriter)provider.GetRequiredKeyedService<ITemplateStore>(_t1)).SaveAsync(_lookup, _text, 0, Ct);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal(("t1", 2010), (record.GetStructuredStateValue("Tenant"), record.Id.Id));
        await ((ITemplateWriter)inner).Received(1).SaveAsync(_lookup, _text, 0, Ct);
    }

    [Fact]
    public async Task RenderVersion_WritableStore_GivesTheTextOfTheInnerStore()
    {
        // Arrange
        const string versionText = "Version of the entry";
        var inner = AWritableStore();
        inner.RenderVersion(_entry.Version).Returns(versionText);
        await using var provider = BuildWithSharedStore(inner);

        // Act
        var text = provider.GetRequiredService<ITemplateStore>().RenderVersion(_entry.Version);

        // Assert
        Assert.Equal((versionText, true), (text, provider.GetRequiredService<ITemplateStore>() is ITemplateWriter));
    }

    public static TheoryData<string, int> FailedEventRows => new()
    {
        { nameof(ITemplateWriter.SaveAsync), 2011 },
        { nameof(ITemplateWriter.DeleteAsync), 2013 },
        { nameof(ITemplateWriter.ListAsync), 2015 },
        { nameof(ITemplateWriter.SaveFileAsync), 2036 },
        { nameof(ITemplateWriter.DeleteFileAsync), 2038 },
    };

    [Theory]
    [MemberData(nameof(FailedEventRows))]
    public async Task Member_StoreErrorWithAnException_LogsTheException(string member, int eventId)
    {
        // Arrange
        var expected = new Failure(FailureTypes.Unavailable, "IOException (0x80070020)", new IOException("The text of the provider."));
        var inner = AWritableStoreOf(expected);
        await using var provider = BuildWithSharedStore(inner);

        // Act
        await CallAsync(Writer(provider), member);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal(
            (expected.Exception, LogLevel.Warning, eventId, expected.Message),
            (record.Exception, record.Level, record.Id.Id, record.GetStructuredStateValue("ErrorMessage")));
        await AssertForwardedOnceAsync((ITemplateWriter)inner, member);
    }

    [Theory]
    [MemberData(nameof(FailedEventRows))]
    public async Task Member_StoreErrorWithNoException_LogsNoException(string member, int eventId)
    {
        // Arrange
        var inner = AWritableStoreOf(new Failure(FailureTypes.Unavailable, "IOException (0x80070020)"));
        await using var provider = BuildWithSharedStore(inner);

        // Act
        await CallAsync(Writer(provider), member);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal(((Exception?)null, eventId), (record.Exception, record.Id.Id));
        await AssertForwardedOnceAsync((ITemplateWriter)inner, member);
    }

    private static async Task CallAsync(ITemplateWriter writer, string member) => _ = member switch
    {
        nameof(ITemplateWriter.SaveAsync) => (await writer.SaveAsync(_lookup, _text, 0, Ct)).Failure,
        nameof(ITemplateWriter.DeleteAsync) => await writer.DeleteAsync(_lookup, Ct),
        nameof(ITemplateWriter.SaveFileAsync) => (await writer.SaveFileAsync(_fileLookup, _fileBytes, 0, Ct)).Failure,
        nameof(ITemplateWriter.DeleteFileAsync) => await writer.DeleteFileAsync(_fileLookup, Ct),
        _ => (await writer.ListAsync(_query, Ct)).Failure,
    };

    private static async Task AssertForwardedOnceAsync(ITemplateWriter inner, string member)
    {
        switch (member)
        {
            case nameof(ITemplateWriter.SaveAsync):
                await inner.Received(1).SaveAsync(_lookup, _text, 0, Ct);
                break;
            case nameof(ITemplateWriter.DeleteAsync):
                await inner.Received(1).DeleteAsync(_lookup, Ct);
                break;
            case nameof(ITemplateWriter.SaveFileAsync):
                await inner.Received(1).SaveFileAsync(_fileLookup, Arg.Any<ReadOnlyMemory<byte>>(), 0, Ct);
                break;
            case nameof(ITemplateWriter.DeleteFileAsync):
                await inner.Received(1).DeleteFileAsync(_fileLookup, Ct);
                break;
            default:
                await inner.Received(1).ListAsync(_query, Ct);
                break;
        }
    }

    private static ITemplateStore AWritableStoreOf(Failure error)
    {
        var store = AWritableStore();
        var writer = (ITemplateWriter)store;
        writer.SaveAsync(default, default!, default, Ct).ReturnsForAnyArgs(ValueTask.FromResult<FailureOr<TemplateEntry>>(error));
        writer.DeleteAsync(default, Ct).ReturnsForAnyArgs(ValueTask.FromResult<Failure?>(error));
        writer.ListAsync(default!, Ct).ReturnsForAnyArgs(ValueTask.FromResult<FailureOr<IReadOnlyList<TemplateEntry>>>(error));
        writer.SaveFileAsync(default, default, default, Ct).ReturnsForAnyArgs(ValueTask.FromResult<FailureOr<TemplateEntry>>(error));
        writer.DeleteFileAsync(default, Ct).ReturnsForAnyArgs(ValueTask.FromResult<Failure?>(error));
        return store;
    }

    private static ITemplateStore AWritableStore()
    {
        var store = Substitute.For<ITemplateStore, ITemplateWriter>();
        var writer = (ITemplateWriter)store;
        writer.SaveAsync(default, default!, default, Ct).ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<TemplateEntry>.ForValue(_entry)));
        writer.DeleteAsync(default, Ct).ReturnsForAnyArgs(ValueTask.FromResult<Failure?>(null));
        writer.ListAsync(default!, Ct).ReturnsForAnyArgs(
            ValueTask.FromResult(FailureOr<IReadOnlyList<TemplateEntry>>.ForValue([_entry, _entry])));
        writer.SaveFileAsync(default, default, default, Ct).ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<TemplateEntry>.ForValue(_entry with { Lookup = _fileLookup })));
        writer.DeleteFileAsync(default, Ct).ReturnsForAnyArgs(ValueTask.FromResult<Failure?>(null));
        return store;
    }

    private static ITemplateWriter Writer(IServiceProvider provider) => (ITemplateWriter)provider.GetRequiredService<ITemplateStore>();

    private static ServiceProvider BuildWithSharedStore(ITemplateStore inner, bool enableLogging = true)
    {
        var services = TestHost.CreateServices();
        services.AddMsgHatch(o => o.EnableLogging = enableLogging).UseTemplateStore(_ => inner);
        return services.Build();
    }

    [Fact]
    public async Task FindFileAsync_WritableStore_GivesTheFileOfTheInnerStore()
    {
        // Arrange
        var lookup = new TemplateLookup(TemplateAttachments.Type, "en", _scope, "terms.pdf", TemplatePartKind.File);
        var file = new TemplateFile(new TemplateKey("terms", 1), new byte[] { 1, 2 });
        var inner = AWritableStore();
        inner.FindFileAsync(lookup, Ct).Returns(ValueTask.FromResult(FailureOr<TemplateFile?>.ForValue(file)));
        await using var provider = BuildWithSharedStore(inner);

        // Act
        var result = await provider.GetRequiredService<ITemplateStore>().FindFileAsync(lookup, Ct);

        // Assert
        Assert.Same(file, result.Value);
        await inner.Received(1).FindFileAsync(lookup, Ct);
    }
}
