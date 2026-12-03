using Microsoft.Extensions.Options;

namespace MsgHatch.Domain.Traffic;

/// <summary>The source-generated validator of <see cref="TrafficOptions"/> (D64).</summary>
[OptionsValidator]
internal sealed partial class TrafficOptionsValidator : IValidateOptions<TrafficOptions>;
