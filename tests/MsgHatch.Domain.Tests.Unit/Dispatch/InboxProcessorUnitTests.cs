using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Globalization;
using System.Threading.Channels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.Metrics.Testing;
using Microsoft.Extensions.Logging;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Inbox;
using MsgHatch.Domain.Outbox;
using MsgHatch.Domain.Routing;
using MsgHatch.Domain.Telemetry;
using MsgHatch.Domain.Tests.Unit.TestTypes;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using static MsgHatch.Domain.Tests.Unit.TestTypes.TestRoutes;

namespace MsgHatch.Domain.Tests.Unit.Dispatch;

/// <summary>The inbox processor through <see cref="IInboxProcessor"/> (section 4.8, the processing of one claimed received message).</summary>
[Collection(SequentialTelemetry.Name)]
public sealed class InboxProcessorUnitTests
{
    private const string _messageTraceParent = "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01";
    private const string _address = "client1@example.com";
    private static readonly Guid _fixedId = Guid.Parse("11223344-5566-7788-99aa-bbccddeeff00");
    private static readonly TenantKey _t1 = TenantKey.For(new TenantId("t1"));

    private readonly WaitRecordingTimeProvider _time = new();
    private readonly IMessageRouter<TestEvent> _router = PipelineDoubles.RouterGiving<TestEvent>(static () => [ARoute("u1", address: _address)]);
    private readonly ConcurrentQueue<TenantKey> _routerKeys = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ProcessPendingAsync_ClaimedMessageOfATenant_RunsThePipelineWithTheServicesOfItsTenantAndCompletesIt()
    {
        // Arrange
        const string text = "Order 1001";
        await using var provider = Build();
        var message = await AddAsync(provider, AMessage(_t1, text));

        // Act
        var summary = await provider.GetRequiredService<IInboxProcessor>().ProcessPendingAsync(10, Ct);

        // Assert
        Assert.Equal(new DispatchSummary(1, 1, 0, 0), summary.Value);
        Assert.Equal([_t1], _routerKeys);
        Assert.Equal(new TestEvent(text), RoutedMessage().Event);
        Assert.Equal(DeliveryStatus.Done, Stored(provider, message).Delivery.Status);
        var stored = Assert.Single(provider.GetRequiredService<InMemoryOutboxStore>().GetMessages());
        Assert.Equal(((TenantId?)_t1.Tenant, (object)new TestEnvelope($"{text} for {_address}")), (stored.Tenant, stored.Content));
        _ = _router.Received(1).RouteAsync(
            Arg.Is<ReceivedMessage<TestEvent>>(m => m.Delivery.Id == message.Delivery.Id && m.Tenant == _t1.Tenant), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ProcessPendingAsync_MessageOfADisabledMessageType_CompletesItAndStoresNothing()
    {
        // Arrange
        await using var provider = Build(more: static b => b.UseStoredRegistry());
        var disabled = new MessageTypeEntry(new MessageType("TestEvent"), null, null, Enabled: false, [], Revision: 0, default);
        await provider.GetRequiredService<IRegistryWriter>().SaveMessageTypeAsync(disabled, Ct);
        var message = await AddAsync(provider, AMessage());

        // Act
        var summary = await provider.GetRequiredService<IInboxProcessor>().ProcessPendingAsync(10, Ct);

        // Assert
        Assert.Equal((new DispatchSummary(1, 1, 0, 0), DeliveryStatus.Done), (summary.Value, Stored(provider, message).Delivery.Status));
        Assert.Empty(provider.GetRequiredService<InMemoryOutboxStore>().GetMessages());
        _ = _router.DidNotReceiveWithAnyArgs().RouteAsync(default!, Ct);
    }

    [Fact]
    public async Task ProcessPendingAsync_OldVersion_RoutesTheEventThatTheRegisteredFunctionUpgraded()
    {
        // Arrange
        await using var provider = Build();
        await provider.GetRequiredService<InMemoryInboxStore>().For(TenantKey.None)
            .AddAsync(TestMessages.AReceivedMessage(new TestEventV1("old"), contentVersion: 1), Ct);

        // Act
        await provider.GetRequiredService<IInboxProcessor>().ProcessPendingAsync(10, Ct);

        // Assert
        var routed = RoutedMessage();
        Assert.Equal((new TestEvent("old upgraded"), 2), (routed.Event, routed.ContentVersion));
    }

    [Fact]
    public async Task ProcessPendingAsync_OldVersionWithTheTypeOfTheCurrentVersion_RoutesTheEventThatTheRegisteredFunctionUpgraded()
    {
        // Arrange
        await using var provider = BuildWithAnUpgradeOfTheCurrentType();
        await AddAsync(provider, AMessage(text: "old") with { ContentVersion = 1 });

        // Act
        await provider.GetRequiredService<IInboxProcessor>().ProcessPendingAsync(10, Ct);

        // Assert
        var routed = RoutedMessage();
        Assert.Equal((new TestEvent("old fixed"), 2), (routed.Event, routed.ContentVersion));
    }

    [Fact]
    public async Task ProcessPendingAsync_EventThatWaitedOneHourAndAnExpiryOfFiveMinutes_GivesAnExpiryFiveMinutesAfterTheAcceptTime()
    {
        // Arrange
        await using var provider = Build(more: static b => b.Services.Configure<RetryOptions>("Test:TestEnvelope", static o => o.Expiry = TimeSpan.FromMinutes(5)));
        var acceptedAtUtc = _time.UtcNow.AddHours(-1);
        var message = await AddAsync(provider, AMessage() with { Delivery = TestMessages.ADeliveryState() with { CreatedAtUtc = acceptedAtUtc, NextTryAtUtc = acceptedAtUtc } });

        // Act
        await provider.GetRequiredService<IInboxProcessor>().ProcessPendingAsync(10, Ct);

        // Assert
        var delivery = Assert.Single(provider.GetRequiredService<InMemoryOutboxStore>().GetMessages()).Delivery;
        Assert.Equal(((DateTime?)acceptedAtUtc.AddMinutes(5), _time.UtcNow), (delivery.ExpiresAtUtc, delivery.CreatedAtUtc));
        _ = _router.Received(1).RouteAsync(Arg.Is<ReceivedMessage<TestEvent>>(m => m.Delivery.Id == message.Delivery.Id), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ProcessPendingAsync_NewerVersionOfTheCurrentEventType_FailsWithATransientUnsupportedVersionAndDoesNotRunThePipeline()
    {
        // Arrange
        await using var provider = Build();
        var message = await AddAsync(provider, AMessage() with { ContentVersion = 3 });

        // Act
        var summary = await provider.GetRequiredService<IInboxProcessor>().ProcessPendingAsync(10, Ct);

        // Assert
        var delivery = Stored(provider, message).Delivery;
        Assert.Equal(
            (DeliveryStatus.Pending, true, 1),
            (delivery.Status, delivery.LastError?.StartsWith("UnsupportedVersion", StringComparison.Ordinal), summary.Value.Retried));
        Assert.Empty(_router.ReceivedCalls());
    }

    [Fact]
    public async Task ProcessPendingAsync_TokenCancelledDuringThePipeline_RecordsNothingAndTheNextClaimGetsTheMessageAfterItsLease()
    {
        // Arrange
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        _router.RouteAsync(default!, Ct).ReturnsForAnyArgs(
            _ =>
            {
                stop.Cancel();
                return ValueTask.FromResult<ErrorOr<IReadOnlyList<MessageRoute>>>(new Error(Errors.OperationCancelled));
            },
            _ => ValueTask.FromResult(ErrorOr<IReadOnlyList<MessageRoute>>.ForValue([])));
        await using var provider = Build();
        var message = await AddAsync(provider, AMessage());
        var processor = provider.GetRequiredService<IInboxProcessor>();
        await processor.ProcessPendingAsync(10, stop.Token);
        var afterTheStop = Stored(provider, message).Delivery;
        _time.Advance(TimeSpan.FromSeconds(60));

        // Act
        var summary = await processor.ProcessPendingAsync(10, Ct);

        // Assert
        Assert.Equal((0, (DateTime?)null, DeliveryStatus.Pending), (afterTheStop.TryCount, afterTheStop.LastTryAtUtc, afterTheStop.Status));
        Assert.Equal(new DispatchSummary(1, 1, 0, 0), summary.Value);
        _ = _router.Received(2).RouteAsync(Arg.Is<ReceivedMessage<TestEvent>>(m => m.Delivery.Id == message.Delivery.Id), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ProcessPendingAsync_StopRightAfterThePipelineSucceeds_CompletesTheMessageWithATokenThatTheStopDoesNotCancel_D383()
    {
        // Arrange
        var message = AMessage();
        var store = AStoreThatClaims(message);
        var cancelledAtTheComplete = new ConcurrentQueue<bool>();
        store.CompleteAsync(message, Arg.Any<DateTime>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            cancelledAtTheComplete.Enqueue(call.ArgAt<CancellationToken>(2).IsCancellationRequested);
            return ValueTask.FromResult<Error?>(null);
        });
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        RouterGivesNoRouteAndThenCancels(stop);
        await using var provider = Build(more: b => b.UseInboxDispatchStore(_ => store));

        // Act
        var summary = await provider.GetRequiredService<IInboxProcessor>().ProcessPendingAsync(10, stop.Token);

        // Assert
        Assert.Equal((Errors.OperationCancelled, false), (summary.Error?.Type, Assert.Single(cancelledAtTheComplete)));
        _ = store.DidNotReceiveWithAnyArgs().FailAsync(default!, default!, default, default, Ct);
    }

    [Fact]
    public async Task ProcessPendingAsync_StopAndACompleteThatHangs_EndsTheCompleteWithATimeLimitOfFiveSeconds_D383()
    {
        // Arrange
        var message = AMessage();
        var store = AStoreThatClaims(message);
        var completeStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        store.CompleteAsync(message, Arg.Any<DateTime>(), Arg.Any<CancellationToken>())
            .Returns(call => HungStore.CallAsync(completeStarted, call.ArgAt<CancellationToken>(2)));
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        RouterGivesNoRouteAndThenCancels(stop);
        await using var provider = Build(more: b => b.UseInboxDispatchStore(_ => store));
        var processing = provider.GetRequiredService<IInboxProcessor>().ProcessPendingAsync(10, stop.Token).AsTask();
        await completeStarted.Task.WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);

        // Act
        _time.Advance(TimeSpan.FromSeconds(5));

        // Assert
        var summary = await processing.WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);
        Assert.Equal(
            (Errors.OperationCancelled, TimeSpan.FromSeconds(5), false),
            (summary.Error?.Type, await _time.NextWaitAsync(), _time.HasMoreWaits));
    }

    private void RouterGivesNoRouteAndThenCancels(CancellationTokenSource stop) =>
        _router.RouteAsync(default!, default).ReturnsForAnyArgs(_ =>
        {
            stop.Cancel();
            return ValueTask.FromResult(ErrorOr<IReadOnlyList<MessageRoute>>.ForValue([]));
        });

    [Fact]
    public async Task ProcessPendingAsync_TwoMessages_CreatesANewDiScopeForEach()
    {
        // Arrange
        await using var provider = Build();
        var first = await AddAsync(provider, AMessage());
        var second = await AddAsync(provider, AMessage());

        // Act
        await provider.GetRequiredService<IInboxProcessor>().ProcessPendingAsync(10, Ct);

        // Assert
        Assert.Equal([TenantKey.None, TenantKey.None], _routerKeys);
        _ = _router.Received(1).RouteAsync(Arg.Is<ReceivedMessage<TestEvent>>(m => m.Delivery.Id == first.Delivery.Id), Arg.Any<CancellationToken>());
        _ = _router.Received(1).RouteAsync(Arg.Is<ReceivedMessage<TestEvent>>(m => m.Delivery.Id == second.Delivery.Id), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ProcessPendingAsync_TransientRouterError_FailsTheMessageWithTheExactNextTryTime()
    {
        // Arrange
        RouterGives(new Error(Errors.RateLimited, "Too many"));
        await using var provider = Build();
        var message = await AddAsync(provider, AMessage(id: _fixedId));

        // Act
        var summary = await provider.GetRequiredService<IInboxProcessor>().ProcessPendingAsync(10, Ct);

        // Assert
        var delivery = Stored(provider, message).Delivery;
        Assert.Equal(
            (DeliveryStatus.Pending, 1, DateTime.Parse("2030-01-01T00:00:05.1178373Z", CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal), "RateLimited: Too many", 1),
            (delivery.Status, delivery.TryCount, delivery.NextTryAtUtc, delivery.LastError, summary.Value.Retried));
        _ = _router.Received(1).RouteAsync(Arg.Is<ReceivedMessage<TestEvent>>(m => m.Delivery.Id == _fixedId), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ProcessPendingAsync_TransientRouterErrorWithAWaitLongerThanTheSchedule_GivesTheNextTryTimeOfTheWait()
    {
        // Arrange
        RouterGives(new Error(Errors.RateLimited) { RetryAfter = TimeSpan.FromMinutes(1) });
        await using var provider = Build();
        var message = await AddAsync(provider, AMessage(id: _fixedId));

        // Act
        await provider.GetRequiredService<IInboxProcessor>().ProcessPendingAsync(10, Ct);

        // Assert
        Assert.Equal(
            DateTime.Parse("2030-01-01T00:01:00Z", CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal),
            Stored(provider, message).Delivery.NextTryAtUtc);
        _ = _router.Received(1).RouteAsync(Arg.Is<ReceivedMessage<TestEvent>>(m => m.Delivery.Id == _fixedId), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ProcessPendingAsync_PermanentRouterError_FailsTheMessagePermanently()
    {
        // Arrange
        RouterGives(new Error(Errors.ValidationFailed));
        await using var provider = Build();
        var message = await AddAsync(provider, AMessage());

        // Act
        var summary = await provider.GetRequiredService<IInboxProcessor>().ProcessPendingAsync(10, Ct);

        // Assert
        Assert.Equal((DeliveryStatus.Failed, "ValidationFailed", 1), (Stored(provider, message).Delivery.Status, Stored(provider, message).Delivery.LastError, summary.Value.Failed));
        _ = _router.Received(1).RouteAsync(Arg.Is<ReceivedMessage<TestEvent>>(m => m.Delivery.Id == message.Delivery.Id), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ProcessPendingAsync_TransientRouterErrorOnTheLastTry_FailsTheMessagePermanently()
    {
        // Arrange
        RouterGives(new Error(Errors.RateLimited));
        await using var provider = Build();
        var message = await AddAsync(provider, AMessage(maxTryCount: 1));

        // Act
        await provider.GetRequiredService<IInboxProcessor>().ProcessPendingAsync(10, Ct);

        // Assert
        Assert.Equal(DeliveryStatus.Failed, Stored(provider, message).Delivery.Status);
        _ = _router.Received(1).RouteAsync(Arg.Is<ReceivedMessage<TestEvent>>(m => m.Delivery.Id == message.Delivery.Id), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ProcessPendingAsync_RouterThatThrows_FailsTheMessageWithTheNameOfTheExceptionTypeAndANextTryTime_D368()
    {
        // Arrange
        _router.RouteAsync(default!, Ct).ThrowsForAnyArgs(new InvalidOperationException($"defective router for {_address}"));
        await using var provider = Build();
        var message = await AddAsync(provider, AMessage());

        // Act
        await provider.GetRequiredService<IInboxProcessor>().ProcessPendingAsync(10, Ct);

        // Assert
        var delivery = Stored(provider, message).Delivery;
        Assert.Equal((DeliveryStatus.Pending, "Exception: InvalidOperationException"), (delivery.Status, delivery.LastError));
        _ = _router.Received(1).RouteAsync(Arg.Is<ReceivedMessage<TestEvent>>(m => m.Delivery.Id == message.Delivery.Id), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ProcessPendingAsync_RouterThatThrows_LogsTheEvent1401WithTheException_D368()
    {
        // Arrange
        var thrown = new InvalidOperationException($"defective router for {_address}");
        _router.RouteAsync(default!, Ct).ThrowsForAnyArgs(thrown);
        await using var provider = Build();
        await AddAsync(provider, AMessage());

        // Act
        await provider.GetRequiredService<IInboxProcessor>().ProcessPendingAsync(10, Ct);

        // Assert
        var record = Assert.Single(provider.LogRecords(), static r => r.Id.Id == 1401);
        Assert.Equal((LogLevel.Error, "500", thrown), (record.Level, record.GetStructuredStateValue("ErrorCode"), record.Exception));
    }

    [Fact]
    public async Task ProcessPendingAsync_ClaimThatThrows_GivesExceptionWithTheExceptionAndTheNameOfItsType_D368()
    {
        // Arrange
        var thrown = new InvalidOperationException("The file /data/inbox/tenants/acme/pending is locked.");
        var store = Substitute.For<IInboxDispatchStore>();
        store.ClaimDueAsync(default, default, default, Ct).ThrowsAsyncForAnyArgs(thrown);
        await using var provider = Build(more: b => b.UseInboxDispatchStore(_ => store));

        // Act
        var summary = await provider.GetRequiredService<IInboxProcessor>().ProcessPendingAsync(10, Ct);

        // Assert
        Assert.Equal(
            ((ErrorType?)Errors.Exception, thrown, nameof(InvalidOperationException)),
            (summary.Error?.Type, summary.Error?.Exception, summary.Error?.Message));
        await store.Received(1).ClaimDueAsync(10, Arg.Any<DateTime>(), Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ProcessPendingAsync_UnregisteredMessageType_FailsTheMessagePermanentlyWithNotFound()
    {
        // Arrange
        await using var provider = Build();
        var message = await AddAsync(provider, AMessage() with { Type = new MessageType("Unknown") });

        // Act
        await provider.GetRequiredService<IInboxProcessor>().ProcessPendingAsync(10, Ct);

        // Assert
        var delivery = Stored(provider, message).Delivery;
        Assert.Equal((DeliveryStatus.Failed, true), (delivery.Status, delivery.LastError?.StartsWith("NotFound", StringComparison.Ordinal)));
        _ = _router.DidNotReceiveWithAnyArgs().RouteAsync(default!, Ct);
    }

    [Fact]
    public async Task ProcessPendingAsync_StoreThatThrowsForTheFirstMessage_LogsExceptionAndCompletesTheNextMessage()
    {
        // Arrange
        var (first, second) = (AMessage(), AMessage());
        var store = Substitute.For<IInboxDispatchStore>();
        store.ClaimDueAsync(default, default, default, Ct).ReturnsForAnyArgs(
            ValueTask.FromResult(ErrorOr<ClaimResult<ReceivedMessage>>.ForValue(new ClaimResult<ReceivedMessage>([first, second], null))));
        store.CompleteAsync(first, Arg.Any<DateTime>(), Arg.Any<CancellationToken>()).Throws(new InvalidOperationException("defective store"));
        await using var provider = Build(more: b => b.UseInboxDispatchStore(_ => store).ConfigureInboxDispatch(static o => o.MaxDegreeOfParallelism = 1));

        // Act
        await provider.GetRequiredService<IInboxProcessor>().ProcessPendingAsync(10, Ct);

        // Assert
        await store.Received(1).CompleteAsync(second, Arg.Any<DateTime>(), Arg.Any<CancellationToken>());
        var record = Assert.Single(provider.LogRecords(), static r => r.Id.Id == 1401);
        Assert.Equal((LogLevel.Error, "500"), (record.Level, record.GetStructuredStateValue("ErrorCode")));
    }

    [Fact]
    public async Task ProcessPendingAsync_CompleteThatGivesConflict_LogsTheEvent1405AndCountsNoResult_D373()
    {
        // Arrange
        var message = AMessage();
        var store = AStoreThatClaims(message);
        store.CompleteAsync(message, Arg.Any<DateTime>(), Arg.Any<CancellationToken>())
            .Returns(ValueTask.FromResult<Error?>(new Error(Errors.Conflict)));
        await using var provider = Build(more: b => b.UseInboxDispatchStore(_ => store));

        // Act
        var summary = await provider.GetRequiredService<IInboxProcessor>().ProcessPendingAsync(10, Ct);

        // Assert
        Assert.Equal(new DispatchSummary(1, 0, 0, 0), summary.Value);
        var record = Assert.Single(provider.LogRecords(), static r => r.Id.Id == 1405);
        Assert.Equal(
            (LogLevel.Information, message.Delivery.Id.ToString()),
            (record.Level, record.GetStructuredStateValue("MessageId")));
        _ = store.DidNotReceiveWithAnyArgs().FailAsync(default!, default!, default, default, Ct);
    }

    [Fact]
    public async Task ProcessPendingAsync_FailThatGivesConflict_LogsTheEvent1405AndCountsNoResult_D373()
    {
        // Arrange
        RouterGives(new Error(Errors.ValidationFailed));
        var message = AMessage();
        var store = AStoreThatClaims(message);
        store.FailAsync(message, Arg.Any<string>(), Arg.Any<DateTime>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .Returns(ValueTask.FromResult<Error?>(new Error(Errors.Conflict)));
        await using var provider = Build(more: b => b.UseInboxDispatchStore(_ => store));

        // Act
        var summary = await provider.GetRequiredService<IInboxProcessor>().ProcessPendingAsync(10, Ct);

        // Assert
        Assert.Equal(new DispatchSummary(1, 0, 0, 0), summary.Value);
        Assert.Equal(LogLevel.Information, Assert.Single(provider.LogRecords(), static r => r.Id.Id == 1405).Level);
        _ = store.DidNotReceiveWithAnyArgs().CompleteAsync(default!, default, Ct);
    }

    [Fact]
    public async Task ProcessPendingAsync_CompleteThatGivesAnotherError_LogsNoLostLease()
    {
        // Arrange
        var message = AMessage();
        var store = AStoreThatClaims(message);
        store.CompleteAsync(message, Arg.Any<DateTime>(), Arg.Any<CancellationToken>())
            .Returns(ValueTask.FromResult<Error?>(new Error(Errors.Unavailable)));
        await using var provider = Build(more: b => b.UseInboxDispatchStore(_ => store));

        // Act
        var summary = await provider.GetRequiredService<IInboxProcessor>().ProcessPendingAsync(10, Ct);

        // Assert
        Assert.Equal(new DispatchSummary(1, 0, 0, 0), summary.Value);
        Assert.DoesNotContain(provider.LogRecords(), static r => r.Id.Id == 1405);
    }

    [Fact]
    public async Task ProcessPendingAsync_TestMessage_GivesTheTestFlagToEachOutgoingMessage()
    {
        // Arrange
        await using var provider = Build();
        var message = await AddAsync(provider, AMessage() with { Flags = MessageFlags.Test });

        // Act
        await provider.GetRequiredService<IInboxProcessor>().ProcessPendingAsync(10, Ct);

        // Assert
        Assert.Equal([MessageFlags.Test], provider.GetRequiredService<InMemoryOutboxStore>().GetMessages().Select(static m => m.Flags));
        _ = _router.Received(1).RouteAsync(
            Arg.Is<ReceivedMessage<TestEvent>>(m => m.Delivery.Id == message.Delivery.Id && m.Flags == MessageFlags.Test), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ProcessPendingAsync_ListenerOnTheSource_GivesAProcessSpanInANewTraceWithALinkToTheReceivedMessage()
    {
        // Arrange
        await using var provider = Build();
        var message = await AddAsync(provider, AMessage(_t1) with { TraceParent = _messageTraceParent });
        var spans = new ConcurrentQueue<Activity>();
        using var listener = SequentialTelemetry.ListenTo([MsgHatchTelemetry.SourceName, SequentialTelemetry.TestSource.Name], spans);
        using var parent = SequentialTelemetry.TestSource.StartActivity("test")!;

        // Act
        await provider.GetRequiredService<IInboxProcessor>().ProcessPendingAsync(10, Ct);

        // Assert
        var span = Assert.Single(spans, s => Equals(s.GetTagItem("messaging.message.id"), message.Delivery.Id.ToString()));
        var link = Assert.Single(span.Links);
        Assert.Equal(
            ("process TestEvent", ActivityKind.Consumer, default(ActivitySpanId), false, "4bf92f3577b34da6a3ce929d0e0e4736", (object?)"t1"),
            (span.DisplayName, span.Kind, span.ParentSpanId, span.TraceId == parent.TraceId, link.Context.TraceId.ToString(), span.GetTagItem("msghatch.tenant")));
        _ = _router.Received(1).RouteAsync(Arg.Is<ReceivedMessage<TestEvent>>(m => m.Delivery.Id == message.Delivery.Id), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ProcessPendingAsync_ListenerOnTheSource_GivesEachOutgoingMessageTheIdOfTheProcessSpanAsTraceParent()
    {
        // Arrange
        await using var provider = Build();
        var message = await AddAsync(provider, AMessage() with { TraceParent = _messageTraceParent });
        var spans = new ConcurrentQueue<Activity>();
        using var listener = SequentialTelemetry.ListenTo([MsgHatchTelemetry.SourceName], spans);

        // Act
        await provider.GetRequiredService<IInboxProcessor>().ProcessPendingAsync(10, Ct);

        // Assert
        var span = Assert.Single(spans, s => Equals(s.GetTagItem("messaging.message.id"), message.Delivery.Id.ToString()));
        Assert.Equal(span.Id, Assert.Single(provider.GetRequiredService<InMemoryOutboxStore>().GetMessages()).TraceParent);
        _ = _router.Received(1).RouteAsync(Arg.Is<ReceivedMessage<TestEvent>>(m => m.Delivery.Id == message.Delivery.Id), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ProcessPendingAsync_ClaimedMessage_RecordsOneProcessDurationAndCountsNoReceivedEventAgain()
    {
        // Arrange
        await using var provider = Build();
        var message = await AddAsync(provider, AMessage());
        var meters = provider.GetRequiredService<IMeterFactory>();
        using var duration = new MetricCollector<double>(meters, MsgHatchTelemetry.MeterName, "msghatch.process.duration");
        using var received = new MetricCollector<long>(meters, MsgHatchTelemetry.MeterName, "msghatch.messages.received");

        // Act
        await provider.GetRequiredService<IInboxProcessor>().ProcessPendingAsync(10, Ct);

        // Assert
        Assert.Equal((1, 0), (duration.GetMeasurementSnapshot().Count, received.GetMeasurementSnapshot().Count));
        _ = _router.Received(1).RouteAsync(Arg.Is<ReceivedMessage<TestEvent>>(m => m.Delivery.Id == message.Delivery.Id), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ProcessPendingAsync_BatchSizeZero_ReturnsValidationFailed()
    {
        // Arrange
        await using var provider = Build();

        // Act
        var summary = await provider.GetRequiredService<IInboxProcessor>().ProcessPendingAsync(0, Ct);

        // Assert
        Assert.Equal(Errors.ValidationFailed, summary.Error?.Type);
    }

    [Fact]
    public async Task ProcessPendingAsync_ClaimError_ReturnsTheError()
    {
        // Arrange
        var error = new Error(Errors.Unavailable);
        var store = Substitute.For<IInboxDispatchStore>();
        store.ClaimDueAsync(default, default, default, Ct).ReturnsForAnyArgs(ValueTask.FromResult<ErrorOr<ClaimResult<ReceivedMessage>>>(error));
        await using var provider = Build(more: b => b.UseInboxDispatchStore(_ => store));

        // Act
        var summary = await provider.GetRequiredService<IInboxProcessor>().ProcessPendingAsync(10, Ct);

        // Assert
        Assert.Same(error, summary.Error);
        _ = store.Received(1).ClaimDueAsync(10, _time.UtcNow, TimeSpan.FromSeconds(60), Ct);
    }

    [Fact]
    public async Task RunAsync_SecondCallWhileTheFirstRuns_ThrowsInvalidOperationException_D385()
    {
        // Arrange
        await using var provider = Build();
        var dispatcher = provider.GetRequiredService<IInboxProcessor>();
        await using var running = new RunningLoop(dispatcher.RunAsync);
        using var hang = new CancellationTokenSource(TestHost.HangGuard, TimeProvider.System);
        using var guarded = CancellationTokenSource.CreateLinkedTokenSource(Ct, hang.Token);

        // Act
        var exception = await Record.ExceptionAsync(() => dispatcher.RunAsync(guarded.Token).AsTask());

        // Assert
        Assert.IsType<InvalidOperationException>(exception);
    }

    [Fact]
    public async Task RunAsync_CallAfterTheFirstStopped_RunsUntilItsTokenIsCancelled_D385()
    {
        // Arrange
        await using var provider = Build();
        var dispatcher = provider.GetRequiredService<IInboxProcessor>();
        await new RunningLoop(dispatcher.RunAsync).StopAsync();

        // Act
        var exception = await Record.ExceptionAsync(async () => await new RunningLoop(dispatcher.RunAsync).StopAsync());

        // Assert
        Assert.Null(exception);
    }

    [Fact]
    public async Task RunAsync_NoPollingAndAFailWithANextTryTime_ClaimsAgainAtThatTimeWithNoSignal()
    {
        // Arrange
        RouterGives(new Error(Errors.RateLimited));
        var message = AMessage();
        var claims = Channel.CreateUnbounded<DateTime>();
        var store = Substitute.For<IInboxDispatchStore>();
        store.ClaimDueAsync(default, default, default, Ct).ReturnsForAnyArgs(
            call => Claimed(claims, call.ArgAt<DateTime>(1), message),
            call => Claimed(claims, call.ArgAt<DateTime>(1)));
        await using var provider = Build(more: b => b.UseInboxDispatchStore(_ => store).ConfigureInboxDispatch(static o => o.EnablePolling = false));
        await using var running = new RunningLoop(provider.GetRequiredService<IInboxProcessor>().RunAsync);
        await claims.Reader.ReadAsync(Ct);
        var wait = await _time.NextWaitAsync();
        var nextTryAtUtc = (DateTime)store.ReceivedCalls().Single(static c => c.GetMethodInfo().Name == nameof(IInboxDispatchStore.FailAsync)).GetArguments()[3]!;

        // Act
        _time.Advance(wait);

        // Assert
        Assert.Equal(nextTryAtUtc, await claims.Reader.ReadAsync(Ct).AsTask().WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct));
        _ = store.Received(1).ClaimDueAsync(16, TestHost.Start.UtcDateTime, TimeSpan.FromSeconds(60), Arg.Any<CancellationToken>());
        _ = store.Received(1).ClaimDueAsync(16, nextTryAtUtc, TimeSpan.FromSeconds(60), Arg.Any<CancellationToken>());
        _ = store.Received(1).FailAsync(message, "RateLimited", TestHost.Start.UtcDateTime, nextTryAtUtc, Arg.Any<CancellationToken>());
        _ = store.DidNotReceiveWithAnyArgs().CompleteAsync(default!, default, Ct);
        _ = _router.Received(1).RouteAsync(Arg.Is<ReceivedMessage<TestEvent>>(m => m.Delivery.Id == message.Delivery.Id), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RunAsync_SignalThatDoesNotWorkAndAFailWithANextTryTimeDuringTheFallbackWait_ClaimsAgainAtThatTime()
    {
        // Arrange
        var fallbackWaitStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _router.RouteAsync(default!, Ct).ReturnsForAnyArgs(call => RateLimitedAfterAsync(fallbackWaitStarted.Task, call.ArgAt<CancellationToken>(1)));
        var signal = Substitute.For<IDispatchSignal>();
        signal.WaitAsync(default, Ct).ReturnsForAnyArgs(ValueTask.FromResult<Error?>(new Error(Errors.Unavailable)));
        var message = AMessage();
        var claims = Channel.CreateUnbounded<DateTime>();
        var store = Substitute.For<IInboxDispatchStore>();
        store.ClaimDueAsync(default, default, default, Ct).ReturnsForAnyArgs(
            call => ClaimedWithNextDue(claims, call.ArgAt<DateTime>(1), call.ArgAt<DateTime>(1).AddSeconds(60), message),
            call => Claimed(claims, call.ArgAt<DateTime>(1)));
        await using var provider = Build(more: b => b.UseInboxDispatchStore(_ => store).UseDispatchSignal(_ => signal)
            .ConfigureInboxDispatch(static o => (o.EnablePolling, o.MaxDegreeOfParallelism) = (false, 1)));
        await using var running = new RunningLoop(provider.GetRequiredService<IInboxProcessor>().RunAsync);
        await claims.Reader.ReadAsync(Ct);
        TimeSpan[] fallbackWait = [await _time.NextWaitAsync(), await _time.NextWaitAsync()];
        fallbackWaitStarted.SetResult();
        var waitForTheGivenTime = await _time.NextWaitAsync();
        var nextTryAtUtc = (DateTime)store.ReceivedCalls().Single(static c => c.GetMethodInfo().Name == nameof(IInboxDispatchStore.FailAsync)).GetArguments()[3]!;

        // Act
        _time.Advance(waitForTheGivenTime);

        // Assert
        Assert.Equal([TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(60)], fallbackWait);
        Assert.Equal(
            (nextTryAtUtc - TestHost.Start.UtcDateTime, nextTryAtUtc),
            (waitForTheGivenTime, await claims.Reader.ReadAsync(Ct).AsTask().WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct)));
        _ = store.Received(1).ClaimDueAsync(16, TestHost.Start.UtcDateTime, TimeSpan.FromSeconds(60), Arg.Any<CancellationToken>());
        _ = store.Received(1).ClaimDueAsync(16, nextTryAtUtc, TimeSpan.FromSeconds(60), Arg.Any<CancellationToken>());
        _ = store.Received(1).FailAsync(message, "RateLimited", TestHost.Start.UtcDateTime, nextTryAtUtc, Arg.Any<CancellationToken>());
        _ = _router.Received(1).RouteAsync(Arg.Is<ReceivedMessage<TestEvent>>(m => m.Delivery.Id == message.Delivery.Id), Arg.Any<CancellationToken>());
        _ = signal.Received().WaitAsync(DispatchTopic.Inbox, Arg.Any<CancellationToken>());
        _ = signal.DidNotReceive().WaitAsync(Arg.Is<DispatchTopic>(t => t != DispatchTopic.Inbox), Arg.Any<CancellationToken>());
    }

    private static IInboxDispatchStore AStoreThatClaims(ReceivedMessage message)
    {
        var store = Substitute.For<IInboxDispatchStore>();
        store.ClaimDueAsync(default, default, default, Ct).ReturnsForAnyArgs(
            ValueTask.FromResult(ErrorOr<ClaimResult<ReceivedMessage>>.ForValue(new ClaimResult<ReceivedMessage>([message], null))));
        return store;
    }

    private static ValueTask<ErrorOr<ClaimResult<ReceivedMessage>>> Claimed(Channel<DateTime> claims, DateTime nowUtc, params ReceivedMessage[] messages) =>
        ClaimedWithNextDue(claims, nowUtc, nextDueAtUtc: null, messages);

    private static ValueTask<ErrorOr<ClaimResult<ReceivedMessage>>> ClaimedWithNextDue(
        Channel<DateTime> claims, DateTime nowUtc, DateTime? nextDueAtUtc, params ReceivedMessage[] messages)
    {
        claims.Writer.TryWrite(nowUtc);
        return ValueTask.FromResult(ErrorOr<ClaimResult<ReceivedMessage>>.ForValue(new ClaimResult<ReceivedMessage>(messages, nextDueAtUtc)));
    }

    private static async ValueTask<ErrorOr<IReadOnlyList<MessageRoute>>> RateLimitedAfterAsync(Task release, CancellationToken ct)
    {
        await release.WaitAsync(ct);
        return new Error(Errors.RateLimited);
    }

    private ReceivedMessage<TestEvent> RoutedMessage() =>
        (ReceivedMessage<TestEvent>)_router.ReceivedCalls().Single(static c => c.GetMethodInfo().Name == nameof(IMessageRouter<TestEvent>.RouteAsync)).GetArguments()[0]!;

    private void RouterGives(Error error) =>
        _router.RouteAsync(default!, Ct).ReturnsForAnyArgs(ValueTask.FromResult<ErrorOr<IReadOnlyList<MessageRoute>>>(error));

    private static ReceivedMessage<TestEvent> AMessage(TenantKey key = default, string text = "text", Guid? id = null, int maxTryCount = 8) =>
        TestMessages.AReceivedMessage(new TestEvent(text), key.Tenant, delivery: TestMessages.ADeliveryState(id) with { MaxTryCount = maxTryCount });

    private static async Task<ReceivedMessage<TestEvent>> AddAsync(IServiceProvider provider, ReceivedMessage<TestEvent> message)
    {
        await provider.GetRequiredService<InMemoryInboxStore>().For(TenantKey.For(message.Tenant)).AddAsync(message, Ct);
        return message;
    }

    private static ReceivedMessage Stored(IServiceProvider provider, ReceivedMessage message) =>
        provider.GetRequiredService<InMemoryInboxStore>().GetMessages().Single(m => m.Tenant == message.Tenant && m.Delivery.Id == message.Delivery.Id);

    private ServiceProvider Build(Action<MsgHatchBuilder>? more = null)
    {
        var services = TestHost.CreateServices(_time);
        var builder = services.AddMsgHatch(static o => o.EnableLogging = false)
            .AddTestChannel()
            .UseInMemoryStores()
            .AddMessage("TestEvent", 2, TestJsonContext.Default.TestEvent, m => m
                .WithRouter((_, key) =>
                {
                    _routerKeys.Enqueue(key);
                    return _router;
                })
                .WithUpgrade(1, TestJsonContext.Default.TestEventV1, static v1 => new TestEvent($"{v1.Value} upgraded"))
                .AsChannel<TestEnvelope, TestEnvelopeComposer>(TestChannel.Id, "TestEnvelope", 1, TestJsonContext.Default.TestEnvelope));
        more?.Invoke(builder);
        return services.Build();
    }

    /// <summary>A setup whose version 1 has the CLR type of version 2, for a change of meaning with no change of shape (D25).</summary>
    private ServiceProvider BuildWithAnUpgradeOfTheCurrentType()
    {
        var services = TestHost.CreateServices(_time);
        services.AddMsgHatch(static o => o.EnableLogging = false)
            .AddTestChannel()
            .UseInMemoryStores()
            .AddMessage("TestEvent", 2, TestJsonContext.Default.TestEvent, m => m
                .WithRouter((_, _) => _router)
                .WithUpgrade(1, TestJsonContext.Default.TestEvent, static old => new TestEvent($"{old.Text} fixed"))
                .AsChannel<TestEnvelope, TestEnvelopeComposer>(TestChannel.Id, "TestEnvelope", 1, TestJsonContext.Default.TestEnvelope));
        return services.Build();
    }
}
