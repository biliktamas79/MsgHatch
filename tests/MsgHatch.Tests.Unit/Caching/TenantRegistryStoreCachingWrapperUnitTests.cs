using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MsgHatch.Domain.Caching;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Persistence;
using MsgHatch.Tests.Unit.TestTypes;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace MsgHatch.Tests.Unit.Caching;

/// <summary>
/// The caching wrapper of the tenant registry store (D412), with substitutes for the store and the cache backend, built
/// with the setup methods.
/// </summary>
public sealed class TenantRegistryStoreCachingWrapperUnitTests
{
    private const string _key = "msghatch:tenants";

    private static readonly TenantEntry _north = AnEntry("north");
    private static readonly TenantEntry _south = AnEntry("south");
    private static readonly TenantEntry _west = AnEntry("west");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static TheoryData<string, string?> ChangeRows => new()
    {
        { "Save", null },
        { "Save", nameof(FailureTypes.Conflict) },
        { "Delete", null },
        { "Delete", nameof(FailureTypes.NotFound) },
    };

    public static TheoryData<string, string?> BackendFailureRows => new()
    {
        { nameof(ITenantCacheBackend.TryGetTenantListAsync), null },
        { nameof(ITenantCacheBackend.SetTenantListAsync), null },
        { nameof(ITenantCacheBackend.RemoveAsync), "south" },
    };

    [Fact]
    public async Task GetTenantsAsync_Miss_ReadsTheStoreAndSetsItsListWithTheKeyAndTheExpiration()
    {
        // Arrange
        var backend = AMissBackend();
        var store = AStoreOf(_north, _south);
        await using var provider = BuildWith(store, backend);

        // Act
        var tenants = await StoreOf(provider).GetTenantsAsync(Ct);

        // Assert
        Assert.Equal([_north, _south], tenants.Value);
        await backend.Received(1).SetTenantListAsync(_key, Arg.Is<IReadOnlyList<TenantEntry>>(list => list.SequenceEqual(new[] { _north, _south })), TimeSpan.FromSeconds(30), Ct);
    }

    [Fact]
    public async Task GetTenantsAsync_Hit_GivesTheCachedListAndReadsNoStore()
    {
        // Arrange
        var store = AStoreOf(_north, _south);
        await using var provider = BuildWith(store, ABackendWith(_south));

        // Act
        var tenants = await StoreOf(provider).GetTenantsAsync(Ct);

        // Assert
        Assert.Equal([_south], tenants.Value);
        _ = store.DidNotReceiveWithAnyArgs().GetTenantsAsync(Ct);
    }

    [Fact]
    public async Task GetTenantsAsync_OptionsInCode_SetsWithTheExpirationAndTheKeyPrefixOfTheOptions()
    {
        // Arrange
        var backend = AMissBackend();
        await using var provider = BuildWith(AStoreOf(_north), backend, static o =>
        {
            o.Expiration = TimeSpan.FromMinutes(5);
            o.KeyPrefix = "app:tenants";
        });

        // Act
        await StoreOf(provider).GetTenantsAsync(Ct);

        // Assert
        await backend.Received(1).TryGetTenantListAsync("app:tenants", Ct);
        await backend.Received(1).SetTenantListAsync("app:tenants", Arg.Any<IReadOnlyList<TenantEntry>>(), TimeSpan.FromMinutes(5), Ct);
    }

    [Fact]
    public async Task GetTenantsAsync_StoreError_GivesThatErrorAndSetsNothing()
    {
        // Arrange
        var expected = new Failure(FailureTypes.Unavailable);
        var store = AStoreOf();
        store.GetTenantsAsync(Ct).Returns(FailureOr<IReadOnlyList<TenantEntry>>.ForFailure(expected));
        var backend = AMissBackend();
        await using var provider = BuildWith(store, backend);

        // Act
        var tenants = await StoreOf(provider).GetTenantsAsync(Ct);

        // Assert
        Assert.Same(expected, tenants.Failure);
        _ = backend.DidNotReceiveWithAnyArgs().SetTenantListAsync(default!, default!, default, Ct);
    }

