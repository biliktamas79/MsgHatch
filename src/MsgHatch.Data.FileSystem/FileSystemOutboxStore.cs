using System.Globalization;
using System.Text.Json;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;
using MsgHatch.Domain.Outbox;
using MsgHatch.Domain.Persistence;

namespace MsgHatch.Data.FileSystem;

/// <summary>
/// The outbox in JSON files (section 4.5, D26): one file for each outgoing message, with its publish tries, under
/// <c>{RootPath}/outbox/{channel}</c>, and each test message under <c>{RootPath}/test/outbox/{channel}</c> (D104). A claim
/// moves a file from <c>pending</c> to <c>claimed</c> with an atomic rename. The state of a channel is one file for each
/// insert-only state row, <c>{RootPath}/outbox/{channel}/states/{version:D10}.json</c> (D106, D277). It is the dispatch store
/// of all tenants, and <see cref="For"/> gives the tenant store of one key.
/// </summary>
// ponytail: rename-based claims suit one machine or a shared folder with atomic rename, use a database store for more throughput
public sealed class FileSystemOutboxStore
    : IOutboxDispatchStore, IOutboxHousekeepingStore, IChannelStateStore, IStoreHealthCheck
{
    private const string _statesFolderName = "states";
    private const string _checkLockName = "check.lock";

    private readonly MsgHatchJson _json;
    private readonly MessageFiles _files = new();
    private readonly string _root;
    private readonly string _testRoot;
    private readonly string[] _roots;

    /// <summary>Makes the store on a folder.</summary>
    /// <param name="rootPath">The root folder of the file stores. The outbox is under <c>{rootPath}/outbox</c>.</param>
    /// <param name="json">The serializer of the messages.</param>
    public FileSystemOutboxStore(string rootPath, MsgHatchJson json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootPath);
        ArgumentNullException.ThrowIfNull(json);
        RootPath = rootPath;
        _json = json;
        _root = Path.Combine(rootPath, "outbox");
        _testRoot = Path.Combine(rootPath, "test", "outbox");
        _roots = [_root, _testRoot];
    }

    /// <summary>The root folder of the file stores.</summary>
    public string RootPath { get; }

    /// <summary>Gives the tenant store of one key. It reads and writes only the messages of its tenant.</summary>
    /// <param name="key">The tenant key.</param>
    /// <returns>The tenant store.</returns>
    public IOutboxStore For(TenantKey key) => new TenantStore(this, key);

    /// <inheritdoc />
    public ValueTask<FailureOr<ClaimResult<OutgoingMessage>>> ClaimDueAsync(
        ChannelId channel, int maxCount, DateTime nowUtc, TimeSpan lease, CancellationToken ct) =>
        ValueTask.FromResult(maxCount < 1
            ? new Failure(FailureTypes.ValidationFailed, $"maxCount must be 1 or more. It is {maxCount}.")
            : FileFailures.Run(RootPath, () => LatestStateOf(channel)?.ToDown() is { } down
                ? new ClaimResult<OutgoingMessage>([], NextDueAtUtc: null, down)
                : _files.WhileNoClaimRuns(() => Claim(channel, maxCount, nowUtc, nowUtc + lease))));

    /// <inheritdoc />
    public ValueTask<Failure?> RecordTryAsync(
        OutgoingMessage message, PublishTry publishTry, DateTime? nextTryAtUtc, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(publishTry);
        return ValueTask.FromResult(FileFailures.Run(RootPath, () => _files.WhileNoClaimRuns(() => RecordTry(message, publishTry, nextTryAtUtc))));
    }

    /// <inheritdoc />
    /// <remarks>
    /// A released file moves from <c>claimed</c> to <c>pending</c>, with <paramref name="nowUtc"/> as its due time and its
    /// publish tries unchanged. A file that the code cannot read, or that another process holds open, counts as not released,
    /// and the release goes on with the next message, as a claim does (D-10).
    /// </remarks>
    public ValueTask<FailureOr<int>> ReleaseAsync(IReadOnlyList<OutgoingMessage> messages, DateTime nowUtc, CancellationToken ct)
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
    public ValueTask<FailureOr<IReadOnlyList<MessageCount>>> CountAsync(TrafficQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        return ValueTask.FromResult(FileFailures.Run(RootPath, () => FailureOr<IReadOnlyList<MessageCount>>.ForValue(Count(query, tenant: null))));
    }

    /// <inheritdoc />
    public ValueTask<FailureOr<int>> PurgeAsync(DateTime finishedBeforeUtc, int maxCount, CancellationToken ct) =>
        ValueTask.FromResult(maxCount < 1
            ? new Failure(FailureTypes.ValidationFailed, $"maxCount must be 1 or more. It is {maxCount}.")
            : FileFailures.Run(RootPath, () => FailureOr<int>.ForValue(_files.WhileNoClaimRuns(() => Purge(finishedBeforeUtc, maxCount)))));

    /// <inheritdoc />
    public ValueTask<FailureOr<IReadOnlyList<ChannelDown>>> GetDownChannelsAsync(CancellationToken ct) =>
        ValueTask.FromResult(FileFailures.Run(RootPath, () => FailureOr<IReadOnlyList<ChannelDown>>.ForValue(
        [
            .. ChannelFolders().Select(static folder => StateFilesOf(folder).LastOrDefault()).OfType<string>()
                .Select(path => ReadStateFile(path).ToDown()).OfType<ChannelDown>(),
        ])));

    /// <inheritdoc />
    public ValueTask<FailureOr<bool>> SetChannelDownAsync(ChannelDown down, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(down);
        return ValueTask.FromResult(FileFailures.Run(RootPath,
            () => ChannelState.Change(() => LatestStateOf(down.Channel), latest => ChannelState.AfterDown(latest, down), TryAddState)));
    }

    /// <inheritdoc />
    public ValueTask<FailureOr<IReadOnlyList<ChannelState>>> GetChannelStatesAsync(DateTime fromUtc, CancellationToken ct) =>
        ValueTask.FromResult(FileFailures.Run(RootPath, () => FailureOr<IReadOnlyList<ChannelState>>.ForValue(
            ChannelState.NewestFirst(ChannelFolders().SelectMany(StateFilesOf).Select(ReadStateFile), fromUtc))));

    /// <inheritdoc />
    public ValueTask<FailureOr<bool>> SetChannelUpAsync(ChannelId channel, ChannelDownReason? reason, DateTime upAtUtc, CancellationToken ct) =>
        ValueTask.FromResult(FileFailures.Run(RootPath,
            () => ChannelState.Change(() => LatestStateOf(channel), latest => ChannelState.AfterUp(latest, channel, reason, upAtUtc), TryAddState)));

    /// <inheritdoc />
    public ValueTask<FailureOr<bool>> TryStartChannelCheckAsync(
        ChannelId channel, DateTime nowUtc, DateTime nextCheckAtUtc, CancellationToken ct) =>
        ValueTask.FromResult(FileFailures.Run(RootPath, () => FailureOr<bool>.ForValue(TryMoveNextCheck(channel, nowUtc, nextCheckAtUtc))));

    /// <inheritdoc />
    /// <remarks>It checks that the root folder exists, and creates, reads, and deletes a probe file in the folder of the store (D441).</remarks>
    public ValueTask<Failure?> CheckHealthAsync(CancellationToken ct) => ValueTask.FromResult(ProbeFile.Check(RootPath, _root));

    private FailureOr<ClaimResult<OutgoingMessage>> Claim(ChannelId channel, int maxCount, DateTime nowUtc, DateTime leaseUntilUtc)
    {
        string[] folders = [ChannelFolder(_root, channel), ChannelFolder(_testRoot, channel)];
        var claimed = new List<OutgoingMessage>();
        foreach (var path in _files.ClaimDue(folders, maxCount, nowUtc, leaseUntilUtc))
        {
            if (LeaseOf(path, leaseUntilUtc) is { } leased)
            {
                claimed.Add(leased);
            }
        }

        return new ClaimResult<OutgoingMessage>(claimed, MessageFiles.NextDueAtUtc(folders));
    }

    /// <summary>
    /// Writes the lease into a claimed file, and gives the leased message. It gives null for a file that it sets aside, and
    /// for a file that a query of another process holds open, so the other files of the claim go on (D-10). Such a file
    /// stays in <c>claimed</c>, and is due again at the end of the lease.
    /// </summary>
    private OutgoingMessage? LeaseOf(string path, DateTime leaseUntilUtc)
    {
        try
        {
            var oldContent = File.ReadAllBytes(path);
            var leased = _json.DeserializeOutgoing(oldContent)
                .ThenIfSuccess(message => FailureOr<OutgoingMessage>.ForValue(Leased(message, leaseUntilUtc)));
            var content = leased.ThenIfSuccess(message => OutboxFile.Write(_json, message, oldContent, newTry: null));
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

    private MessagePage<OutgoingMessageSummary> Query(TenantKey key, OutboxQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return MessagePage.Of(
            ReadEach(query.IncludeTest ? _roots : [_root], query.Status is { } status ? [status] : Enum.GetValues<DeliveryStatus>())
                .Select(static file => file.Message)
                .Where(message => message.Tenant == key.Tenant && query.Matches(message)),
            static message => message.Delivery, OutgoingMessageSummary.Of, query.After, query.Limit);
    }

    private FailureOr<OutgoingMessageHistory?> Get(TenantKey key, Guid id)
    {
        if (PathOf(id) is not { } path)
        {
            return FailureOr<OutgoingMessageHistory?>.ForValue(null);
        }

        var content = File.ReadAllBytes(path);
        var message = _json.DeserializeOutgoing(content).InFile(RootPath, path);
        if (message.IsFailure)
        {
            return message.Failure;
        }

        if (message.Value.Tenant != key.Tenant)
        {
            return FailureOr<OutgoingMessageHistory?>.ForValue(null);
        }

        var tries = OutboxFile.ReadTries(id, content).InFile(RootPath, path);
        return tries.IsFailure ? tries.Failure : new OutgoingMessageHistory(message.Value, tries.Value);
    }

    /// <summary>
    /// Changes each readable message of the tenant with one of the ids, when the change gives a new message and maybe a
    /// new try. It moves the file into the folder of its new status.
    /// </summary>
    private int Change(TenantKey key, IReadOnlyList<Guid> ids, Func<OutgoingMessage, (OutgoingMessage Message, PublishTry? NewTry)?> change)
    {
        ArgumentNullException.ThrowIfNull(ids);
        return _files.WhileNoClaimRuns(() =>
        {
            var changed = 0;
            foreach (var path in ids.Select(PathOf).OfType<string>())
            {
                var oldContent = File.ReadAllBytes(path);
                var stored = _json.DeserializeOutgoing(oldContent);
                if (stored.IsSuccess && stored.Value.Tenant == key.Tenant && change(stored.Value) is { } result
                    && OutboxFile.Write(_json, result.Message, oldContent, result.NewTry) is { IsSuccess: true } content)
                {
                    MessageFiles.Replace(path, result.Message.Delivery, content.Value);
                    changed++;
                }
            }

            return changed;
        });
    }

    private string? PathOf(Guid id) =>
        _roots
            .Where(Directory.Exists)
            .SelectMany(Directory.EnumerateDirectories)
            .Select(folder => MessageFiles.Find(folder, MessageFiles.KeyOf(id, tenant: null)))
            .FirstOrDefault(static path => path is not null);

    private static (OutgoingMessage Message, PublishTry? NewTry)? Retried(OutgoingMessage message, DateTime nowUtc, int addedTries) =>
        message.Delivery.RetriedAt(nowUtc, addedTries) is { } delivery ? (message with { Delivery = delivery }, null) : null;

    /// <summary>Cancels a message, and records the cancel as a publish try with the next try number (D110).</summary>
    private static (OutgoingMessage Message, PublishTry? NewTry)? Cancelled(OutgoingMessage message, DateTime nowUtc)
    {
        if (message.Delivery.CancelledAt(nowUtc) is not { } cancelled)
        {
            return null;
        }

        var tryNumber = message.Delivery.TryCount + 1;
        return (message with { Delivery = cancelled with { TryCount = tryNumber, LastTryAtUtc = nowUtc } },
            PublishTry.Cancel(message.Delivery.Id, tryNumber, nowUtc));
    }

    private IReadOnlyList<MessageCount> Count(TrafficQuery query, TenantKey? tenant) =>
        MessageCount.Of(
            ReadEach(query.IncludeTest ? _roots : [_root], query.Status is { } status ? [status] : Enum.GetValues<DeliveryStatus>())
                .Select(static file => file.Message)
                .Where(message => (tenant is null || message.Tenant == tenant.Value.Tenant) && query.Matches(message.Delivery, message.Flags))
                .Select(static message => (message.Type, (ChannelId?)message.Channel, message.Delivery, message.Flags)));

    private int Purge(DateTime finishedBeforeUtc, int maxCount)
    {
        (string Root, string Path, OutgoingMessage Message)[] purged =
        [
            .. ReadEach(_roots, MessageFiles.FinishedStatuses)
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

    /// <summary>Reads each readable message file of the given statuses in the channel folders of the roots (D167).</summary>
    private IEnumerable<(string Root, string Path, OutgoingMessage Message)> ReadEach(
        IEnumerable<string> roots, IEnumerable<DeliveryStatus> statuses) =>
        from root in roots
        from folder in Directory.Exists(root) ? Directory.EnumerateDirectories(root) : []
        from file in MessageFiles.ReadEach(MessageFiles.FilesOf(folder, statuses), content => _json.DeserializeOutgoing(content))
        select (root, file.Path, file.Message);

    private int ReleaseEach(IReadOnlyList<OutgoingMessage> messages, DateTime nowUtc)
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

    private bool TryRelease(OutgoingMessage message, DateTime nowUtc)
    {
        if (MessageFiles.Find(ChannelFolder(RootOf(message.Flags), message.Channel), MessageFiles.KeyOf(message.Delivery.Id, tenant: null))
            is not { } path)
        {
            return false;
        }

        try
        {
            var oldContent = File.ReadAllBytes(path);
            var stored = _json.DeserializeOutgoing(oldContent);
            if (stored.IsFailure || stored.Value.Delivery.ReleasedAt(message.Delivery.LeaseUntilUtc, nowUtc) is not { } delivery
                || OutboxFile.Write(_json, stored.Value with { Delivery = delivery }, oldContent, newTry: null) is not { IsSuccess: true } content)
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

    private Failure? RecordTry(OutgoingMessage message, PublishTry publishTry, DateTime? nextTryAtUtc)
    {
        var path = MessageFiles.Find(ChannelFolder(RootOf(message.Flags), message.Channel), MessageFiles.KeyOf(message.Delivery.Id, tenant: null));
        if (path is null)
        {
            return new Failure(FailureTypes.NotFound, $"The outbox has no outgoing message with the id {message.Delivery.Id}.");
        }

        var oldContent = File.ReadAllBytes(path);
        var stored = _json.DeserializeOutgoing(oldContent).InFile(RootPath, path);
        if (stored.IsFailure || stored.Value.Delivery.TryCount != publishTry.TryNumber - 1)
        {
            return stored.Failure;
        }

        var changed = stored.Value with { Delivery = AfterTry(stored.Value.Delivery, publishTry, nextTryAtUtc) };
        var content = OutboxFile.Write(_json, changed, oldContent, publishTry);
        if (content.IsSuccess)
        {
            MessageFiles.Replace(path, changed.Delivery, content.Value);
        }

        return content.Failure;
    }

    private Failure? Add(TenantKey key, IReadOnlyList<OutgoingMessage> messages)
    {
        ArgumentNullException.ThrowIfNull(messages);
        if (messages.Any(message => message.Tenant != key.Tenant))
        {
            return new Failure(FailureTypes.ValidationFailed, "The tenant of each outgoing message must be the tenant of the store key. Add the messages through the store of their tenant.");
        }

        return FileFailures.Run(RootPath, () =>
        {
            foreach (var message in messages)
            {
                var content = OutboxFile.Write(_json, message, oldContent: null, newTry: null);
                if (content.IsFailure)
                {
                    return content.Failure;
                }

                var root = RootOf(message.Flags);
                _files.Add(
                    MessageFiles.MarkerOf(root, message.Tenant, message.Delivery.Id), ChannelFolder(root, message.Channel),
                    message.Delivery, MessageFiles.KeyOf(message.Delivery.Id, tenant: null), content.Value);
            }

            return null;
        });
    }

    private ChannelState? LatestStateOf(ChannelId channel) =>
        StateFilesOf(ChannelFolder(_root, channel)).LastOrDefault() is { } path ? ReadStateFile(path) : null;

    /// <summary>Adds a state row as a new file of its version. A stored version keeps its file, and gives false.</summary>
    private bool TryAddState(ChannelState row) =>
        MessageFiles.TryCreate(
            Path.Combine(ChannelFolder(_root, row.Channel), _statesFolderName, string.Create(CultureInfo.InvariantCulture, $"{row.Version:D10}.json")),
            VersionedFile.Write(row, FileStoreJsonContext.Default.ChannelState));

    /// <summary>
    /// Moves the next check time of the latest state row while it holds the lock file <c>states/check.lock</c> of the
    /// channel, so of two parallel callers only one can start the check. It writes the row through a temporary file and a
    /// rename, so a crash never leaves half a row (D-5). A caller that cannot take the lock or open the row does not start the
    /// check.
    /// </summary>
    private bool TryMoveNextCheck(ChannelId channel, DateTime nowUtc, DateTime nextCheckAtUtc)
    {
        var folder = ChannelFolder(_root, channel);
        if (StateFilesOf(folder).LastOrDefault() is not { } path
            || MessageFiles.TryLock(Path.Combine(folder, _statesFolderName, _checkLockName)) is not { } checkLock)
        {
            return false;
        }

        using (checkLock)
        {
            if (StateFileOrNull(path) is not { } latest
                || latest is not { Kind: ChannelStateKind.Down, Reason: ChannelDownReason.Errors } || latest.NextCheckAtUtc > nowUtc)
            {
                return false;
            }

            MessageFiles.Overwrite(path, VersionedFile.Write(latest with { NextCheckAtUtc = nextCheckAtUtc }, FileStoreJsonContext.Default.ChannelState));
            return true;
        }
    }

    /// <summary>Reads a state file, or gives null when another caller holds it open with no sharing.</summary>
    private ChannelState? StateFileOrNull(string path)
    {
        try
        {
            return ReadStateFile(path);
        }
        catch (IOException)
        {
            return null;
        }
    }

    private static string ChannelFolder(string root, ChannelId channel) => Path.Combine(root, FileNames.Escape(channel.Name));

    private IEnumerable<string> ChannelFolders() => Directory.Exists(_root) ? Directory.EnumerateDirectories(_root) : [];

    private string RootOf(MessageFlags flags) => flags.HasFlag(MessageFlags.Test) ? _testRoot : _root;

    /// <summary>The state files of a channel folder in the order of their versions.</summary>
    private static IEnumerable<string> StateFilesOf(string channelFolder)
    {
        var folder = Path.Combine(channelFolder, _statesFolderName);
        return Directory.Exists(folder)
            ? Directory.EnumerateFiles(folder).Where(static path => path.EndsWith(".json", StringComparison.Ordinal)).Order(StringComparer.Ordinal)
            : [];
    }

    /// <summary>
    /// Reads a state file with a share of delete. Windows renames a file through a handle with delete access, so a reader
    /// that does not share delete fails on the file that a parallel <see cref="TryAddState"/> just named.
    /// </summary>
    private ChannelState ReadStateFile(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        return VersionedFile.Read(stream, FileStoreJsonContext.Default.ChannelState, RootPath, path);
    }

    private static OutgoingMessage Leased(OutgoingMessage message, DateTime leaseUntilUtc) =>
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

    private static DeliveryState AfterTry(DeliveryState delivery, PublishTry publishTry, DateTime? nextTryAtUtc)
    {
        var status = publishTry.StatusAfter(nextTryAtUtc);
        return delivery with
        {
            Status = status,
            TryCount = publishTry.TryNumber,
            LastTryAtUtc = publishTry.FinishedAtUtc,
            NextTryAtUtc = status == DeliveryStatus.Pending ? nextTryAtUtc!.Value : delivery.NextTryAtUtc,
            LeaseUntilUtc = null,
            LastError = publishTry.ErrorText(),
        };
    }

    private sealed class TenantStore(FileSystemOutboxStore store, TenantKey key) : IOutboxStore
    {
        public ValueTask<Failure?> AddAsync(IReadOnlyList<OutgoingMessage> messages, CancellationToken ct) =>
            ValueTask.FromResult(store.Add(key, messages));

        public ValueTask<FailureOr<MessagePage<OutgoingMessageSummary>>> QueryAsync(OutboxQuery query, CancellationToken ct) =>
            ValueTask.FromResult(FileFailures.Run(store.RootPath, () => FailureOr<MessagePage<OutgoingMessageSummary>>.ForValue(store.Query(key, query))));

        public ValueTask<FailureOr<OutgoingMessageHistory?>> GetAsync(Guid id, CancellationToken ct) =>
            ValueTask.FromResult(FileFailures.Run(store.RootPath, () => store.Get(key, id)));

        public ValueTask<FailureOr<IReadOnlyList<MessageCount>>> CountAsync(TrafficQuery query, CancellationToken ct)
        {
            ArgumentNullException.ThrowIfNull(query);
            return ValueTask.FromResult(FileFailures.Run(store.RootPath, () => FailureOr<IReadOnlyList<MessageCount>>.ForValue(store.Count(query, key))));
        }

        public ValueTask<FailureOr<int>> RetryAsync(IReadOnlyList<Guid> ids, DateTime nowUtc, int addedTries, CancellationToken ct) =>
            ValueTask.FromResult(FileFailures.Run(store.RootPath, () => FailureOr<int>.ForValue(
                store.Change(key, ids, message => Retried(message, nowUtc, addedTries)))));

        public ValueTask<FailureOr<int>> CancelAsync(IReadOnlyList<Guid> ids, DateTime nowUtc, CancellationToken ct) =>
            ValueTask.FromResult(FileFailures.Run(store.RootPath, () => FailureOr<int>.ForValue(store.Change(key, ids, message => Cancelled(message, nowUtc)))));
    }
}
