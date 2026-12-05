using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Inbox;
using MsgHatch.Domain.Routing;
using MsgHatch.Domain.Tests.Unit.TestTypes;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using static MsgHatch.Domain.Tests.Unit.TestTypes.TestRoutes;

namespace MsgHatch.Domain.Tests.Unit.Dispatch;

/// <summary>The logger scope <c>LinkedTraceId</c> of each inbox message (D454).</summary>
public sealed partial class InboxProcessorUnitTests
{
    private static readonly EventId _routerEvent = new(9001, "HostRouter");

    private static readonly Action<MsgHatchBuilder> _withLogging = static b => b.Services.Configure<MsgHatchOptions>(static o => o.EnableLogging = true);

    [Fact]
    public async Task ProcessPendingAsync_StoredContext_GivesTheRecordOfTheRouterTheLinkedTraceId_D454()
    {
        // Arrange
        await using var provider = Build();
        await AddAsync(provider, AMessage() with { TraceParent = _messageTraceParent });
        RouterLogs(LinkedTrace.HostLogger(provider));

        // Act
        await provider.GetRequiredService<IInboxProcessor>().ProcessPendingAsync(10, Ct);

        // Assert
        Assert.Equal(LinkedTrace.Of(_messageTraceId), LinkedTrace.ScopeOf(Assert.Single(provider.LogRecords(), static r => r.Id == _routerEvent)));
    }

    [Fact]
    public async Task ProcessPendingAsync_StoredContextAndAFailedRoute_GivesTheEvent1013TheLinkedTraceId_D454()
    {
        // Arrange
        _router.RouteAsync(default!, Ct).ReturnsForAnyArgs(ValueTask.FromResult<ErrorOr<IReadOnlyList<MessageRoute>>>(
            new[] { ARoute("u1", address: _address), ARoute("u2", channel: new ChannelId("Unknown")) })); // no registration on the channel
        await using var provider = Build();
        await AddAsync(provider, AMessage() with { TraceParent = _messageTraceParent });

        // Act
        await provider.GetRequiredService<IInboxProcessor>().ProcessPendingAsync(10, Ct);

        // Assert
        Assert.Equal(LinkedTrace.Of(_messageTraceId), LinkedTrace.ScopeOf(Assert.Single(provider.LogRecords(), static r => r.Id.Id == 1013)));
    }

    [Fact]
    public async Task ProcessPendingAsync_StoredContextAndARouterThatThrows_GivesTheEvent1401TheLinkedTraceId_D454()
    {
        // Arrange
        _router.RouteAsync(default!, Ct).ThrowsForAnyArgs(new InvalidOperationException("defective router"));
        await using var provider = Build();
        await AddAsync(provider, AMessage() with { TraceParent = _messageTraceParent });

        // Act
        await provider.GetRequiredService<IInboxProcessor>().ProcessPendingAsync(10, Ct);

        // Assert
        Assert.Equal(LinkedTrace.Of(_messageTraceId), LinkedTrace.ScopeOf(Assert.Single(provider.LogRecords(), static r => r.Id.Id == 1401)));
    }

    [Fact]
    public async Task ProcessPendingAsync_StoredContextAndAStoreThatThrowsAtTheRecord_GivesTheEvent1401TheLinkedTraceId_D454()
    {
        // Arrange
        var message = AMessage() with { TraceParent = _messageTraceParent };
        var store = AStoreThatClaims(message);
        store.CompleteAsync(message, Arg.Any<DateTime>(), Arg.Any<CancellationToken>()).Throws(new InvalidOperationException("defective store"));
        await using var provider = Build(more: b => b.UseInboxDispatchStore(_ => store));

        // Act
        await provider.GetRequiredService<IInboxProcessor>().ProcessPendingAsync(10, Ct);

        // Assert
        Assert.Equal(LinkedTrace.Of(_messageTraceId), LinkedTrace.ScopeOf(Assert.Single(provider.LogRecords(), static r => r.Id.Id == 1401)));
        _ = store.Received(1).CompleteAsync(message, Arg.Any<DateTime>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ProcessPendingAsync_StoredContext_GivesTheRecordOfTheTryTheLinkedTraceIdAndTheNextClaimNoScope_D454()
    {
        // Arrange
        await using var provider = Build(_withLogging);
        await AddAsync(provider, AMessage() with { TraceParent = _messageTraceParent });

        // Act
        await provider.GetRequiredService<IInboxProcessor>().ProcessPendingAsync(10, Ct);

        // Assert
        Assert.Equal(LinkedTrace.Of(_messageTraceId), LinkedTrace.ScopeOf(Assert.Single(provider.LogRecords(), static r => r.Id.Id == 1204)));
        Assert.Equal([], provider.LogRecords().Where(static r => r.Id.Id == 1202).SelectMany(LinkedTrace.ScopeOf));
    }

    [Fact]
    public async Task ProcessPendingAsync_NoStoredContext_GivesTheRecordsOfTheRouterAndOfTheTryNoScope_D454()
    {
        // Arrange
        await using var provider = Build(_withLogging);
        await AddAsync(provider, AMessage() with { TraceParent = null });
        RouterLogs(LinkedTrace.HostLogger(provider));

        // Act
        await provider.GetRequiredService<IInboxProcessor>().ProcessPendingAsync(10, Ct);

        // Assert
        var records = provider.LogRecords().Where(static r => r.Id == _routerEvent || r.Id.Id == 1204).ToArray();
        Assert.Equal((2, 0), (records.Length, records.SelectMany(LinkedTrace.ScopeOf).Count()));
    }

    private void RouterLogs(ILogger logger) =>
        _router.RouteAsync(default!, Ct).ReturnsForAnyArgs(_ =>
        {
            logger.Log(LogLevel.Information, _routerEvent, "Routed", null, static (state, _) => state);
            return ValueTask.FromResult<ErrorOr<IReadOnlyList<MessageRoute>>>(new[] { ARoute("u1", address: _address) });
        });
}
