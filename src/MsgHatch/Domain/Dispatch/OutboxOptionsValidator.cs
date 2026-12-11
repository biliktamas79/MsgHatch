using Microsoft.Extensions.Options;

namespace MsgHatch.Domain.Dispatch;

/// <summary>The source-generated validator of <see cref="OutboxOptions"/>, also with the rules of <see cref="DispatchOptions"/> (D64, D492).</summary>
[OptionsValidator]
internal sealed partial class OutboxOptionsValidator : IValidateOptions<OutboxOptions>;
