using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Inbox;
using MsgHatch.Domain.Management;
using MsgHatch.Domain.Persistence;

namespace MsgHatch.Data.FileSystem;

/// <summary>
/// The inbox in JSON files (section 4.5, D26): one file for each received message, written with
/// <see cref="MsgHatchJson"/>, under <c>{RootPath}/inbox</c>, and each test message under <c>{RootPath}/test/inbox</c>.
/// A claim moves a file from <c>pending</c> to <c>claimed</c> with an atomic rename. It is the dispatch store of all
/// tenants, and <see cref="For"/> gives the tenant store of one key.
/// </summary>
// ponytail: rename-based claims suit one machine or a shared folder with atomic rename, use a database store for more throughput
public sealed class FileSystemInboxStore : IInboxDispatchStore, IInboxHousekeepingStore, IStoreHealthCheck
{
    private readonly MsgHatchJson _json;
    private readonly MessageFiles _files = new();
    private readonly string _root;
    private readonly string _testRoot;
    private readonly string[] _folders;

    /// <summary>Makes the store on a folder.</summary>
    /// <param name="rootPath">The root folder of the file stores. The inbox is under <c>{rootPath}/inbox</c>.</param>
    /// <param name="json">The serializer of the messages.</param>
    public FileSystemInboxStore(string rootPath, MsgHatchJson json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootPath);
        ArgumentNullException.ThrowIfNull(json);
        RootPath = rootPath;
        _json = json;
        _root = Path.Combine(rootPath, "inbox");
        _testRoot = Path.Combine(rootPath, "test", "inbox");
        _folders = [_root, _testRoot];
    }

    /// <summary>The root folder of the file stores.</summary>
    public string RootPath { get; }

    /// <summary>Gives the tenant store of one key. It reads and writes only the messages of its tenant.</summary>
    /// <param name="key">The tenant key.</param>
    /// <returns>The tenant store.</returns>
    public IInboxStore For(TenantKey key) => new TenantStore(this, key);

    /// <inheritdoc />
    public ValueTask<FailureOr<ClaimResult<ReceivedMessage>>> ClaimDueAsync(
        int maxCount, DateTime nowUtc, TimeSpan lease, CancellationToken ct) =>
        ValueTask.FromResult(maxCount < 1
            ? new Failure(FailureTypes.ValidationFailed, $"maxCount must be 1 or more. It is {maxCount}.")
            : FileFailures.Run(RootPath, () => _files.WhileNoClaimRuns(() => Claim(maxCount, nowUtc, nowUtc + lease))));

    /// <inheritdoc />
    public ValueTask<Failure?> CompleteAsync(ReceivedMessage message, DateTime triedAtUtc, CancellationToken ct) =>
        ValueTask.FromResult(Update(message, delivery => delivery with
        {
            Status = DeliveryStatus.Done,
            TryCount = delivery.TryCount + 1,
            LastTryAtUtc = triedAtUtc,
            LeaseUntilUtc = null,
        }));

    /// <inheritdoc />
    public ValueTask<Failure?> FailAsync(
        ReceivedMessage message, string error, DateTime triedAtUtc, DateTime? nextTryAtUtc, CancellationToken ct) =>
        ValueTask.FromResult(Update(message, delivery => delivery with
        {
            Status = nextTryAtUtc is null ? DeliveryStatus.Failed : DeliveryStatus.Pending,
            TryCount = delivery.TryCount + 1,
            LastTryAtUtc = triedAtUtc,
            NextTryAtUtc = nextTryAtUtc ?? delivery.NextTryAtUtc,
            LeaseUntilUtc = null,
            LastError = error,
        }));

    /// <inheritdoc />
    /// <remarks>
    /// A released file moves from <c>claimed</c> to <c>pending</c>, with <paramref name="nowUtc"/> as its due time. A file that
    /// the code cannot read, or that another process holds open, counts as not released, and the release goes on with the next
    /// message, as a claim does (D-10).
    /// </remarks>
    public ValueTask<FailureOr<int>> ReleaseAsync(IReadOnlyList<ReceivedMessage> messages, DateTime nowUtc, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(messages);
        return ValueTask.FromResult(messages.Count == 0
            ? 0
            : FileFailures.Run(RootPath, () => FailureOr<int>.ForValue(_files.WhileNoClaimRuns(() => ReleaseEach(messages, nowUtc)))));
    }

    /// <inheritdoc />
    public ValueTask<FailureOr<int>> DeleteTestDataAsync(CancellationToken ct) =>
        ValueTask.FromResult(FileFailures.Run(RootPath, () => FailureOr<int>.ForValue(MessageFiles.DeleteRoot(_testRoot))));

    /// <inheritdoc />
    public ValueTask<FailureOr<int>> PurgeAsync(DateTime finishedBeforeUtc, int maxCount, CancellationToken ct) =>
        ValueTask.FromResult(maxCount < 1
            ? new Failure(FailureTypes.ValidationFailed, $"maxCount must be 1 or more. It is {maxCount}.")
            : FileFailures.Run(RootPath, () => FailureOr<int>.ForValue(_files.WhileNoClaimRuns(() => Purge(finishedBeforeUtc, maxCount)))));

    /// <inheritdoc />
    /// <remarks>It checks that the root folder exists, and creates, reads, and deletes a probe file in the folder of the store (D441).</remarks>
    public ValueTask<Failure?> CheckHealthAsync(CancellationToken ct) => ValueTask.FromResult(ProbeFile.Check(RootPath, _root));

    private int Purge(DateTime finishedBeforeUtc, int maxCount)
    {
        (string Root, string Path, ReceivedMessage Message)[] purged =
        [
            .. _folders
                .SelectMany(root => ReadEach(root, MessageFiles.FinishedStatuses).Select(file => (root, file.Path, file.Message)))
                .Where(file => file.Message.Delivery.FinishedBefore(finishedBeforeUtc))
                .OrderBy(static file => file.Message.Delivery.FinishedAtUtc())
                .Take(maxCount),
        ];
        foreach (var (root, path, message) in purged)
        {
            MessageFiles.DeletePurged(path, MessageFiles.MarkerOf(root, message.Tenant, message.Delivery.Id));
        }

        return purged.Length;
    }

    private MessagePage<ReceivedMessageSummary> Query(TenantKey key, InboxQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return MessagePage.Of(
            ReadTenant(key, query.IncludeTest, query.Status).Where(query.Matches),
            static message => message.Delivery, ReceivedMessageSummary.Of, query.After, query.Limit);
    }

    private FailureOr<ReceivedMessage?> Get(TenantKey key, Guid id) =>
        PathOf(key, id) is { } path
            ? _json.DeserializeReceived(File.ReadAllBytes(path)).InFile(RootPath, path).ThenIfSuccess(static message => FailureOr<ReceivedMessage?>.ForValue(message))
            : FailureOr<ReceivedMessage?>.ForValue(null);

    private IReadOnlyList<MessageCount> Count(TenantKey key, TrafficQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return MessageCount.Of(ReadTenant(key, query.IncludeTest, query.Status)
            .Where(message => query.Matches(message.Delivery, message.Flags))
            .Select(static message => (message.Type, (ChannelId?)null, message.Delivery, message.Flags)));
    }

    /// <summary>
    /// Changes the delivery state of each readable message of the tenant with one of the ids, when the change gives a
    /// new state. It moves the file into the folder of its new status.
    /// </summary>
    private int Change(TenantKey key, IReadOnlyList<Guid> ids, Func<DeliveryState, DeliveryState?> change)
    {
        ArgumentNullException.ThrowIfNull(ids);
        return _files.WhileNoClaimRuns(() =>
        {
            var changed = 0;
            foreach (var path in ids.Select(id => PathOf(key, id)).OfType<string>())
            {
                var stored = _json.DeserializeReceived(File.ReadAllBytes(path));
                if (stored.IsSuccess && change(stored.Value.Delivery) is { } delivery
                    && _json.Serialize(stored.Value with { Delivery = delivery }) is { IsSuccess: true } content)
                {
                    MessageFiles.Replace(path, delivery, content.Value);
                    changed++;
                }
            }

            return changed;
        });
    }

    private string? PathOf(TenantKey key, Guid id) =>
        _folders.Select(root => MessageFiles.Find(root, MessageFiles.KeyOf(id, key.Tenant))).FirstOrDefault(static path => path is not null);

    private IEnumerable<ReceivedMessage> ReadTenant(TenantKey key, bool includeTest, DeliveryStatus? status) =>
        (includeTest ? _folders : [_root])
            .SelectMany(root => ReadEach(root, status is { } value ? [value] : Enum.GetValues<DeliveryStatus>()))
            .Select(static file => file.Message)
            .Where(message => message.Tenant == key.Tenant);

    private IEnumerable<(string Path, ReceivedMessage Message)> ReadEach(string root, IEnumerable<DeliveryStatus> statuses) =>
        MessageFiles.ReadEach(MessageFiles.FilesOf(root, statuses), content => _json.DeserializeReceived(content));

    private FailureOr<ClaimResult<ReceivedMessage>> Claim(int maxCount, DateTime nowUtc, DateTime leaseUntilUtc)
    {
        var claimed = new List<ReceivedMessage>();
        foreach (var path in _files.ClaimDue(_folders, maxCount, nowUtc, leaseUntilUtc))
        {
            if (LeaseOf(path, leaseUntilUtc) is { } leased)
            {
                claimed.Add(leased);
            }
        }

        return new ClaimResult<ReceivedMessage>(claimed, MessageFiles.NextDueAtUtc(_folders));
    }

    /// <summary>
    /// Writes the lease into a claimed file, and gives the leased message. It gives null for a file that it sets aside, and
    /// for a file that a query of another process holds open, so the other files of the claim go on (D-10). Such a file
    /// stays in <c>claimed</c>, and is due again at the end of the lease.
    /// </summary>
    private ReceivedMessage? LeaseOf(string path, DateTime leaseUntilUtc)
    {
        try
        {
            var leased = _json.DeserializeReceived(File.ReadAllBytes(path))
                .ThenIfSuccess(message => FailureOr<ReceivedMessage>.ForValue(Leased(message, leaseUntilUtc)));
            var content = leased.ThenIfSuccess(_json.Serialize);
            if (content.IsFailure)
            {
                SetAside(path, content.Failure!);
                return null;
            }

            MessageFiles.Overwrite(path, content.Value);
            return leased.Value;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private int ReleaseEach(IReadOnlyList<ReceivedMessage> messages, DateTime nowUtc)
    {
        var released = 0;
        foreach (var message in messages)
        {
            if (TryRelease(message, nowUtc))
            {
                released++;
            }
        }

        return released;
    }

    private bool TryRelease(ReceivedMessage message, DateTime nowUtc)
    {
        if (MessageFiles.Find(RootOf(message.Flags), MessageFiles.KeyOf(message.Delivery.Id, message.Tenant)) is not { } path)
        {
            return false;
        }

        try
        {
            var stored = _json.DeserializeReceived(File.ReadAllBytes(path));
            if (stored.IsFailure || stored.Value.Delivery.ReleasedAt(message.Delivery.LeaseUntilUtc, nowUtc) is not { } delivery
                || _json.Serialize(stored.Value with { Delivery = delivery }) is not { IsSuccess: true } content)
            {
                return false;
            }

            MessageFiles.Replace(path, delivery, content.Value);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private Failure? Update(ReceivedMessage message, Func<DeliveryState, DeliveryState> change)
    {
        ArgumentNullException.ThrowIfNull(message);
        return FileFailures.Run(RootPath, () => _files.WhileNoClaimRuns(() =>
        {
            var path = MessageFiles.Find(RootOf(message.Flags), MessageFiles.KeyOf(message.Delivery.Id, message.Tenant));
            if (path is null)
            {
                return new Failure(FailureTypes.NotFound, $"The inbox has no received message with the id {message.Delivery.Id}.");
            }

            var stored = _json.DeserializeReceived(File.ReadAllBytes(path)).InFile(RootPath, path);
            if (stored.IsSuccess && stored.Value.Delivery.LeaseUntilUtc != message.Delivery.LeaseUntilUtc)
            {
                return new Failure(FailureTypes.Conflict, $"The lease of the claim of the received message {message.Delivery.Id} ended, and another claim has the message now.");
            }

            var changed = stored
                .ThenIfSuccess(value => FailureOr<ReceivedMessage>.ForValue(value with { Delivery = change(value.Delivery) }));
            var content = changed.ThenIfSuccess(_json.Serialize);
            if (content.IsFailure)
            {
                return content.Failure;
            }

            MessageFiles.Replace(path, changed.Value.Delivery, content.Value);
            return null;
        }));
    }

    private Failure? Add(TenantKey key, ReceivedMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (message.Tenant != key.Tenant)
        {
            return new Failure(FailureTypes.ValidationFailed, $"The tenant of the received message {message.Delivery.Id} must be the tenant of the store key. Add the message through the store of its tenant.");
        }

        var content = _json.Serialize(message);
        if (content.IsFailure)
        {
            return content.Failure;
        }

        var root = RootOf(message.Flags);
        return FileFailures.Run(RootPath, () =>
        {
            _files.Add(
                MessageFiles.MarkerOf(root, message.Tenant, message.Delivery.Id), root, message.Delivery,
                MessageFiles.KeyOf(message.Delivery.Id, message.Tenant), content.Value);
            return null;
        });
    }

    private string RootOf(MessageFlags flags) => flags.HasFlag(MessageFlags.Test) ? _testRoot : _root;

    private static ReceivedMessage Leased(ReceivedMessage message, DateTime leaseUntilUtc) =>
        message with
        {
            Delivery = message.Delivery with
            {
                NextTryAtUtc = leaseUntilUtc, LeaseUntilUtc = leaseUntilUtc, ClaimCount = message.Delivery.ClaimCount + 1,
            },
        };

    /// <summary>
    /// Keeps a file that the code cannot read out of the claims: a newer version stays claimed, so a newer instance
    /// reads it after the lease (section 4.13), and a permanent error moves it to <c>failed</c>.
    /// </summary>
    private static void SetAside(string path, Failure error)
    {
        if (!error.Type.IsTransient)
        {
            MessageFiles.MoveToFailed(path);
        }
    }

    private sealed class TenantStore(FileSystemInboxStore store, TenantKey key) : IInboxStore
    {
        public ValueTask<Failure?> AddAsync(ReceivedMessage message, CancellationToken ct) =>
            ValueTask.FromResult(store.Add(key, message));

        public ValueTask<FailureOr<MessagePage<ReceivedMessageSummary>>> QueryAsync(InboxQuery query, CancellationToken ct) =>
            ValueTask.FromResult(FileFailures.Run(store.RootPath, () => FailureOr<MessagePage<ReceivedMessageSummary>>.ForValue(store.Query(key, query))));

        public ValueTask<FailureOr<ReceivedMessage?>> GetAsync(Guid id, CancellationToken ct) =>
            ValueTask.FromResult(FileFailures.Run(store.RootPath, () => store.Get(key, id)));

        public ValueTask<FailureOr<IReadOnlyList<MessageCount>>> CountAsync(TrafficQuery query, CancellationToken ct) =>
            ValueTask.FromResult(FileFailures.Run(store.RootPath, () => FailureOr<IReadOnlyList<MessageCount>>.ForValue(store.Count(key, query))));

        public ValueTask<FailureOr<int>> RetryAsync(IReadOnlyList<Guid> ids, DateTime nowUtc, int addedTries, CancellationToken ct) =>
            ValueTask.FromResult(FileFailures.Run(store.RootPath, () => FailureOr<int>.ForValue(
                store.Change(key, ids, delivery => delivery.RetriedAt(nowUtc, addedTries)))));

        public ValueTask<FailureOr<int>> CancelAsync(IReadOnlyList<Guid> ids, DateTime nowUtc, CancellationToken ct) =>
            ValueTask.FromResult(FileFailures.Run(store.RootPath, () => FailureOr<int>.ForValue(store.Change(key, ids, delivery => delivery.CancelledAt(nowUtc)))));
    }
}
