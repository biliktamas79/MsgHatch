using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;

namespace MsgHatch.Channels.Broker.Tests.Unit.TestTypes;

/// <summary>A broker client that the DI container creates, for the setup method with a client type.</summary>
public sealed class FixedReceiptBrokerClient : IBrokerClient
{
    public static readonly PublishReceipt Receipt = new("fixed-1");

    public ValueTask<FailureOr<PublishReceipt>> PublishAsync(BrokerPublish publish, CancellationToken ct) =>
        ValueTask.FromResult<FailureOr<PublishReceipt>>(Receipt);

    public ValueTask<Failure?> CheckHealthAsync(CancellationToken ct) => ValueTask.FromResult<Failure?>(null);
}
