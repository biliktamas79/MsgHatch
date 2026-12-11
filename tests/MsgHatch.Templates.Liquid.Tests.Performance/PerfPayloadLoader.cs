using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Pipeline;
using MsgHatch.Domain.Routing;

namespace MsgHatch.Templates.Liquid.Tests.Performance;

/// <summary>Gives one payload that it made before the measurement, so the loader allocates nothing.</summary>
public sealed class PerfPayloadLoader : IPayloadLoader<string, PerfPayload>
{
    private static readonly ValueTask<FailureOr<IReadOnlyList<PerfPayload>>> _payloads =
        ValueTask.FromResult(FailureOr<IReadOnlyList<PerfPayload>>.ForValue([new PerfPayload("Ádám & <Éva>", 3, 129.90m)]));

    public ValueTask<FailureOr<IReadOnlyList<PerfPayload>>> LoadAsync(
        ReceivedMessage<string> message, ReadOnlyMemory<MessageRoute> routes, CancellationToken ct) => _payloads;
}
