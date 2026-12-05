using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Inbox;
using MsgHatch.Domain.Outbox;
using MsgHatch.Domain.Routing;
using MsgHatch.Domain.Telemetry;
using MsgHatch.Domain.Tests.Unit.TestTypes;
using NSubstitute;

namespace MsgHatch.Domain.Tests.Unit.Dispatch;

/// <summary>The <c>process</c> span of the inbox processor in the link mode (D132) and in the parent mode (D452).</summary>
public sealed partial class InboxProcessorUnitTests
{
    private const string _messageTraceParent = "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01";
    private const string _messageTraceId = "4bf92f3577b34da6a3ce929d0e0e4736";
    private const string _messageSpanId = "00f067aa0ba902b7";

    private static readonly Action<MsgHatchBuilder> _parentMode = static b => b.ConfigureTelemetry(static o => o.InboxTrace = InboxTraceMode.Parent);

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
            ("process TestEvent", ActivityKind.Consumer, default(ActivitySpanId), false, _messageTraceId, (object?)"t1"),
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

    [Theory]
    [InlineData(InboxTraceMode.Link)]
    [InlineData(InboxTraceMode.Parent)]
    public async Task ProcessPendingAsync_NoListenerInsideAnActivity_GivesEachOutgoingMessageTheStoredContextOfTheReceivedMessage_D455(InboxTraceMode mode)
    {
        // Arrange
        await using var provider = Build(b => b.ConfigureTelemetry(o => o.InboxTrace = mode));
        await AddAsync(provider, AMessage() with { TraceParent = _messageTraceParent });
        using var ambient = new Activity("timer of the host").Start();

        // Act
        await provider.GetRequiredService<IInboxProcessor>().ProcessPendingAsync(10, Ct);

        // Assert
        Assert.Equal(_messageTraceParent, Assert.Single(provider.GetRequiredService<InMemoryOutboxStore>().GetMessages()).TraceParent);
    }

