using Microsoft.Extensions.Logging;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Persistence;
using MsgHatch.Tests.Unit.TestTypes;
using NSubstitute;

namespace MsgHatch.Tests.Unit.Pipeline;

/// <summary>
/// The check of the tenant of an event against the tenant source of the host (D479, D480, D492): with
/// <see cref="UnknownTenantHandling.Refuse"/>, an unknown tenant gives <see cref="FailureTypes.NotFound"/> before a keyed
/// resolve, and with <see cref="UnknownTenantHandling.Store"/>, the event goes on with the Warning event 1014.
/// </summary>
public sealed partial class NotificationServiceUnitTests
{
    private const int _unknownTenantStoredId = 1014;

    public static TheoryData<UnknownTenantHandling, int?, int> TenantSourceErrorRows => new()
    {
        { UnknownTenantHandling.Refuse, 503, 0 },
        { UnknownTenantHandling.Store, null, 1 },
    };

    [Fact]
    public async Task AcceptAsync_UnknownTenantAndRefuse_GivesNotFoundAndResolvesNoKeyedService()
    {
        // Arrange
        var source = ATenantSource(FailureOr<bool>.ForValue(false));
        await using var provider = _doubles.Build(_time, more: b => b
            .UseTenantSource(_ => source)
            .ConfigureInboxDispatch(static o => o.UnknownTenant = UnknownTenantHandling.Refuse));

        // Act
        var result = await AcceptAsync(provider, new TestEvent("text"), AContext(_tenant));

        // Assert
        Assert.Equal((FailureTypes.NotFound, 0), (result.Failure?.Type, _doubles.CreatedKeys.Count));
    }

    [Fact]
    public async Task ProcessAsync_UnknownTenantAndRefuse_GivesNotFoundAndResolvesNoKeyedService()
    {
        // Arrange
        var source = ATenantSource(FailureOr<bool>.ForValue(false));
        await using var provider = _doubles.Build(_time, more: b => b
            .UseTenantSource(_ => source)
            .ConfigureInboxDispatch(static o => o.UnknownTenant = UnknownTenantHandling.Refuse));

        // Act
        var result = await ProcessAsync(provider, AContext(_tenant));

        // Assert
        Assert.Equal((FailureTypes.NotFound, 0), (result.Failure?.Type, _doubles.CreatedKeys.Count));
    }

    [Fact]
    public async Task AcceptAsync_UnknownTenantAndStore_StoresTheMessageAndLogs1014WithTheTenantId()
    {
        // Arrange
        var source = ATenantSource(FailureOr<bool>.ForValue(false));
        await using var provider = _doubles.Build(_time, more: b => b
            .UseTenantSource(_ => source)
            .ConfigureInboxDispatch(static o => o.UnknownTenant = UnknownTenantHandling.Store));
        var context = AContext(_tenant);

        // Act
        var result = await AcceptAsync(provider, new TestEvent("text"), context);

        // Assert
        var record = Assert.Single(provider.LogRecords(), static r => r.Id.Id == _unknownTenantStoredId);
        Assert.Equal(
            (context.MessageId, 1, LogLevel.Warning, "t1", context.MessageId.ToString()),
            (result.Value, _doubles.Accepted.Count, record.Level, record.GetStructuredStateValue("Tenant"), record.GetStructuredStateValue("MessageId")));
    }

    [Theory]
    [MemberData(nameof(TenantSourceErrorRows))]
    public async Task AcceptAsync_ErrorOfTheTenantSource_GivesThatErrorWithRefuse_AndStoresWithStore(
        UnknownTenantHandling handling, int? expectedCode, int expectedAccepted)
    {
        // Arrange
        var source = ATenantSource(new Failure(FailureTypes.Unavailable));
        await using var provider = _doubles.Build(_time, more: b => b
            .UseTenantSource(_ => source)
            .ConfigureInboxDispatch(o => o.UnknownTenant = handling));

        // Act
        var result = await AcceptAsync(provider, new TestEvent("text"), AContext(_tenant));

        // Assert
        Assert.Equal(
            (handling, expectedCode, expectedAccepted, 0),
            (handling, result.Failure?.Type.Code, _doubles.Accepted.Count, provider.LogRecords().Count(static r => r.Id.Id == _unknownTenantStoredId)));
    }

    [Fact]
    public async Task AcceptAsync_TenantThatTheSourceKnows_StoresTheMessageAndLogsNo1014()
    {
        // Arrange
        var source = ATenantSource(FailureOr<bool>.ForValue(true));
        await using var provider = _doubles.Build(_time, more: b => b.UseTenantSource(_ => source));

        // Act
        var result = await AcceptAsync(provider, new TestEvent("text"), AContext(_tenant));

        // Assert
        Assert.Equal(
            (true, 1, 0),
            (result.IsSuccess, _doubles.Accepted.Count, provider.LogRecords().Count(static r => r.Id.Id == _unknownTenantStoredId)));
    }

    [Fact]
    public async Task AcceptAsync_EventWithNoTenant_CallsNoContainsAsync()
    {
        // Arrange
        var source = ATenantSource(FailureOr<bool>.ForValue(false));
        await using var provider = _doubles.Build(_time, more: b => b.UseTenantSource(_ => source));

        // Act
        var result = await AcceptAsync(provider, new TestEvent("text"), AContext(tenant: null));

        // Assert
        Assert.True(result.IsSuccess);
        await source.DidNotReceiveWithAnyArgs().ContainsAsync(default, Ct);
    }

    [Fact]
    public async Task AcceptAsync_HostWithNoTenantSource_StoresTheEventOfATenant()
    {
        // Arrange
        await using var provider = _doubles.Build(_time);

        // Act
        var result = await AcceptAsync(provider, new TestEvent("text"), AContext(_tenant));

        // Assert
        Assert.Equal((true, 1), (result.IsSuccess, _doubles.Accepted.Count));
    }

    private static ITenantSource ATenantSource(FailureOr<bool> contains)
    {
        var source = Substitute.For<ITenantSource>();
        source.ContainsAsync(default, default).ReturnsForAnyArgs(ValueTask.FromResult(contains));
        return source;
    }
}
