using System.Collections.Concurrent;
using System.Security.Cryptography;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Domain.Attachments;

/// <summary>
/// The attachment files in memory, for tests and demos (D604). <c>UseInMemoryAttachmentStore</c> registers it. It is not
/// durable: a restart loses each file. It keeps the static versions of D615 with the time of the clock as their write time.
/// </summary>
/// <param name="time">The clock of the write time of a static version.</param>
// ponytail: not durable and for one process, use UseFileAttachmentStore for production
public sealed class InMemoryAttachmentStore(TimeProvider time) : IAttachmentStore
{
    private readonly ConcurrentDictionary<string, byte[]> _files = new(StringComparer.Ordinal);
    private readonly Lock _staticLock = new();
    private readonly Dictionary<string, List<StaticVersion>> _versions = new(StringComparer.Ordinal);

    /// <inheritdoc />
    public ValueTask<FailureOr<string>> SaveAsync(DateTime createdAtUtc, TenantId? tenant, ReadOnlyMemory<byte> content, CancellationToken ct)
    {
        var key = AttachmentKeys.KeyOf(createdAtUtc, tenant, content.Span);
        _files.GetOrAdd(key, static (_, bytes) => bytes.ToArray(), content);
        return ValueTask.FromResult<FailureOr<string>>(key);
    }

    /// <inheritdoc />
    public ValueTask<FailureOr<string>> SaveStaticAsync(AttachmentSource source, ReadOnlyMemory<byte> content, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(source);
        return ValueTask.FromResult(AttachmentKeys.StaticFolderOf(source) is { } folder ? (FailureOr<string>)SaveStatic(folder, content) : AttachmentKeys.SourceError());
    }

    /// <inheritdoc />
    public ValueTask<FailureOr<Stream>> OpenReadAsync(string key, CancellationToken ct) =>
        ValueTask.FromResult<FailureOr<Stream>>(
            !AttachmentKeys.IsValid(key) ? AttachmentKeys.KeyError()
            : _files.TryGetValue(key, out var content) ? new MemoryStream(content, writable: false)
            : AttachmentKeys.NotFoundError(key));

    /// <inheritdoc />
    public ValueTask<FailureOr<DeletedAttachments>> PurgeAsync(DateTime cutoffUtc, CancellationToken ct)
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

        return ValueTask.FromResult<FailureOr<DeletedAttachments>>(new DeletedAttachments(days.Count, PurgeStatic(cutoffUtc)));
    }

    private string SaveStatic(string folder, ReadOnlyMemory<byte> content)
    {
        var hash = SHA256.HashData(content.Span);
        lock (_staticLock)
        {
            if (!_versions.TryGetValue(folder, out var versions))
            {
                _versions[folder] = versions = [];
            }

            if (versions.Count > 0 && versions[^1].Hash.AsSpan().SequenceEqual(hash))
            {
                return versions[^1].Key;
            }

            var number = versions.Count == 0 ? 1 : versions[^1].Number + 1;
            var key = AttachmentKeys.StaticKeyOf(folder, number);
            _files[key] = content.ToArray();
            versions.Add(new StaticVersion(number, hash, time.GetUtcNow().UtcDateTime, key));
            return key;
        }
    }

    // ponytail: the last version of a removed source stays; delete its folder by hand
    private int PurgeStatic(DateTime cutoffUtc)
    {
        var deleted = 0;
        lock (_staticLock)
        {
            foreach (var versions in _versions.Values)
            {
                for (var index = versions.Count - 2; index >= 0; index--)
                {
                    if (versions[index + 1].WrittenAtUtc <= cutoffUtc)
                    {
                        _files.TryRemove(versions[index].Key, out _);
                        versions.RemoveAt(index);
                        deleted++;
                    }
                }
            }
        }

        return deleted;
    }

    /// <summary>A static version: its number, the SHA-256 of its content, its write time, and its key.</summary>
    private sealed record StaticVersion(int Number, byte[] Hash, DateTime WrittenAtUtc, string Key);
}
