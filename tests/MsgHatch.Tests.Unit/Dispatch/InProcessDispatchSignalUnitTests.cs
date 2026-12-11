using MsgHatch.Domain.Dispatch;
using MsgHatch.Tests.Unit.Contracts;

namespace MsgHatch.Tests.Unit.Dispatch;

public sealed class InProcessDispatchSignalUnitTests() : DispatchSignalTestsBase<InProcessDispatchSignal>(new InProcessDispatchSignal());
