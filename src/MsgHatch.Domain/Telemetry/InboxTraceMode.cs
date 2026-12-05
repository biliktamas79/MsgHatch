namespace MsgHatch.Domain.Telemetry;

/// <summary>
/// The trace of the <c>process</c> span of the inbox processor (D452, D453). A new member comes only at the end
/// (section 4.13).
/// </summary>
public enum InboxTraceMode
{
    /// <summary>
    /// The span starts a new trace, with a link to the stored trace context of the received message (D132). The
    /// default, as the messaging semantic conventions recommend.
    /// </summary>
    Link,

    /// <summary>
    /// On the first try of a received message, the span is a child of the stored trace context, with a link to it and a
    /// link to the ambient span of the loop. So a backend that builds a trace only from the parent ids shows the request
    /// and the inbox stage in one trace. The sampling decision of the caller also applies to the span. A retry starts a
    /// new trace with a link, as <see cref="Link"/> does.
    /// </summary>
    Parent,
}
