using MsgHatch.Domain.Identity;

namespace MsgHatch.Domain.Attachments;

/// <summary>
/// The source of a static file of the template stores, whose versions the attachment store keeps (D615): the store that
/// gave the file, and the company, the language, and the name of the lookup that found it.
/// </summary>
/// <param name="Tenant">The tenant of the template store that gave the file, or null for the shared template store.</param>
/// <param name="Company">The company of the folder that gave the file, or null for the folder with no company.</param>
/// <param name="Language">The language of the file, for example <c>hu-HU</c>.</param>
/// <param name="Name">The name of the file, for example <c>terms.pdf</c>, with the rule of the names of the static files.</param>
public sealed record AttachmentSource(TenantId? Tenant, string? Company, string Language, string Name);
