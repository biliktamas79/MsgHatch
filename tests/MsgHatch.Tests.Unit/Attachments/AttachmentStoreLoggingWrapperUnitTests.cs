using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MsgHatch.Domain.Attachments;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Tests.Unit.TestTypes;
using NSubstitute;

namespace MsgHatch.Tests.Unit.Attachments;

/// <summary>The standard logging wrapper tests for <see cref="IAttachmentStore"/> (section 4.15, the events 3700 to 3799).</summary>
public sealed class AttachmentStoreLoggingWrapperUnitTests
{
    private const string _key = "2030-01-01/tenants/acme/ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";

    private static readonly DateTime _createdAtUtc = TestHost.Start.UtcDateTime;

    private static readonly TenantId _tenant = new("acme");

    private const string _staticKey = "static/tenants/acme/en.terms.pdf/1";

    private static readonly AttachmentSource _source = new(_tenant, null, "en", "terms.pdf");

    public static TheoryData<string, int> FailedEventRows => new()
    {
        { nameof(IAttachmentStore.SaveAsync), 3701 },
        { nameof(IAttachmentStore.SaveStaticAsync), 3707 },
        { nameof(IAttachmentStore.OpenReadAsync), 3703 },
        { nameof(IAttachmentStore.PurgeAsync), 3705 },
    };

    public static TheoryData<string, LogLevel, int> SucceededEventRows => new()
    {
        { nameof(IAttachmentStore.SaveAsync), LogLevel.Debug, 3700 },
        { nameof(IAttachmentStore.SaveStaticAsync), LogLevel.Debug, 3706 },
        { nameof(IAttachmentStore.OpenReadAsync), LogLevel.Debug, 3702 },
        { nameof(IAttachmentStore.PurgeAsync), LogLevel.Information, 3704 },
    };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [MemberData(nameof(FailedEventRows))]
    public async Task Member_TransientErrorWithAnException_ReturnsTheSameErrorAndLogsAWarningWithTheException(string member, int eventId)
    {
        // Arrange
        var expected = new Failure(FailureTypes.Unavailable, "IOException (0x80070020)", new IOException("The text of the system."));
        var inner = AStoreOf(expected);
        await using var provider = BuildWith(inner);
        var store = provider.GetRequiredService<IAttachmentStore>();

        // Act
        var error = await CallAsync(store, member);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal((expected, LogLevel.Warning, eventId, expected.Exception), (error, record.Level, record.Id.Id, record.Exception));
        await AssertOneInnerCallAsync(inner, member);
    }

    [Theory]
    [MemberData(nameof(FailedEventRows))]
    public async Task Member_PermanentError_LogsAnErrorWithItsEventId(string member, int eventId)
    {
        // Arrange
        var inner = AStoreOf(new Failure(FailureTypes.NotFound));
        await using var provider = BuildWith(inner);
        var store = provider.GetRequiredService<IAttachmentStore>();

        // Act
        await CallAsync(store, member);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal((LogLevel.Error, eventId), (record.Level, record.Id.Id));
        await AssertOneInnerCallAsync(inner, member);
    }

    [Theory]
    [MemberData(nameof(SucceededEventRows))]
    public async Task Member_Success_LogsItsEventIdAtItsLevel(string member, LogLevel level, int eventId)
    {
        // Arrange
        var inner = AStoreOf(error: null);
        await using var provider = BuildWith(inner);
        var store = provider.GetRequiredService<IAttachmentStore>();

        // Act
        var error = await CallAsync(store, member);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal(((Failure?)null, level, eventId), (error, record.Level, record.Id.Id));
        await AssertOneInnerCallAsync(inner, member);
    }

    [Fact]
    public async Task SaveAsync_Success_LogsTheTenantTheSizeAndTheKey()
    {
        // Arrange
        var inner = AStoreOf(error: null);
        await using var provider = BuildWith(inner);
        var store = provider.GetRequiredService<IAttachmentStore>();

        // Act
        await store.SaveAsync(_createdAtUtc, _tenant, "abc"u8.ToArray(), Ct);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal(
            ("acme", "3", _key),
            (record.GetStructuredStateValue("TenantId"), record.GetStructuredStateValue("ByteCount"), record.GetStructuredStateValue("AttachmentKey")));
    }

    [Fact]
    public async Task SaveStaticAsync_Success_LogsTheTenantTheSizeAndTheKey_D615()
    {
        // Arrange
        var inner = AStoreOf(error: null);
        await using var provider = BuildWith(inner);
        var store = provider.GetRequiredService<IAttachmentStore>();

        // Act
        await store.SaveStaticAsync(_source, "abc"u8.ToArray(), Ct);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal(
            ("acme", "3", _staticKey),
            (record.GetStructuredStateValue("TenantId"), record.GetStructuredStateValue("ByteCount"), record.GetStructuredStateValue("AttachmentKey")));
    }

