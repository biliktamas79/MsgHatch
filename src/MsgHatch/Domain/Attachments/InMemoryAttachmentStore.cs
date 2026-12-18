using System.Collections.Concurrent;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Domain.Attachments;

/// <summary>
/// The attachment files in memory, for tests and demos (D604). <c>UseInMemoryAttachmentStore</c> registers it. It is not
/// durable: a restart loses each file.
/// </summary>
// ponytail: not durable and for one process, use UseFileAttachmentStore for production
public sealed class InMemoryAttachmentStore : IAttachmentStore
{
    private readonly ConcurrentDictionary<string, byte[]> _files = new(StringComparer.Ordinal);

    /// <inheritdoc />
    public ValueTask<FailureOr<string>> SaveAsync(DateTime createdAtUtc, TenantId? tenant, ReadOnlyMemory<byte> content, CancellationToken ct)
    {
        var key = AttachmentKeys.KeyOf(createdAtUtc, tenant, content.Span);
        _files.GetOrAdd(key, static (_, bytes) => bytes.ToArray(), content);
        return ValueTask.FromResult<FailureOr<string>>(key);
    }

    /// <inheritdoc />
    public ValueTask<FailureOr<Stream>> OpenReadAsync(string key, CancellationToken ct) =>
        ValueTask.FromResult<FailureOr<Stream>>(
            !AttachmentKeys.IsValid(key) ? AttachmentKeys.KeyError()
            : _files.TryGetValue(key, out var content) ? new MemoryStream(content, writable: false)
            : AttachmentKeys.NotFoundError(key));

    /// <inheritdoc />
    public ValueTask<FailureOr<int>> PurgeAsync(DateTime cutoffUtc, CancellationToken ct)
    {
        var days = new HashSet<string>(StringComparer.Ordinal);
        foreach (var key in _files.Keys)
        {
            var day = key[..AttachmentKeys.DayFormat.Length];
            if (AttachmentKeys.DayStartOf(day) is { } start && AttachmentKeys.EndsAtOrBefore(start, cutoffUtc) && _files.TryRemove(key, out _))
            {
                days.Add(day);
            }
        }

        return ValueTask.FromResult<FailureOr<int>>(days.Count);
    }
}
