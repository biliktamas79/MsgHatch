using MsgHatch.Domain.Dispatch;

namespace MsgHatch.Domain.Tests.Unit.Dispatch;

public sealed class OutboxOptionsValidatorUnitTests() : DispatchOptionsValidatorTestsBase<OutboxOptions>("Outbox");
