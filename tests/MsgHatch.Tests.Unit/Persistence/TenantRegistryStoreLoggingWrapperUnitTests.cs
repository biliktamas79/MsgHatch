using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Persistence;
using MsgHatch.Tests.Unit.TestTypes;
using NSubstitute;

namespace MsgHatch.Tests.Unit.Persistence;

/// <summary>The standard logging wrapper tests for <see cref="ITenantRegistryStore"/> (events 2919 to 2924).</summary>
public sealed class TenantRegistryStoreLoggingWrapperUnitTests
{
    private static readonly TenantId _north = new("north");

    public static TheoryData<string, int> FailedEventRows => new()
    {
        { nameof(ITenantRegistryStore.GetTenantsAsync), 2920 },
        { nameof(ITenantRegistryStore.GetTenantAsync), 2922 },
        { nameof(ITenantRegistryStore.SaveTenantAsync), 2924 },
        { nameof(ITenantRegistryStore.DeleteTenantAsync), 2924 },
    };

    public static TheoryData<string, int> SucceededEventRows => new()
    {
        { nameof(ITenantRegistryStore.GetTenantsAsync), 2919 },
        { nameof(ITenantRegistryStore.GetTenantAsync), 2921 },
        { nameof(ITenantRegistryStore.SaveTenantAsync), 2923 },
        { nameof(ITenantRegistryStore.DeleteTenantAsync), 2923 },
    };

    [Theory]
    [MemberData(nameof(FailedEventRows))]
    public async Task Member_TransientError_ReturnsTheSameErrorAndLogsAWarningWithItsEventId(string member, int eventId)
    {
        // Arrange
        var expected = new Failure(FailureTypes.Unavailable);
        var inner = AStoreOf(expected);
        await using var provider = BuildWith(inner);

        // Act
        var error = await CallAsync(provider.GetRequiredService<ITenantRegistryStore>(), member);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal((expected, LogLevel.Warning, eventId), (error, record.Level, record.Id.Id));
    }

    [Theory]
    [MemberData(nameof(FailedEventRows))]
    public async Task Member_PermanentError_LogsAnErrorWithItsEventId(string member, int eventId)
    {
        // Arrange
        var inner = AStoreOf(new Failure(FailureTypes.Conflict));
        await using var provider = BuildWith(inner);

        // Act
        await CallAsync(provider.GetRequiredService<ITenantRegistryStore>(), member);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal((LogLevel.Error, eventId), (record.Level, record.Id.Id));
    }

    [Theory]
    [MemberData(nameof(SucceededEventRows))]
    public async Task Member_Success_LogsADebugRecordWithItsEventIdAndNoDisplayName(string member, int eventId)
    {
        // Arrange
        var inner = AStoreOf(error: null);
        await using var provider = BuildWith(inner);

        // Act
        await CallAsync(provider.GetRequiredService<ITenantRegistryStore>(), member);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal((LogLevel.Debug, eventId, false), (record.Level, record.Id.Id, record.ContainsText(AnEntry().DisplayName!)));
    }

    [Fact]
    public async Task SaveTenantAsync_Success_LogsTheTenantAndTheRevision()
    {
        // Arrange
        await using var provider = BuildWith(AStoreOf(error: null));

        // Act
        await provider.GetRequiredService<ITenantRegistryStore>().SaveTenantAsync(AnEntry(), Ct);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal(("north", "3"), (record.GetStructuredStateValue("TenantId"), record.GetStructuredStateValue("Revision")));
    }

