using Microsoft.Extensions.Options;

namespace MsgHatch.Channels.Email.AmazonSes;

/// <summary>The source-generated validator of <see cref="AmazonSesOptions"/> (D64).</summary>
[OptionsValidator]
internal sealed partial class AmazonSesOptionsValidator : IValidateOptions<AmazonSesOptions>;
