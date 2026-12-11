using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Routing;
using MsgHatch.Tests.Unit.TestTypes;

namespace MsgHatch.Channels.SignalR.Tests.Unit.TestTypes;

/// <summary>The router of the registration tests: the user <c>u1</c> and the company <c>c1</c> on the SignalR channel.</summary>
public sealed class SignalRRoutesRouter : IMessageRouter<TestEvent>
{
    public ValueTask<FailureOr<IReadOnlyList<MessageRoute>>> RouteAsync(ReceivedMessage<TestEvent> message, CancellationToken ct) =>
        ValueTask.FromResult(FailureOr<IReadOnlyList<MessageRoute>>.ForValue([SignalRRoutes.AUserRoute(), SignalRRoutes.ACompanyRoute()]));
}
