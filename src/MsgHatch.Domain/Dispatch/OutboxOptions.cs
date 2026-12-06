namespace MsgHatch.Domain.Dispatch;

/// <summary>
/// The settings of the dispatch loops of the outbox dispatcher (section 4.9), with the name <c>Outbox</c> in the section
/// <c>{root}:Dispatch:Outbox</c>. Each channel loop has the same settings.
/// </summary>
public sealed class OutboxOptions : DispatchOptions;
