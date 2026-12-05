using System.Collections.Concurrent;
using System.Diagnostics;
using MassTransit;
using MsgHatch.Domain.Tests.Unit.TestTypes;
using MsgHatch.Inbound.MassTransit.Tests.Unit.TestTypes;

namespace MsgHatch.Inbound.MassTransit.Tests.Unit;

/// <summary>
/// The trace of a consumed event (D421): the adapter has no span of its own, and the <c>process</c> span of MsgHatch is a
/// child of the consume span of MassTransit only when the host listens to the source <c>MassTransit</c>.
/// </summary>
[Collection(SequentialTelemetry.Name)]
public sealed class MsgHatchConsumerTelemetryUnitTests
{
    private const string _producerSource = "MsgHatch.Domain.Tests.Unit.Telemetry";

    public static TheoryData<string, string[], bool> ListenerRows => new()
    {
        { "MassTransit and MsgHatch", ["MassTransit", "MsgHatch", _producerSource], true },
        { "only MsgHatch", ["MsgHatch", _producerSource], false },
    };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [MemberData(nameof(ListenerRows))]
    public async Task MsgHatchConsumer_ListenedSources_GiveTheProcessSpanTheTraceOfTheProducerOnlyWithMassTransit(
        string row, string[] sources, bool expectedSameTrace)
    {
        // Arrange
        var spans = new ConcurrentQueue<Activity>();
        using var listener = SequentialTelemetry.ListenTo(sources, spans);
        await using var provider = InboundTestHost.PipelineHost(MassTransitInboundMode.Process);
        var consumes = await provider.StartedWithWatch();
        var messageId = NewId.NextGuid();
        using var producer = SequentialTelemetry.TestSource.StartActivity("producer")!;

        // Act
        await provider.Harness().Bus.Publish(new OrderPlaced(), c => c.MessageId = messageId, Ct);
        var exception = await consumes.NextEndAsync(Ct);

        // Assert
        Assert.Null(exception);
        var process = Assert.Single(spans, s => s.Source.Name == "MsgHatch" && Equals(s.GetTagItem("messaging.message.id"), messageId.ToString()));
        Assert.Equal((row, "process OrderPlaced", expectedSameTrace), (row, process.OperationName, process.TraceId == producer.TraceId));
    }
}
