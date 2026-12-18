using MsgHatch.Domain.Failures;

namespace MsgHatch.Templates;

/// <summary>
/// Lists, saves, and deletes the templates of one template store (D218). A store is writable when it implements this
/// interface and <see cref="ITemplateStore"/>, so a read-only store, for example the embedded store, needs no change. A
/// save gives a new version, so the parse caches of the engines parse the new text (D223). A caller must not await one
/// returned <see cref="ValueTask{TResult}"/> two times.
/// </summary>
public interface ITemplateWriter
{
    /// <summary>
    /// Lists the templates and the static files that match all given filters of a query. A static file has the message type
    /// <see cref="TemplateAttachments.Type"/>, its name as the part, and the kind <see cref="TemplatePartKind.File"/> (D617).
    /// </summary>
    /// <param name="query">The filters.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>One entry for each template and each static file, or the error of the storage.</returns>
    ValueTask<FailureOr<IReadOnlyList<TemplateEntry>>> ListAsync(TemplateQuery query, CancellationToken ct);

    /// <summary>Saves the bytes of one static file (D617), when its stored version is the expected version.</summary>
    /// <param name="lookup">The language, the template scope, and the name of the file, with the message type <see cref="TemplateAttachments.Type"/> and the kind <see cref="TemplatePartKind.File"/>.</param>
    /// <param name="content">The bytes of the file.</param>
    /// <param name="expectedVersion">The version that the caller read, or 0 for a new file.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>
    /// The entry with the new version, <see cref="FailureTypes.ValidationFailed"/> for a name or a scope with no file,
    /// <see cref="FailureTypes.Conflict"/> for another stored version, or the error of the storage.
    /// </returns>
    ValueTask<FailureOr<TemplateEntry>> SaveFileAsync(TemplateLookup lookup, ReadOnlyMemory<byte> content, long expectedVersion, CancellationToken ct);

    /// <summary>Deletes one static file (D617). A missing file is not an error.</summary>
    /// <param name="lookup">The language, the template scope, and the name of the file.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>Null, or the error of the storage.</returns>
    ValueTask<Failure?> DeleteFileAsync(TemplateLookup lookup, CancellationToken ct);

    /// <summary>Saves the text of one template, when its stored version is the expected version.</summary>
    /// <param name="lookup">The message type, the language, the template scope, the part, and its kind.</param>
    /// <param name="text">The text.</param>
    /// <param name="expectedVersion">The version that the caller read, or 0 for a new template.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The entry with the new version, <see cref="FailureTypes.Conflict"/> for another stored version, or the error of the storage.</returns>
    ValueTask<FailureOr<TemplateEntry>> SaveAsync(TemplateLookup lookup, string text, long expectedVersion, CancellationToken ct);

    /// <summary>Deletes one template. A missing template is not an error.</summary>
    /// <param name="lookup">The message type, the language, the template scope, the part, and its kind.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>Null, or the error of the storage.</returns>
    ValueTask<Failure?> DeleteAsync(TemplateLookup lookup, CancellationToken ct);
}
