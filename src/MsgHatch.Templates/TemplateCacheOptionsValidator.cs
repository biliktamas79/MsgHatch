using Microsoft.Extensions.Options;

namespace MsgHatch.Templates;

/// <summary>The source-generated validator of <see cref="TemplateCacheOptions"/> (D64, D500).</summary>
[OptionsValidator]
internal sealed partial class TemplateCacheOptionsValidator : IValidateOptions<TemplateCacheOptions>;
