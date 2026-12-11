using MsgHatch.Domain.Dispatch;

namespace MsgHatch.Tests.Unit.Dispatch;

public sealed class OutboxOptionsValidatorUnitTests() : DispatchOptionsValidatorTestsBase<OutboxOptions>("Outbox");
