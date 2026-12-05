using Microsoft.Extensions.Options;

namespace MsgHatch.Inbound.MassTransit;

/// <summary>The source-generated validator of <see cref="MassTransitInboundOptions"/> (D64).</summary>
[OptionsValidator]
internal sealed partial class MassTransitInboundOptionsValidator : IValidateOptions<MassTransitInboundOptions>;
