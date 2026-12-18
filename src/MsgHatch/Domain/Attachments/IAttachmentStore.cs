using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Domain.Attachments;

/// <summary>
/// The store of the attachment files (section 4.10, D604). The outbox keeps only the key of a file. A store is a
/// thread-safe singleton, never reads the clock, and returns a <see cref="Failure"/> for a failure, and does not throw.
/// The root must be the same storage for each process that composes and each process that sends.
/// </summary>
public interface IAttachmentStore
{
    /// <summary>
    /// Saves a content, and gives its key <c>{yyyy-MM-dd}/{tenant folder}/{sha256}</c> (D605). The same content of the same
    /// day and tenant gives the same key, and a second save writes nothing.
    /// </summary>
    /// <param name="createdAtUtc">The creation time of the received message, whose UTC day names the day folder.</param>
    /// <param name="tenant">The tenant of the received message, or null for no tenant.</param>
    /// <param name="content">The content of the file.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The key, or the error.</returns>
    ValueTask<FailureOr<string>> SaveAsync(DateTime createdAtUtc, TenantId? tenant, ReadOnlyMemory<byte> content, CancellationToken ct);

    /// <summary>
    /// Opens the file of a key for a read. A key of another pattern gives <see cref="FailureTypes.ValidationFailed"/>, and
    /// a missing file gives <see cref="FailureTypes.NotFound"/>. The caller disposes the stream.
    /// </summary>
    /// <param name="key">The key of the file.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The stream of the file, or the error.</returns>
    ValueTask<FailureOr<Stream>> OpenReadAsync(string key, CancellationToken ct);

    /// <summary>Deletes each day folder whose UTC day ends at or before the cutoff (D608).</summary>
    /// <param name="cutoffUtc">The cutoff.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The number of deleted day folders, or the error.</returns>
    ValueTask<FailureOr<int>> PurgeAsync(DateTime cutoffUtc, CancellationToken ct);
}
