using System.ComponentModel.DataAnnotations;

namespace MsgHatch.Inbound.MassTransit;

/// <summary>The settings of the inbound MassTransit adapter (D418).</summary>
public sealed class MassTransitInboundOptions
{
    /// <summary>
    /// The key of the section under the root of <c>AddMsgHatch</c> (D329): <c>{root}:MassTransitInbound</c>, by default
    /// <c>MsgHatch:MassTransitInbound</c>.
    /// </summary>
    public const string SectionKey = "MassTransitInbound";

    /// <summary>
    /// What the adapter does with each consumed event of each message type: <see cref="MassTransitInboundMode.Process"/>,
    /// the default, or <see cref="MassTransitInboundMode.Accept"/>.
    /// </summary>
    [EnumDataType(typeof(MassTransitInboundMode))]
    public MassTransitInboundMode Mode { get; set; } = MassTransitInboundMode.Process;
}
