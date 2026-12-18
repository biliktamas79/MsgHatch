using MsgHatch.Domain.Failures;

namespace MsgHatch.Templates.Management;

/// <summary>
/// The changes of the template administration (D222, D231, section 4.22). It is a tenant service (D126): the commands of
/// <c>TenantKey.None</c> use the shared template store, and the commands of a tenant use only the template store of that
/// tenant. They validate each request, and check a text with the engines of the message type before a save (D219, D220).
/// A caller must not await one returned <see cref="ValueTask{TResult}"/> two times.
/// </summary>
public interface ITemplateCommands
{
    /// <summary>Checks the text of one template with the engines of its message type, and then saves it.</summary>
    /// <param name="lookup">The message type, the language, the template scope, the part, and its kind.</param>
    /// <param name="text">The text.</param>
    /// <param name="expectedVersion">The version that the caller read, or 0 for a new template.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>
    /// The entry with the new version, <see cref="FailureTypes.ValidationFailed"/>, <see cref="FailureTypes.NotFound"/>,
    /// <see cref="FailureTypes.TemplateInvalid"/>, <see cref="FailureTypes.Conflict"/>, or the error of the store.
    /// </returns>
    ValueTask<FailureOr<TemplateEntry>> SaveTemplateAsync(TemplateLookup lookup, string text, long expectedVersion, CancellationToken ct);

    /// <summary>Deletes one template. A missing template is not an error.</summary>
    /// <param name="lookup">The message type, the language, the template scope, the part, and its kind.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>Null, <see cref="FailureTypes.ValidationFailed"/>, <see cref="FailureTypes.NotFound"/> for no store, or the error of the store.</returns>
    ValueTask<Failure?> DeleteTemplateAsync(TemplateLookup lookup, CancellationToken ct);

    /// <summary>
    /// Saves the bytes of one static file (D617), when its stored version is the expected version. No engine checks a file,
    /// because no engine renders it.
    /// </summary>
    /// <param name="lookup">The language, the template scope, and the name of the file, with the message type <see cref="TemplateAttachments.Type"/> and the kind <see cref="TemplatePartKind.File"/>.</param>
    /// <param name="content">The bytes of the file, at most <see cref="TemplateFileOptions.MaxFileBytes"/>.</param>
    /// <param name="expectedVersion">The version that the caller read, or 0 for a new file.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>
    /// The entry with the new version, <see cref="FailureTypes.ValidationFailed"/>, <see cref="FailureTypes.NotFound"/> for no
    /// store, <see cref="FailureTypes.Conflict"/>, or the error of the store.
    /// </returns>
    ValueTask<FailureOr<TemplateEntry>> SaveTemplateFileAsync(TemplateLookup lookup, ReadOnlyMemory<byte> content, long expectedVersion, CancellationToken ct);

    /// <summary>Deletes one static file (D617). A missing file is not an error.</summary>
    /// <param name="lookup">The language, the template scope, and the name of the file.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>Null, <see cref="FailureTypes.ValidationFailed"/>, <see cref="FailureTypes.NotFound"/> for no store, or the error of the store.</returns>
    ValueTask<Failure?> DeleteTemplateFileAsync(TemplateLookup lookup, CancellationToken ct);
}
