using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Pipeline;
using MsgHatch.Domain.Routing;

namespace MsgHatch.Tests.Unit.TestTypes;

/// <summary>A payload loader of <see cref="TestPayload"/>: one payload for each route.</summary>
public sealed class TestPayloadLoader : IPayloadLoader<TestEvent, TestPayload>
{
    public ValueTask<FailureOr<IReadOnlyList<TestPayload>>> LoadAsync(
        ReceivedMessage<TestEvent> message, ReadOnlyMemory<MessageRoute> routes, CancellationToken ct) =>
        ValueTask.FromResult(FailureOr<IReadOnlyList<TestPayload>>.ForValue([.. routes.ToArray().Select(route => new TestPayload(route.Target.Id))]));
}
