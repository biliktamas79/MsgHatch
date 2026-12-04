using Microsoft.Extensions.Options;

namespace MsgHatch.Channels.Email.Smtp;

/// <summary>The source-generated validator of <see cref="SmtpOptions"/> (D64).</summary>
[OptionsValidator]
internal sealed partial class SmtpOptionsValidator : IValidateOptions<SmtpOptions>;
