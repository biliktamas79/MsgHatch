using Microsoft.Extensions.Options;

namespace MsgHatch.Domain.Telemetry;

/// <summary>The source-generated validator of <see cref="TelemetryOptions"/> (D64).</summary>
[OptionsValidator]
internal sealed partial class TelemetryOptionsValidator : IValidateOptions<TelemetryOptions>;
