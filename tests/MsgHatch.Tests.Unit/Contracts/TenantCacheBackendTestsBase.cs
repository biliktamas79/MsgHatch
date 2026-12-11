using MsgHatch.Domain.Caching;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Persistence;
using MsgHatch.Tests.Unit.TestTypes;

namespace MsgHatch.Tests.Unit.Contracts;

/// <summary>What the tenant cache backend interface cannot do: move the clock of its cache, and free the cache.</summary>
public interface ITenantCacheBackendTestData : IAsyncDisposable
{
    void Advance(TimeSpan time);
}

/// <summary>
/// The use cases of <see cref="ITenantCacheBackend"/> (D412, section 5.5). Each backend gets them with one subclass that only
/// builds the backend on a new cache, and its test data abstraction.
/// </summary>
/// <typeparam name="TBackend">The backend type.</typeparam>
public abstract class TenantCacheBackendTestsBase<TBackend> : IAsyncDisposable
    where TBackend : class, ITenantCacheBackend
{
    protected const string Key = "msghatch:tenants";

    protected static readonly TimeSpan Expiration = TimeSpan.FromSeconds(30);

    protected static readonly IReadOnlyList<TenantEntry> TwoTenants =
    [
        new()
        {
            Tenant = new TenantId("north"),
            DisplayName = "North shops",
            Description = "The shops of the north",
            Revision = 3,
            LastModifiedAtUtc = TestHost.Start.UtcDateTime,
        },
        new()
        {
            Tenant = new TenantId("södra"),
            DisplayName = null,
            Description = null,
            Revision = 1,
            LastModifiedAtUtc = TestHost.Start.UtcDateTime.AddDays(-1),
        },
    ];

    protected TenantCacheBackendTestsBase(TBackend backend, ITenantCacheBackendTestData testData)
    {
        ArgumentNullException.ThrowIfNull(backend);
        ArgumentNullException.ThrowIfNull(testData);
        Backend = backend;
        TestData = testData;
    }

    protected TBackend Backend { get; }

    protected ITenantCacheBackendTestData TestData { get; }

    protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask DisposeAsync()
    {
        GC.SuppressFinalize(this);
        return TestData.DisposeAsync();
    }

    [Fact]
    public async Task TryGetAsync_NoEntry_GivesNull()
    {
        // Act
        var cached = await Backend.TryGetTenantListAsync(Key, Ct);

        // Assert
        Assert.Null(cached.Value);
    }

    [Fact]
    public async Task SetAsync_TwoTenants_TryGetAsyncReadsThemBackWhole()
    {
        // Arrange
        await Backend.SetTenantListAsync(Key, TwoTenants, Expiration, Ct);

        // Act
        var cached = await Backend.TryGetTenantListAsync(Key, Ct);

        // Assert
        Assert.Equal(TwoTenants, cached.Value);
    }

    [Fact]
    public async Task SetAsync_EmptyList_TryGetAsyncGivesAnEmptyListNotNull()
    {
        // Arrange
        await Backend.SetTenantListAsync(Key, [], Expiration, Ct);

        // Act
        var cached = await Backend.TryGetTenantListAsync(Key, Ct);

        // Assert
        Assert.Equal([], Assert.IsAssignableFrom<IReadOnlyList<TenantEntry>>(cached.Value));
    }

    [Fact]
    public async Task SetAsync_SecondListOfTheKey_ReplacesTheFirst()
    {
        // Arrange
        await Backend.SetTenantListAsync(Key, TwoTenants, Expiration, Ct);

        // Act
        var error = await Backend.SetTenantListAsync(Key, [TwoTenants[1]], Expiration, Ct);

        // Assert
        Assert.Equal(((Failure?)null, "södra"), (error, IdsOf((await Backend.TryGetTenantListAsync(Key, Ct)).Value)));
    }

    [Fact]
    public async Task SetAsync_TwoKeys_KeepsEachListApart()
    {
        // Arrange
        await Backend.SetTenantListAsync(Key, TwoTenants, Expiration, Ct);

        // Act
        await Backend.SetTenantListAsync("app:tenants", [TwoTenants[0]], Expiration, Ct);

        // Assert
        Assert.Equal(("north södra", "north"), (IdsOf((await Backend.TryGetTenantListAsync(Key, Ct)).Value), IdsOf((await Backend.TryGetTenantListAsync("app:tenants", Ct)).Value)));
    }

    [Theory]
    [InlineData(29, true)]
    [InlineData(31, false)]
    public async Task SetAsync_ExpirationOf30Seconds_KeepsTheEntryUntilItEnds(int secondsLater, bool expectedCached)
    {
        // Arrange
        await Backend.SetTenantListAsync(Key, TwoTenants, Expiration, Ct);
        TestData.Advance(TimeSpan.FromSeconds(secondsLater));

        // Act
        var cached = await Backend.TryGetTenantListAsync(Key, Ct);

        // Assert
        Assert.Equal((secondsLater, expectedCached), (secondsLater, cached.Value is not null));
    }

    [Fact]
    public async Task RemoveAsync_SetEntry_TryGetAsyncGivesNull()
    {
        // Arrange
        await Backend.SetTenantListAsync(Key, TwoTenants, Expiration, Ct);

        // Act
        var error = await Backend.RemoveAsync(Key, Ct);

        // Assert
        Assert.Equal(((Failure?)null, (IReadOnlyList<TenantEntry>?)null), (error, (await Backend.TryGetTenantListAsync(Key, Ct)).Value));
    }

    private static string IdsOf(IReadOnlyList<TenantEntry>? tenants) => string.Join(' ', tenants?.Select(static tenant => tenant.Tenant.Value) ?? []);

    [Fact]
    public async Task RemoveAsync_NoEntry_GivesNoError()
    {
        // Act
        var error = await Backend.RemoveAsync(Key, Ct);

        // Assert
        Assert.Null(error);
    }
}
