using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Inbox;
using MsgHatch.Domain.Outbox;
using MsgHatch.Domain.Persistence;
using MsgHatch.Tests.Unit.TestTypes;
using NSubstitute;

namespace MsgHatch.Tests.Unit.Persistence;

/// <summary>The standard logging wrapper tests for <see cref="ITenantSource"/>.</summary>
public sealed class TenantSourceLoggingWrapperUnitTests
{
    private const string _secretTenant = "tenant-of-client1@example.com";

    [Fact]
    public async Task GetTenantsAsync_TransientError_ReturnsTheSameErrorAndLogsAWarningWithItsEventId()
    {
        // Arrange
        var expected = new Failure(FailureTypes.Unavailable);
        var inner = ASourceOf(expected);
        await using var provider = BuildWith(inner);

        // Act
        var result = await provider.GetRequiredService<ITenantSource>().GetTenantsAsync(Ct);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal((expected, LogLevel.Warning, 1501), (result.Failure, record.Level, record.Id.Id));
        _ = inner.Received(1).GetTenantsAsync(Ct);
    }

    [Fact]
    public async Task GetTenantsAsync_PermanentError_LogsAnErrorWithItsEventId()
    {
        // Arrange
        var inner = ASourceOf(new Failure(FailureTypes.SerializationFailed));
        await using var provider = BuildWith(inner);

        // Act
        await provider.GetRequiredService<ITenantSource>().GetTenantsAsync(Ct);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal((LogLevel.Error, 1501), (record.Level, record.Id.Id));
        _ = inner.Received(1).GetTenantsAsync(Ct);
    }

    [Fact]
    public async Task GetTenantsAsync_Cancelled_LogsAnInformationRecordWithItsEventId()
    {
        // Arrange
        var inner = ASourceOf(new Failure(FailureTypes.OperationCancelled));
        await using var provider = BuildWith(inner);

        // Act
        await provider.GetRequiredService<ITenantSource>().GetTenantsAsync(Ct);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal((LogLevel.Information, 1501), (record.Level, record.Id.Id));
        _ = inner.Received(1).GetTenantsAsync(Ct);
    }

    [Fact]
    public async Task GetTenantsAsync_TwoTenants_ReturnsThemUnchangedAndLogsTheirCountAndNoTenantId()
    {
        // Arrange
        IReadOnlyList<TenantId> tenants = [new TenantId(_secretTenant), new TenantId("t2")];
        var inner = ASourceOf(tenants);
        await using var provider = BuildWith(inner);

        // Act
        var result = await provider.GetRequiredService<ITenantSource>().GetTenantsAsync(Ct);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Same(tenants, result.Value);
        Assert.Equal((LogLevel.Debug, 1500, "2", false), (record.Level, record.Id.Id, record.GetStructuredStateValue("TenantCount"), record.ContainsText(_secretTenant)));
        _ = inner.Received(1).GetTenantsAsync(Ct);
    }

    [Fact]
    public async Task ContainsAsync_InnerWithItsOwnLookup_ReturnsItsResultReadsNoListAndLogsTheTenantId_D370()
    {
        // Arrange
        var tenant = new TenantId("t1");
        var inner = Substitute.For<ITenantSource>();
        inner.ContainsAsync(default, Ct).ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<bool>.ForValue(true)));
        await using var provider = BuildWith(inner);

        // Act
        var result = await provider.GetRequiredService<ITenantSource>().ContainsAsync(tenant, Ct);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal(
            (true, LogLevel.Debug, 1503, "t1", "True"),
            (result.Value, record.Level, record.Id.Id, record.GetStructuredStateValue("TenantId"), record.GetStructuredStateValue("Found")));
        await inner.Received(1).ContainsAsync(tenant, Ct);
        await inner.DidNotReceiveWithAnyArgs().GetTenantsAsync(Ct);
    }

    [Fact]
    public async Task ContainsAsync_TransientError_ReturnsTheSameErrorAndLogsAWarningWithItsEventIdAndTheTenantId_D370()
    {
        // Arrange
        var expected = new Failure(FailureTypes.Unavailable);
        var inner = Substitute.For<ITenantSource>();
        inner.ContainsAsync(default, Ct).ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<bool>.ForFailure(expected)));
        await using var provider = BuildWith(inner);

        // Act
        var result = await provider.GetRequiredService<ITenantSource>().ContainsAsync(new TenantId("t1"), Ct);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal((expected, LogLevel.Warning, 1504, "t1"), (result.Failure, record.Level, record.Id.Id, record.GetStructuredStateValue("TenantId")));
        await inner.Received(1).ContainsAsync(new TenantId("t1"), Ct);
    }

    [Fact]
    public async Task UseStorageForEachTenant_EnableLoggingFalse_RegistersNoLoggingWrapper()
    {
        // Arrange
        var inner = ASourceOf([]);
        await using var provider = BuildWith(inner, enableLogging: false);

        // Act
        var source = provider.GetRequiredService<ITenantSource>();

        // Assert
        Assert.Same(inner, source);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static ITenantSource ASourceOf(FailureOr<IReadOnlyList<TenantId>> result)
    {
        var source = Substitute.For<ITenantSource>();
        source.GetTenantsAsync(default).ReturnsForAnyArgs(ValueTask.FromResult(result));
        return source;
    }

    private static ITenantSource ASourceOf(Failure error) => ASourceOf(FailureOr<IReadOnlyList<TenantId>>.ForFailure(error));

    private static ITenantSource ASourceOf(IReadOnlyList<TenantId> tenants) => ASourceOf(FailureOr<IReadOnlyList<TenantId>>.ForValue(tenants));

    private static ServiceProvider BuildWith(ITenantSource inner, bool enableLogging = true)
    {
        var services = TestHost.CreateServices();
        services.AddMsgHatch(o => o.EnableLogging = enableLogging).UseStorageForEachTenant(
            _ => inner,
            static (_, key) => new InMemoryInboxStore().For(key), static (_, _) => new InMemoryInboxStore(),
            static (_, key) => new InMemoryOutboxStore().For(key), static (_, _) => new InMemoryOutboxStore());
        return services.Build();
    }
}
