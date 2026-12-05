using System.Diagnostics;

namespace MsgHatch.Domain.Telemetry;

/// <summary>
/// The W3C trace context of a message (D132): the id of a span, the link of a later span to it, and in the parent mode of
/// the inbox (D452) a child of it. A stored text is the context of another process, so it parses with
/// <c>isRemote: true</c>, and the sampler of the host treats it as a remote parent.
/// </summary>
// ponytail: traceparent only, add the tracestate if a vendor needs it
internal static class TraceParents
{
    public static string? Of(Activity? activity) => activity is { IdFormat: ActivityIdFormat.W3C } ? activity.Id : null;

    public static string? Current() => Of(Activity.Current);

    public static ActivityLink[]? LinksTo(string? traceParent) =>
        TryParse(traceParent, out var context) ? [new ActivityLink(context)] : null;

    /// <summary>
    /// Starts the span <c>{operation} {destination}</c> in a new trace, with a link to the trace context of a message
    /// (D132). It builds the name only for a listener, so a span with no listener allocates nothing (section 4.11).
    /// </summary>
    public static Activity? StartInANewTrace(string operation, string destination, ActivityKind kind, string? linkedTraceParent)
    {
        if (!TelemetryNames.Source.HasListeners())
        {
            return null;
        }

        Activity.Current = null;
        return TelemetryNames.Source.StartActivity($"{operation} {destination}", kind, parentContext: default, tags: null, links: LinksTo(linkedTraceParent));
    }

    /// <summary>
    /// Starts the span <c>{operation} {destination}</c> as a child of the trace context of a message (D452). Its links are
    /// that context and, when the ambient span has the W3C id format, the ambient span, because the messaging conventions
    /// say: "it SHOULD add the ambient context as a link". A text that does not parse starts the span as
    /// <see cref="StartInANewTrace"/> does.
    /// </summary>
    public static Activity? StartAsAChild(string operation, string destination, ActivityKind kind, string? traceParent)
    {
        if (!TelemetryNames.Source.HasListeners())
        {
            return null;
        }

        return TryParse(traceParent, out var parent)
            ? TelemetryNames.Source.StartActivity($"{operation} {destination}", kind, parent, tags: null, links: LinksOfAChildOf(parent))
            : StartInANewTrace(operation, destination, kind, traceParent);
    }

    private static ActivityLink[] LinksOfAChildOf(ActivityContext parent) =>
        Activity.Current is { IdFormat: ActivityIdFormat.W3C } ambient ? [new(parent), new(ambient.Context)] : [new(parent)];

    private static bool TryParse(string? traceParent, out ActivityContext context) =>
        ActivityContext.TryParse(traceParent, traceState: null, isRemote: true, out context);
}
