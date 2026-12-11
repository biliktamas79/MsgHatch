using System.ComponentModel.DataAnnotations;

namespace MsgHatch.Domain.Telemetry;

/// <summary>The settings of the traces of MsgHatch (D453).</summary>
public sealed class TelemetryOptions
{
    /// <summary>
    /// The key of the section under the root of <c>AddMsgHatch</c> (D329). The section is <c>{root}:Telemetry</c>, by
    /// default <c>MsgHatch:Telemetry</c>.
    /// </summary>
    public const string SectionKey = "Telemetry";

    /// <summary>
    /// The trace of the <c>process</c> span of the inbox processor (D452): <see cref="InboxTraceMode.Link"/>, the default,
    /// starts a new trace with a link to the stored trace context. <see cref="InboxTraceMode.Parent"/> makes the span of
    /// the first try a child of the stored trace context.
    /// </summary>
    [EnumDataType(typeof(InboxTraceMode))]
    public InboxTraceMode InboxTrace { get; set; } = InboxTraceMode.Link;
}