    [Fact]
    public async Task PurgeAsync_Success_LogsTheDayFoldersAndTheStaticVersions_D616()
    {
        // Arrange
        var inner = AStoreOf(error: null);
        await using var provider = BuildWith(inner);
        var store = provider.GetRequiredService<IAttachmentStore>();

        // Act
        var deleted = await store.PurgeAsync(_createdAtUtc, Ct);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal(
            (new DeletedAttachments(2, 3), "2", "3"),
            (deleted.Value, record.GetStructuredStateValue("DayCount"), record.GetStructuredStateValue("StaticVersionCount")));
    }

    [Fact]
    public async Task OpenReadAsync_KeyOfAnotherPattern_LogsNoKey()
    {
        // Arrange
        const string key = "../../secret/client1@example.com"; // a key of another pattern, for example from a changed row
        var inner = AStoreOf(new Failure(FailureTypes.ValidationFailed));
        await using var provider = BuildWith(inner);
        var store = provider.GetRequiredService<IAttachmentStore>();

        // Act
        await store.OpenReadAsync(key, Ct);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.False(record.ContainsText("client1@example.com"));
    }

    [Fact]
    public async Task UseAttachmentStore_EnableLoggingFalse_RegistersNoLoggingWrapper()
    {
        // Arrange
        var inner = AStoreOf(error: null);
        await using var provider = BuildWith(inner, enableLogging: false);

        // Act
        var store = provider.GetRequiredService<IAttachmentStore>();

        // Assert
        Assert.Same(inner, store);
    }

    private static async Task<Failure?> CallAsync(IAttachmentStore store, string member) => member switch
    {
        nameof(IAttachmentStore.SaveAsync) => (await store.SaveAsync(_createdAtUtc, _tenant, "abc"u8.ToArray(), Ct)).Failure,
        nameof(IAttachmentStore.SaveStaticAsync) => (await store.SaveStaticAsync(_source, "abc"u8.ToArray(), Ct)).Failure,
        nameof(IAttachmentStore.OpenReadAsync) => (await store.OpenReadAsync(_key, Ct)).Failure,
        _ => (await store.PurgeAsync(_createdAtUtc, Ct)).Failure,
    };

    private static async Task AssertOneInnerCallAsync(IAttachmentStore inner, string member)
    {
        switch (member)
        {
            case nameof(IAttachmentStore.SaveAsync):
                await inner.Received(1).SaveAsync(_createdAtUtc, _tenant, Arg.Is<ReadOnlyMemory<byte>>(content => content.Length == 3), Ct);
                break;
            case nameof(IAttachmentStore.SaveStaticAsync):
                await inner.Received(1).SaveStaticAsync(_source, Arg.Is<ReadOnlyMemory<byte>>(content => content.Length == 3), Ct);
                break;
            case nameof(IAttachmentStore.OpenReadAsync):
                await inner.Received(1).OpenReadAsync(_key, Ct);
                break;
            default:
                await inner.Received(1).PurgeAsync(_createdAtUtc, Ct);
                break;
        }
    }

    private static IAttachmentStore AStoreOf(Failure? error)
    {
        var store = Substitute.For<IAttachmentStore>();
        store.SaveAsync(default, default, default, default).ReturnsForAnyArgs(
            ValueTask.FromResult(error is null ? FailureOr<string>.ForValue(_key) : FailureOr<string>.ForFailure(error)));
        store.OpenReadAsync(default!, default).ReturnsForAnyArgs(
            ValueTask.FromResult(error is null ? FailureOr<Stream>.ForValue(new MemoryStream()) : FailureOr<Stream>.ForFailure(error)));
        store.SaveStaticAsync(default!, default, default).ReturnsForAnyArgs(
            ValueTask.FromResult(error is null ? FailureOr<string>.ForValue(_staticKey) : FailureOr<string>.ForFailure(error)));
        store.PurgeAsync(default, default).ReturnsForAnyArgs(
            ValueTask.FromResult(error is null ? FailureOr<DeletedAttachments>.ForValue(new DeletedAttachments(2, 3)) : FailureOr<DeletedAttachments>.ForFailure(error)));
        return store;
    }

    private static ServiceProvider BuildWith(IAttachmentStore inner, bool enableLogging = true)
    {
        var services = TestHost.CreateServices();
        services.AddMsgHatch(o => o.EnableLogging = enableLogging).UseAttachmentStore(_ => inner);
        return services.Build();
    }
}