    [Fact]
    public async Task ProcessPendingAsync_ParentModeAndTheFirstTry_GivesAProcessSpanThatIsAChildOfTheStoredContextWithALinkToIt_D452()
    {
        // Arrange
        await using var provider = Build(_parentMode);
        var message = await AddAsync(provider, AMessage(_t1) with { TraceParent = _messageTraceParent });
        var spans = new ConcurrentQueue<Activity>();
        using var listener = SequentialTelemetry.ListenTo([MsgHatchTelemetry.SourceName], spans);

        // Act
        await provider.GetRequiredService<IInboxProcessor>().ProcessPendingAsync(10, Ct);

        // Assert
        var span = Assert.Single(spans, s => Equals(s.GetTagItem("messaging.message.id"), message.Delivery.Id.ToString()));
        var link = Assert.Single(span.Links);
        Assert.Equal(
            ("process TestEvent", _messageTraceId, _messageSpanId, true, _messageTraceId, _messageSpanId, (object?)"t1"),
            (span.DisplayName, span.TraceId.ToString(), span.ParentSpanId.ToString(), span.HasRemoteParent, link.Context.TraceId.ToString(),
                link.Context.SpanId.ToString(), span.GetTagItem("msghatch.tenant")));
        _ = _router.Received(1).RouteAsync(Arg.Is<ReceivedMessage<TestEvent>>(m => m.Delivery.Id == message.Delivery.Id), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ProcessPendingAsync_ParentModeInsideAnActivity_LinksTheProcessSpanToTheStoredContextAndToTheActivity_D452()
    {
        // Arrange
        await using var provider = Build(_parentMode);
        var message = await AddAsync(provider, AMessage() with { TraceParent = _messageTraceParent });
        var spans = new ConcurrentQueue<Activity>();
        using var listener = SequentialTelemetry.ListenTo([MsgHatchTelemetry.SourceName, SequentialTelemetry.TestSource.Name], spans);
        using var ambient = SequentialTelemetry.TestSource.StartActivity("timer of the host")!;

        // Act
        await provider.GetRequiredService<IInboxProcessor>().ProcessPendingAsync(10, Ct);

        // Assert
        var span = Assert.Single(spans, s => Equals(s.GetTagItem("messaging.message.id"), message.Delivery.Id.ToString()));
        Assert.Equal(
            [(_messageTraceId, _messageSpanId), (ambient.TraceId.ToString(), ambient.SpanId.ToString())],
            span.Links.Select(static l => (l.Context.TraceId.ToString(), l.Context.SpanId.ToString())));
        Assert.Equal((_messageTraceId, _messageSpanId), (span.TraceId.ToString(), span.ParentSpanId.ToString()));
    }

    [Fact]
    public async Task ProcessPendingAsync_ParentModeAndASecondTry_GivesAProcessSpanInANewTraceWithALinkToTheStoredContext_D452()
    {
        // Arrange
        await using var provider = Build(_parentMode);
        var first = AMessage() with { TraceParent = _messageTraceParent };
        var message = await AddAsync(provider, first with { Delivery = first.Delivery with { TryCount = 1 } }); // a retry
        var spans = new ConcurrentQueue<Activity>();
        using var listener = SequentialTelemetry.ListenTo([MsgHatchTelemetry.SourceName], spans);

        // Act
        await provider.GetRequiredService<IInboxProcessor>().ProcessPendingAsync(10, Ct);

        // Assert
        var span = Assert.Single(spans, s => Equals(s.GetTagItem("messaging.message.id"), message.Delivery.Id.ToString()));
        var link = Assert.Single(span.Links);
        Assert.Equal(
            (default(ActivitySpanId), false, false, _messageTraceId, _messageSpanId),
            (span.ParentSpanId, span.HasRemoteParent, span.TraceId.ToString() == _messageTraceId, link.Context.TraceId.ToString(), link.Context.SpanId.ToString()));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not a trace parent")]
    [InlineData("00-4BF92F3577B34DA6A3CE929D0E0E4736-00F067AA0BA902B7-01")] // upper case
    public async Task ProcessPendingAsync_ParentModeAndAStoredTextThatDoesNotParse_GivesAProcessSpanInANewTraceWithNoLink_D452(string? traceParent)
    {
        // Arrange
        await using var provider = Build(_parentMode);
        var message = await AddAsync(provider, AMessage() with { TraceParent = traceParent });
        var spans = new ConcurrentQueue<Activity>();
        using var listener = SequentialTelemetry.ListenTo([MsgHatchTelemetry.SourceName], spans);

        // Act
        await provider.GetRequiredService<IInboxProcessor>().ProcessPendingAsync(10, Ct);

        // Assert
        var span = Assert.Single(spans, s => Equals(s.GetTagItem("messaging.message.id"), message.Delivery.Id.ToString()));
        Assert.Equal((default(ActivitySpanId), false, 0), (span.ParentSpanId, span.HasRemoteParent, span.Links.Count()));
    }

    [Fact]
    public async Task ProcessPendingAsync_ParentModeAndAStoredContextThatIsNotSampled_RecordsNoSpanAndGivesTheOutgoingMessagesItsIdWithTheFlag00_D452()
    {
        // Arrange
        const string notSampled = "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-00";
        await using var provider = Build(_parentMode);
        await AddAsync(provider, AMessage() with { TraceParent = notSampled });
        var spans = new ConcurrentQueue<Activity>();
        using var listener = SequentialTelemetry.ListenTo([MsgHatchTelemetry.SourceName], spans, SequentialTelemetry.SampleAsTheParent);

        // Act
        await provider.GetRequiredService<IInboxProcessor>().ProcessPendingAsync(10, Ct);

        // Assert
        var span = Assert.Single(spans, static s => s.DisplayName == "process TestEvent");
        Assert.Equal(
            (false, $"00-{_messageTraceId}-{span.SpanId}-00"),
            (span.Recorded, Assert.Single(provider.GetRequiredService<InMemoryOutboxStore>().GetMessages()).TraceParent));
    }
}