    [Fact]
    public async Task GetTenantsAsync_BackendTryGetError_CountsAsAMissAndReadsTheStore()
    {
        // Arrange
        var store = AStoreOf(_north);
        await using var provider = BuildWith(store, ABackendThatFailsIn(nameof(ITenantCacheBackend.TryGetTenantListAsync)));

        // Act
        var tenants = await StoreOf(provider).GetTenantsAsync(Ct);

        // Assert
        Assert.Equal([_north], tenants.Value);
        await store.Received(1).GetTenantsAsync(Ct);
    }

    [Theory]
    [MemberData(nameof(BackendFailureRows))]
    public async Task Operation_BackendError_LogsAWarningWithTheOperationAndTheTenantAndGivesTheResultOfTheStore(string operation, string? expectedTenant)
    {
        // Arrange
        await using var provider = BuildWith(AStoreOf(_north), ABackendThatFailsIn(operation));
        var store = StoreOf(provider);

        // Act
        var tenants = await store.GetTenantsAsync(Ct);
        var saved = await store.SaveTenantAsync(_south, Ct);

        // Assert
        Assert.Equal(("north", (Failure?)null), (string.Join(' ', tenants.Value.Select(static tenant => tenant.Tenant.Value)), saved));
        Assert.Equal(
            [(LogLevel.Warning, (string?)operation, expectedTenant)],
            provider.LogRecords().Where(static record => record.Id.Id == 2931)
                .Select(static record => (record.Level, record.GetStructuredStateValue("Operation"), record.GetStructuredStateValue("TenantId"))));
    }

    [Theory]
    [InlineData(true, 2932)]
    [InlineData(false, 2933)]
    public async Task GetTenantsAsync_HitOrMiss_LogsItAtTheDebugLevelWithTheCountOfTheTenants(bool hit, int expectedEvent)
    {
        // Arrange
        await using var provider = BuildWith(AStoreOf(_north, _south), hit ? ABackendWith(_north, _south) : AMissBackend());

        // Act
        await StoreOf(provider).GetTenantsAsync(Ct);

        // Assert
        Assert.Equal(
            [(expectedEvent, LogLevel.Debug, (string?)"2")],
            provider.LogRecords().Where(static record => record.Id.Id is 2932 or 2933)
                .Select(static record => (record.Id.Id, record.Level, record.GetStructuredStateValue("TenantCount"))));
    }

    [Theory]
    [InlineData("north", "cached")]
    [InlineData("west", "stored")]
    [InlineData("east", "unknown")]
    public async Task GetTenantAsync_Tenant_LogsTheLookupAtTheDebugLevelWithTheTenantAndTheResult(string id, string expectedResult)
    {
        // Arrange
        await using var provider = BuildWith(AStoreOf(_north, _west), ABackendWith(_north));

        // Act
        await StoreOf(provider).GetTenantAsync(new TenantId(id), Ct);

        // Assert
        Assert.Equal(
            [(LogLevel.Debug, (string?)id, (string?)expectedResult)],
            provider.LogRecords().Where(static record => record.Id.Id == 2934)
                .Select(static record => (record.Level, record.GetStructuredStateValue("TenantId"), record.GetStructuredStateValue("Result"))));
    }

    [Fact]
    public async Task GetTenantsAsync_ChangeDuringTheStoreRead_RemovesTheOldListAfterItsSet()
    {
        // Arrange
        var store = AStoreOf(_north);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<FailureOr<IReadOnlyList<TenantEntry>>>(TaskCreationOptions.RunContinuationsAsynchronously);
        store.GetTenantsAsync(Ct).Returns(_ =>
        {
            started.SetResult();
            return new ValueTask<FailureOr<IReadOnlyList<TenantEntry>>>(release.Task);
        });
        var backend = AMissBackend();
        await using var provider = BuildWith(store, backend);
        var wrapper = StoreOf(provider);
        var read = wrapper.GetTenantsAsync(Ct).AsTask();
        await started.Task.WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);

