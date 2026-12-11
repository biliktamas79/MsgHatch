namespace MsgHatch.Domain.Dispatch;

/// <summary>
/// The counts of one batch of a dispatcher. A claimed message whose lease ends within
/// <see cref="DispatchOptions.LeaseSafetyMargin"/> before its start gets no send and no pipeline run: the batch releases
/// it, and it counts only in <see cref="Claimed"/> (D512).
/// </summary>
/// <param name="Claimed">The number of claimed messages.</param>
/// <param name="Succeeded">The number of messages that are done.</param>
/// <param name="Retried">The number of messages that wait for a next try.</param>
/// <param name="Failed">The number of messages that failed permanently.</param>
public readonly record struct DispatchSummary(int Claimed, int Succeeded, int Retried, int Failed);
