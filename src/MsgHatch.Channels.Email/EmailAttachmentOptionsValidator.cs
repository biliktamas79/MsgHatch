using Microsoft.Extensions.Options;

namespace MsgHatch.Channels.Email;

/// <summary>The source-generated validator of <see cref="EmailAttachmentOptions"/> (D64).</summary>
[OptionsValidator]
internal sealed partial class EmailAttachmentOptionsValidator : IValidateOptions<EmailAttachmentOptions>;