        // Act
        await wrapper.SaveTenantAsync(_south, Ct);
        release.SetResult(FailureOr<IReadOnlyList<TenantEntry>>.ForValue([_north]));
        await read.WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);

        // Assert
        Assert.Equal("TryGetTenantListAsync, RemoveAsync, SetTenantListAsync, RemoveAsync", CallsOf(backend));
    }

    [Fact]
    public async Task GetTenantsAsync_NoChangeDuringTheStoreRead_RemovesNothing()
    {
        // Arrange
        var backend = AMissBackend();
        await using var provider = BuildWith(AStoreOf(_north), backend);

        // Act
        await StoreOf(provider).GetTenantsAsync(Ct);

        // Assert
        Assert.Equal("TryGetTenantListAsync, SetTenantListAsync", CallsOf(backend));
    }

    [Theory]
    [InlineData("a", true)]
    [InlineData("c", true)]
    [InlineData("e", true)]
    [InlineData("b", true)]
    [InlineData("d", true)]
    [InlineData("bb", false)]
    [InlineData("0", false)]
    [InlineData("f", false)]
    public async Task GetTenantAsync_IdAndAListOfFive_FindsACachedTenantWithNoLookup(string id, bool expectedCached)
    {
        // Arrange
        var store = AStoreOf();
        var tenant = new TenantId(id);
        await using var provider = BuildWith(store, ABackendWith(AnEntry("a"), AnEntry("b"), AnEntry("c"), AnEntry("d"), AnEntry("e")));

        // Act
        var entry = await StoreOf(provider).GetTenantAsync(tenant, Ct);

        // Assert
        Assert.Equal((id, expectedCached ? id : null), (id, entry.Value?.Tenant.Value));
        await store.Received(expectedCached ? 0 : 1).GetTenantAsync(tenant, Ct);
    }

    [Fact]
    public async Task GetTenantAsync_TenantThatTheListDoesNotHaveButTheStoreHas_GivesItAndRemovesTheList()
    {
        // Arrange
        var backend = ABackendWith(_north);
        await using var provider = BuildWith(AStoreOf(_north, _west), backend);

        // Act
        var entry = await StoreOf(provider).GetTenantAsync(_west.Tenant, Ct);

        // Assert
        Assert.Equal(_west, entry.Value);
        await backend.Received(1).RemoveAsync(_key, CancellationToken.None);
    }

    [Fact]
    public async Task GetTenantAsync_UnknownTenant_LooksItUpAndRemovesNothing()
    {
        // Arrange
        var store = AStoreOf(_north);
        var backend = ABackendWith(_north);
        await using var provider = BuildWith(store, backend);

        // Act
        var entry = await StoreOf(provider).GetTenantAsync(_west.Tenant, Ct);

        // Assert
        Assert.Null(entry.Value);
        await store.Received(1).GetTenantAsync(_west.Tenant, Ct);
        _ = backend.DidNotReceiveWithAnyArgs().RemoveAsync(default!, Ct);
    }

    [Fact]
    public async Task GetTenantAsync_ErrorOfTheListRead_GivesThatErrorAndLooksUpNothing()
    {
        // Arrange
        var expected = new Failure(FailureTypes.Unavailable);
        var store = AStoreOf(_north);
        store.GetTenantsAsync(Ct).Returns(FailureOr<IReadOnlyList<TenantEntry>>.ForFailure(expected));
        await using var provider = BuildWith(store, AMissBackend());

        // Act
        var entry = await StoreOf(provider).GetTenantAsync(_north.Tenant, Ct);

        // Assert
        Assert.Same(expected, entry.Failure);
        _ = store.DidNotReceiveWithAnyArgs().GetTenantAsync(default, Ct);
    }

    [Fact]
    public async Task GetTenantAsync_ErrorOfTheLookup_GivesThatErrorAndRemovesNothing()
    {
        // Arrange
        var expected = new Failure(FailureTypes.Unavailable);
        var store = AStoreOf(_north);
        store.GetTenantAsync(_west.Tenant, Ct).Returns(FailureOr<TenantEntry?>.ForFailure(expected));
        var backend = ABackendWith(_north);
        await using var provider = BuildWith(store, backend);

        // Act
        var entry = await StoreOf(provider).GetTenantAsync(_west.Tenant, Ct);

        // Assert
        Assert.Same(expected, entry.Failure);
        _ = backend.DidNotReceiveWithAnyArgs().RemoveAsync(default!, Ct);
    }

    [Theory]
    [MemberData(nameof(ChangeRows))]
    public async Task Change_EachResultOfTheStore_GivesThatResultAndRemovesTheList(string operation, string? errorName)
    {
        // Arrange
        Failure? expected = errorName is null ? null : new Failure(errorName == nameof(FailureTypes.Conflict) ? FailureTypes.Conflict : FailureTypes.NotFound);
        var store = AStoreOf(_north);
        store.SaveTenantAsync(_north, Ct).Returns(expected);
        store.DeleteTenantAsync(_north.Tenant, Ct).Returns(expected);
        var backend = ABackendWith(_north);
        await using var provider = BuildWith(store, backend);

        // Act
        var error = await ChangeAsync(StoreOf(provider), operation);

        // Assert
        Assert.Equal((operation, expected), (operation, error));
        await backend.Received(1).RemoveAsync(_key, CancellationToken.None);
    }

    [Theory]
    [InlineData("Save")]
    [InlineData("Delete")]
    public async Task Change_ExceptionOfTheStore_ThrowsItAndRemovesTheList(string operation)
    {
        // Arrange
        var store = AStoreOf(_north);
        store.SaveTenantAsync(_north, Ct).ThrowsAsync(new InvalidOperationException());
        store.DeleteTenantAsync(_north.Tenant, Ct).ThrowsAsync(new InvalidOperationException());
        var backend = ABackendWith(_north);
        await using var provider = BuildWith(store, backend);

        // Act
        var exception = await Record.ExceptionAsync(() => ChangeAsync(StoreOf(provider), operation));

        // Assert
        Assert.IsType<InvalidOperationException>(exception);
        await backend.Received(1).RemoveAsync(_key, CancellationToken.None);
    }

    [Theory]
    [InlineData("Save")]
    [InlineData("Delete")]
    public async Task Change_CancelOfTheCallerDuringTheStoreCall_RemovesTheListWithATokenThatCannotBeCancelled(string operation)
    {
        // Arrange
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var store = AStoreOf(_north);
        store.SaveTenantAsync(default!, Ct).ReturnsForAnyArgs(_ => CancelAndGive(cancel));
        store.DeleteTenantAsync(default, Ct).ReturnsForAnyArgs(_ => CancelAndGive(cancel));
        var backend = ABackendWith(_north);
        await using var provider = BuildWith(store, backend);
        var wrapper = StoreOf(provider);

        // Act
        var error = operation == "Save" ? await wrapper.SaveTenantAsync(_north, cancel.Token) : await wrapper.DeleteTenantAsync(_north.Tenant, cancel.Token);

        // Assert
        Assert.Null(error);
        await backend.Received(1).RemoveAsync(_key, CancellationToken.None);
    }

    [Fact]
    public async Task GetTenantsAsync_ChangeDuringTheStoreReadAndACancel_RemovesTheOldListWithATokenThatCannotBeCancelled()
    {
        // Arrange
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var store = AStoreOf(_north);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<FailureOr<IReadOnlyList<TenantEntry>>>(TaskCreationOptions.RunContinuationsAsynchronously);
        store.GetTenantsAsync(Ct).ReturnsForAnyArgs(_ =>
        {
            started.SetResult();
            return new ValueTask<FailureOr<IReadOnlyList<TenantEntry>>>(release.Task);
        });
        var backend = AMissBackend();
        await using var provider = BuildWith(store, backend);
        var wrapper = StoreOf(provider);
        var read = wrapper.GetTenantsAsync(cancel.Token).AsTask();
        await started.Task.WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);
        await provider.GetRequiredService<ITenantCache>().InvalidateAsync(Ct);

        // Act
        await cancel.CancelAsync();
        release.SetResult(FailureOr<IReadOnlyList<TenantEntry>>.ForValue([_north]));
        await read.WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);

        // Assert
        await backend.Received(1).RemoveAsync(_key, CancellationToken.None);
    }

    [Fact]
    public async Task GetTenantsAsync_CancelledBackendRead_LogsNoWarning2931()
    {
        // Arrange
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        await cancel.CancelAsync();
        var backend = AMissBackend();
        backend.TryGetTenantListAsync(default!, Ct).ReturnsForAnyArgs(FailureOr<IReadOnlyList<TenantEntry>?>.ForFailure(new Failure(FailureTypes.OperationCancelled)));
        await using var provider = BuildWith(AStoreOf(_north), backend);

        // Act
        await StoreOf(provider).GetTenantsAsync(cancel.Token);

        // Assert
        Assert.DoesNotContain(provider.LogRecords(), static record => record.Id.Id == 2931);
    }

    [Fact]
    public async Task InvalidateAsync_BackendError_GivesThatErrorAfterTheRemove()
    {
        // Arrange
        var expected = new Failure(FailureTypes.Unavailable);
        var backend = ABackendWith(_north);
        backend.RemoveAsync(_key, Ct).Returns(expected);
        await using var provider = BuildWith(AStoreOf(_north), backend);

        // Act
        var error = await provider.GetRequiredService<ITenantCache>().InvalidateAsync(Ct);

        // Assert
        Assert.Same(expected, error);
        await backend.Received(1).RemoveAsync(_key, Ct);
    }

    [Fact]
    public async Task InvalidateAsync_OneTenant_RemovesTheListOfAllTenants()
    {
        // Arrange
        var backend = ABackendWith(_north, _south);
        await using var provider = BuildWith(AStoreOf(_north, _south), backend);

        // Act
        var error = await provider.GetRequiredService<ITenantCache>().InvalidateAsync(_south.Tenant, Ct);

        // Assert
        Assert.Null(error);
        await backend.Received(1).RemoveAsync(_key, Ct);
    }

    [Fact]
    public async Task UseTenantRegistryStore_NoTenantCache_ReadsTheStoreForEachCall()
    {
        // Arrange
        var store = AStoreOf(_north);
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseTenantRegistryStore(_ => store);
        await using var provider = services.Build();

        // Act
        await StoreOf(provider).GetTenantsAsync(Ct);
        await StoreOf(provider).GetTenantsAsync(Ct);

        // Assert
        await store.Received(2).GetTenantsAsync(Ct);
    }

    [Fact]
    public async Task UseTenantCache_NoStoredTenants_RemovesTheListAfterASave()
    {
        // Arrange
        var backend = AMissBackend();
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseTenantRegistryStore(_ => AStoreOf()).UseTenantCache(_ => backend);
        await using var provider = services.Build();

        // Act
        await StoreOf(provider).SaveTenantAsync(_north, Ct);

        // Assert
        await backend.Received(1).RemoveAsync(_key, CancellationToken.None);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UseTenantCache_BeforeOrAfterUseStoredTenants_ReadsTheSelectedBackend(bool cacheFirst)
    {
        // Arrange
        var backend = ABackendWith(_north);
        var services = TestHost.CreateServices();
        var builder = services.AddMsgHatch().UseTenantRegistryStore(_ => AStoreOf());
        _ = cacheFirst ? builder.UseTenantCache(_ => backend).UseStoredTenants() : builder.UseStoredTenants().UseTenantCache(_ => backend);
        await using var provider = services.Build();

        // Act
        var known = await provider.GetRequiredService<ITenantSource>().ContainsAsync(_north.Tenant, Ct);

        // Assert
        Assert.Equal((cacheFirst, true), (cacheFirst, known.Value));
        await backend.Received(1).TryGetTenantListAsync(_key, Ct);
    }

    [Fact]
    public async Task UseTenantCache_TwoSelections_NamesBothSetupMethods_D62()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseInMemoryStores()
            .UseTenantCache(_ => AMissBackend(), setupMethod: "UseFirstCache")
            .UseTenantCache(_ => AMissBackend(), setupMethod: "UseSecondCache");
        await using var provider = services.Build();

        // Act
        var exception = Record.Exception(provider.GetRequiredService<IStartupValidator>().Validate);

        // Assert
        Assert.Single(
            Assert.IsType<OptionsValidationException>(exception).Failures,
            static failure => failure.StartsWith("UseFirstCache and UseSecondCache select an implementation of ITenantCacheBackend.", StringComparison.Ordinal));
    }

    [Fact]
    public async Task UseTenantCache_NoTenantRegistryStore_FailsTheStartupValidation()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseTenantCache(_ => AMissBackend(), setupMethod: "UseSharedCache"); // no tenant registry store
        await using var provider = services.Build();

        // Act
        var exception = Record.Exception(provider.GetRequiredService<IStartupValidator>().Validate);

        // Assert
        Assert.Single(
            Assert.IsType<OptionsValidationException>(exception).Failures,
            static failure => failure.StartsWith("UseSharedCache needs a tenant registry store", StringComparison.Ordinal));
    }

    private static TenantEntry AnEntry(string id) => new()
    {
        Tenant = new TenantId(id),
        DisplayName = null,
        Description = null,
        Revision = 1,
        LastModifiedAtUtc = TestHost.Start.UtcDateTime,
    };

    private static ITenantRegistryStore StoreOf(IServiceProvider provider) => provider.GetRequiredService<ITenantRegistryStore>();

    private static ServiceProvider BuildWith(ITenantRegistryStore store, ITenantCacheBackend backend, Action<TenantCacheOptions>? configure = null)
    {
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseTenantRegistryStore(_ => store).UseStoredTenants().UseTenantCache(_ => backend, configure);
        return services.Build();
    }

    private static ITenantRegistryStore AStoreOf(params TenantEntry[] entries)
    {
        var store = Substitute.For<ITenantRegistryStore>();
        store.GetTenantsAsync(default).ReturnsForAnyArgs(FailureOr<IReadOnlyList<TenantEntry>>.ForValue(entries));
        store.GetTenantAsync(default, default).ReturnsForAnyArgs(call =>
            FailureOr<TenantEntry?>.ForValue(entries.FirstOrDefault(entry => entry.Tenant == call.ArgAt<TenantId>(0))));
        return store;
    }

    private static ITenantCacheBackend AMissBackend()
    {
        var backend = Substitute.For<ITenantCacheBackend>();
        backend.TryGetTenantListAsync(default!, default).ReturnsForAnyArgs(FailureOr<IReadOnlyList<TenantEntry>?>.ForValue(null));
        return backend;
    }

    private static ITenantCacheBackend ABackendWith(params TenantEntry[] cached)
    {
        var backend = Substitute.For<ITenantCacheBackend>();
        backend.TryGetTenantListAsync(default!, default).ReturnsForAnyArgs(FailureOr<IReadOnlyList<TenantEntry>?>.ForValue(cached));
        return backend;
    }

    private static ITenantCacheBackend ABackendThatFailsIn(string operation)
    {
        var error = new Failure(FailureTypes.Unavailable);
        var backend = AMissBackend();
        if (operation == nameof(ITenantCacheBackend.TryGetTenantListAsync))
        {
            backend.TryGetTenantListAsync(default!, default).ReturnsForAnyArgs(FailureOr<IReadOnlyList<TenantEntry>?>.ForFailure(error));
        }

        backend.SetTenantListAsync(default!, default!, default, default).ReturnsForAnyArgs(operation == nameof(ITenantCacheBackend.SetTenantListAsync) ? error : null);
        backend.RemoveAsync(default!, default).ReturnsForAnyArgs(operation == nameof(ITenantCacheBackend.RemoveAsync) ? error : null);
        return backend;
    }

    private static async Task<Failure?> ChangeAsync(ITenantRegistryStore store, string operation) =>
        operation == "Save" ? await store.SaveTenantAsync(_north, Ct) : await store.DeleteTenantAsync(_north.Tenant, Ct);

    private static ValueTask<Failure?> CancelAndGive(CancellationTokenSource cancel)
    {
        cancel.Cancel();
        return new ValueTask<Failure?>((Failure?)null);
    }

    private static string CallsOf(ITenantCacheBackend backend) =>
        string.Join(", ", backend.ReceivedCalls().Select(static call => call.GetMethodInfo().Name));
}
