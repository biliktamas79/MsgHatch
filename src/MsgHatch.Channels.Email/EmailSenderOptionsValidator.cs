using Microsoft.Extensions.Options;

namespace MsgHatch.Channels.Email;

/// <summary>The source-generated validator of <see cref="EmailSenderOptions"/> (D64).</summary>
[OptionsValidator]
public sealed partial class EmailSenderOptionsValidator : IValidateOptions<EmailSenderOptions>;