    [Fact]
    public async Task GetTenantAsync_UnknownTenant_LogsFoundFalse()
    {
        // Arrange
        var inner = Substitute.For<ITenantRegistryStore>();
        inner.GetTenantAsync(default, Ct).ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<TenantEntry?>.ForValue(null)));
        await using var provider = BuildWith(inner);

        // Act
        var entry = await provider.GetRequiredService<ITenantRegistryStore>().GetTenantAsync(_north, Ct);

        // Assert
        Assert.Equal(((object?)null, "False"), (entry.Value, Assert.Single(provider.LogRecords()).GetStructuredStateValue("Found")));
        await inner.Received(1).GetTenantAsync(_north, Ct);
    }

    [Fact]
    public async Task UseTenantRegistryStore_EnableLoggingFalse_RegistersNoLoggingWrapper()
    {
        // Arrange
        var inner = AStoreOf(error: null);
        await using var provider = BuildWith(inner, enableLogging: false);

        // Act
        var store = provider.GetRequiredService<ITenantRegistryStore>();

        // Assert
        Assert.Same(inner, store);
    }

    [Theory]
    [MemberData(nameof(FailedEventRows))]
    public async Task Member_StoreErrorWithAnException_LogsTheException(string member, int eventId)
    {
        // Arrange
        var expected = new Failure(FailureTypes.Unavailable, "SqliteException (19)", new InvalidOperationException("The text of the provider."));
        await using var provider = BuildWith(AStoreOf(expected));

        // Act
        await CallAsync(provider.GetRequiredService<ITenantRegistryStore>(), member);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal(
            (expected.Exception, LogLevel.Warning, eventId, expected.Message),
            (record.Exception, record.Level, record.Id.Id, record.GetStructuredStateValue("ErrorMessage")));
    }

    [Theory]
    [MemberData(nameof(FailedEventRows))]
    public async Task Member_StoreErrorWithNoException_LogsNoException(string member, int eventId)
    {
        // Arrange
        await using var provider = BuildWith(AStoreOf(new Failure(FailureTypes.Unavailable, "SqliteException (19)")));

        // Act
        await CallAsync(provider.GetRequiredService<ITenantRegistryStore>(), member);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal(((Exception?)null, eventId), (record.Exception, record.Id.Id));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static TenantEntry AnEntry() => new()
    {
        Tenant = _north,
        DisplayName = "North shops",
        Description = "Secret plan",
        Revision = 3,
        LastModifiedAtUtc = TestHost.Start.UtcDateTime,
    };

    private static async Task<Failure?> CallAsync(ITenantRegistryStore store, string member) => member switch
    {
        nameof(ITenantRegistryStore.GetTenantsAsync) => (await store.GetTenantsAsync(Ct)).Failure,
        nameof(ITenantRegistryStore.GetTenantAsync) => (await store.GetTenantAsync(_north, Ct)).Failure,
        nameof(ITenantRegistryStore.SaveTenantAsync) => await store.SaveTenantAsync(AnEntry(), Ct),
        _ => await store.DeleteTenantAsync(_north, Ct),
    };

    private static ITenantRegistryStore AStoreOf(Failure? error)
    {
        var store = Substitute.For<ITenantRegistryStore>();
        store.GetTenantsAsync(default).ReturnsForAnyArgs(ValueTask.FromResult(error is null
            ? FailureOr<IReadOnlyList<TenantEntry>>.ForValue([AnEntry()])
            : FailureOr<IReadOnlyList<TenantEntry>>.ForFailure(error)));
        store.GetTenantAsync(default, default).ReturnsForAnyArgs(ValueTask.FromResult(error is null
            ? FailureOr<TenantEntry?>.ForValue(AnEntry())
            : FailureOr<TenantEntry?>.ForFailure(error)));
        store.SaveTenantAsync(default!, default).ReturnsForAnyArgs(ValueTask.FromResult(error));
        store.DeleteTenantAsync(default, default).ReturnsForAnyArgs(ValueTask.FromResult(error));
        return store;
    }

    private static ServiceProvider BuildWith(ITenantRegistryStore inner, bool enableLogging = true)
    {
        var services = TestHost.CreateServices();
        services.AddMsgHatch(o => o.EnableLogging = enableLogging).UseTenantRegistryStore(_ => inner);
        return services.Build();
    }
}
