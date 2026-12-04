using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Persistence;
using MsgHatch.Domain.Tests.Unit.TestTypes;
using NSubstitute;

namespace MsgHatch.Domain.Tests.Unit.Persistence;

/// <summary>
/// The tenant source of the tenant registry (D391) with its cache (D412), through <c>UseStoredTenants</c>, on a doubled store
/// with the tenant <c>north</c>.
/// </summary>
public sealed class StoredTenantSourceUnitTests
{
    private static readonly TenantId _north = new("north");
    private static readonly TenantId _south = new("south");

    private readonly FakeTimeProvider _time = TestHost.NewFakeTime();
    private readonly ITenantRegistryStore _store = AStoreOf(_north);

    [Fact]
    public async Task ContainsAsync_TwoCallsOfAStoredTenant_ReadsTheListOneTimeAndLooksUpNothing_D412()
    {
        // Arrange
        await using var provider = Build();
        var source = provider.GetRequiredService<ITenantSource>();
        await source.ContainsAsync(_north, Ct);

        // Act
        var known = await source.ContainsAsync(_north, Ct);

        // Assert
        Assert.True(known.Value);
        await _store.Received(1).GetTenantsAsync(Ct);
        _ = _store.DidNotReceiveWithAnyArgs().GetTenantAsync(default, Ct);
    }

    [Fact]
    public async Task ContainsAsync_TenantThatTheListDoesNotHaveButTheStoreHas_LooksItUpOneTimeAndAddsItToTheList_D412()
    {
        // Arrange
        await using var provider = Build();
        var source = provider.GetRequiredService<ITenantSource>();
        await source.GetTenantsAsync(Ct);
        _store.GetTenantAsync(_south, Ct).Returns(ValueTask.FromResult(ErrorOr<TenantEntry?>.ForValue(AnEntry(_south))));

        // Act
        var first = await source.ContainsAsync(_south, Ct);
        var second = await source.ContainsAsync(_south, Ct);

        // Assert
        Assert.Equal((true, true), (first.Value, second.Value));
        Assert.Equal([_north, _south], (await source.GetTenantsAsync(Ct)).Value);
        await _store.Received(1).GetTenantAsync(_south, Ct);
        await _store.Received(1).GetTenantsAsync(Ct);
    }

    [Fact]
    public async Task ContainsAsync_UnknownTenant_LooksItUpForEachCall_D412()
    {
        // Arrange
        await using var provider = Build();
        var source = provider.GetRequiredService<ITenantSource>();
        await source.ContainsAsync(_south, Ct);

        // Act
        var known = await source.ContainsAsync(_south, Ct);

        // Assert
        Assert.False(known.Value);
        await _store.Received(2).GetTenantAsync(_south, Ct);
    }

    [Theory]
    [InlineData(29, 1)]
    [InlineData(30, 2)]
    public async Task GetTenantsAsync_AgeOfTheList_ReadsItAgainFromTheRefreshInterval_D412(int seconds, int expectedReads)
    {
        // Arrange
        await using var provider = Build();
        var source = provider.GetRequiredService<ITenantSource>();
        await source.GetTenantsAsync(Ct);
        _time.Advance(TimeSpan.FromSeconds(seconds));

        // Act
        await source.GetTenantsAsync(Ct);

        // Assert
        await _store.Received(expectedReads).GetTenantsAsync(Ct);
    }

    [Fact]
    public async Task SaveAndDelete_ThroughTheStoreOfTheProcess_ChangeTheListAtOnce_D412()
    {
        // Arrange
        await using var provider = Build();
        var source = provider.GetRequiredService<ITenantSource>();
        var store = provider.GetRequiredService<ITenantRegistryStore>();
        await source.GetTenantsAsync(Ct);
        await store.SaveTenantAsync(AnEntry(_south), Ct);
        var afterSave = (await source.GetTenantsAsync(Ct)).Value;

        // Act
        await store.DeleteTenantAsync(_north, Ct);

        // Assert
        Assert.Equal([_north, _south], afterSave);
        Assert.Equal([_south], (await source.GetTenantsAsync(Ct)).Value);
        await _store.Received(1).GetTenantsAsync(Ct);
    }

    [Fact]
    public async Task GetTenantsAsync_ErrorOfTheStore_GivesThatErrorAndReadsAgainAtTheNextCall()
    {
        // Arrange
        var expected = new Error(Errors.Unavailable);
        _store.GetTenantsAsync(Ct).Returns(
            ValueTask.FromResult(ErrorOr<IReadOnlyList<TenantEntry>>.ForError(expected)),
            ValueTask.FromResult(ErrorOr<IReadOnlyList<TenantEntry>>.ForValue([AnEntry(_north)])));
        await using var provider = Build();
        var source = provider.GetRequiredService<ITenantSource>();

        // Act
        var first = await source.GetTenantsAsync(Ct);
        var second = await source.GetTenantsAsync(Ct);

        // Assert
        Assert.Same(expected, first.Error);
        Assert.Equal([_north], second.Value);
    }

    [Fact]
    public async Task ContainsAsync_ErrorOfTheLookup_GivesThatError()
    {
        // Arrange
        var expected = new Error(Errors.Unavailable);
        _store.GetTenantAsync(_south, Ct).Returns(ValueTask.FromResult(ErrorOr<TenantEntry?>.ForError(expected)));
        await using var provider = Build();

        // Act
        var known = await provider.GetRequiredService<ITenantSource>().ContainsAsync(_south, Ct);

        // Assert
        Assert.Same(expected, known.Error);
    }

    [Theory]
    [InlineData("00:00:00.999", false)]
    [InlineData("00:00:01", true)]
    [InlineData("01:00:00", true)]
    [InlineData("01:00:01", false)]
    public void Validate_RefreshInterval_FailsOutsideOneSecondToOneHour(string interval, bool valid)
    {
        // Arrange
        var validator = OptionsFailures.ValidatorOf<TenantRegistryOptions>(static builder => builder.UseStoredTenants());
        var options = new TenantRegistryOptions { RefreshInterval = TimeSpan.Parse(interval, System.Globalization.CultureInfo.InvariantCulture) };

        // Act
        var result = validator.Validate(name: null, options);

        // Assert
        Assert.Equal((interval, valid ? "" : nameof(TenantRegistryOptions.RefreshInterval)), (interval, string.Join(' ', OptionsFailures.FailedProperties(result))));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static TenantEntry AnEntry(TenantId tenant) => new(tenant, DisplayName: null, Description: null, 1, TestHost.Start.UtcDateTime);

    private static ITenantRegistryStore AStoreOf(TenantId tenant)
    {
        var store = Substitute.For<ITenantRegistryStore>();
        store.GetTenantsAsync(default).ReturnsForAnyArgs(ValueTask.FromResult(ErrorOr<IReadOnlyList<TenantEntry>>.ForValue([AnEntry(tenant)])));
        store.GetTenantAsync(default, default).ReturnsForAnyArgs(ValueTask.FromResult(ErrorOr<TenantEntry?>.ForValue(null)));
        store.SaveTenantAsync(default!, default).ReturnsForAnyArgs(ValueTask.FromResult<Error?>(null));
        store.DeleteTenantAsync(default, default).ReturnsForAnyArgs(ValueTask.FromResult<Error?>(null));
        return store;
    }

    private ServiceProvider Build()
    {
        var services = TestHost.CreateServices(_time);
        services.AddMsgHatch(static o => o.EnableLogging = false).UseTenantRegistryStore(_ => _store).UseStoredTenants();
        return services.Build();
    }
}
