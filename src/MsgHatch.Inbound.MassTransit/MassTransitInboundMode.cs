namespace MsgHatch.Inbound.MassTransit;

/// <summary>What the inbound MassTransit adapter does with each consumed event (D418).</summary>
public enum MassTransitInboundMode
{
    /// <summary>
    /// The adapter routes the event at once with <c>INotificationService.ProcessAsync</c>, and MassTransit keeps the
    /// message until the call returns.
    /// </summary>
    Process,

    /// <summary>
    /// The adapter adds the event to the inbox with <c>INotificationService.AcceptAsync</c>, and the inbox processor routes
    /// it later, with the retries and the history of the delivery management.
    /// </summary>
    Accept,
}
