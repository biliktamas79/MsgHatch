namespace MsgHatch.Domain.Attachments;

/// <summary>The numbers of the files that a purge of the attachment store deleted (D608, D616).</summary>
/// <param name="Days">The number of deleted day folders.</param>
/// <param name="StaticVersions">The number of deleted versions of the static files.</param>
public readonly record struct DeletedAttachments(int Days, int StaticVersions);
