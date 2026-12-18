using System.Text.Json;
using MsgHatch.Data.FileSystem;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Subscriptions.Data.FileSystem;

/// <summary>
/// The subscription store in JSON files (section 4.5, D78, D97): the file
/// <c>{RootPath}/subscriptions/{tenantFolder}/{MessageType}/{level}/{ownerId}/{id}.json</c> for each subscription. The
/// store of one tenant key reads and writes only the folder of its tenant. A file lock on the owner folder serializes the
/// changes of one owner, and a change while another caller holds that lock gives <see cref="FailureTypes.Unavailable"/>. It is
/// thread-safe.
/// </summary>
// ponytail: one file for each subscription and a folder lock suit small subscription sets, use a database store for many owners
public sealed class FileSystemSubscriptionStore : ISubscriptionStore
{
    private const string _jsonPattern = "*.json";
    private const string _lockFile = ".lock";

    private readonly TenantId? _tenant;
    private readonly string _tenantFolder;
    private readonly ChannelSettingsJson _settingsJson;

    /// <summary>Makes the store of one tenant key on a root folder.</summary>
    /// <param name="rootPath">The root folder of the file stores. The subscriptions are under <c>{RootPath}/subscriptions</c>.</param>
    /// <param name="key">The tenant key of the store.</param>
    /// <param name="settingsJson">The JSON of the channel settings.</param>
    public FileSystemSubscriptionStore(string rootPath, TenantKey key, ChannelSettingsJson settingsJson)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootPath);
        ArgumentNullException.ThrowIfNull(settingsJson);
        RootPath = rootPath;
        _tenant = key.Tenant;
        _tenantFolder = key.Tenant is { } tenant
            ? Path.Combine(rootPath, "subscriptions", "tenants", FileNames.Escape(tenant.Value))
            : Path.Combine(rootPath, "subscriptions", "no-tenant");
        _settingsJson = settingsJson;
    }

    /// <summary>The root folder of the file stores.</summary>
    public string RootPath { get; }

    /// <inheritdoc />
    public ValueTask<FailureOr<IReadOnlyList<Subscription>>> FindForDeliveryAsync(
        MessageType type, IReadOnlyList<CompanyId> companies, IReadOnlyList<UserId> users, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(companies);
        ArgumentNullException.ThrowIfNull(users);
        IEnumerable<SubscriptionOwner> owners =
        [
            SubscriptionOwner.Default,
            .. companies.Select(SubscriptionOwner.ForCompany),
            .. users.Select(SubscriptionOwner.ForUser),
        ];
        return ValueTask.FromResult(Read(owners.Distinct().SelectMany(owner => FilesOf(OwnerFolder(type, owner))), subscription => subscription.Type == type));
    }

    /// <inheritdoc />
    public ValueTask<FailureOr<SubscriptionPage>> QueryAsync(SubscriptionQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        return ValueTask.FromResult(Read(FilesOf(_tenantFolder, SearchOption.AllDirectories), query.Matches)
            .ThenIfSuccess(matching => FailureOr<SubscriptionPage>.ForValue(SubscriptionPage.Of(matching, query))));
    }

    /// <inheritdoc />
    public ValueTask<FailureOr<IReadOnlyList<SubscriptionCount>>> CountAsync(SubscriptionQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        return ValueTask.FromResult(Read(FilesOf(_tenantFolder, SearchOption.AllDirectories), query.Matches)
            .ThenIfSuccess(static matching => FailureOr<IReadOnlyList<SubscriptionCount>>.ForValue(SubscriptionCount.Of(matching))));
    }

    /// <inheritdoc />
    public ValueTask<FailureOr<Subscription?>> GetAsync(Guid id, CancellationToken ct) =>
        ValueTask.FromResult(FileFailures.Run<Subscription?>(RootPath, () =>
        {
            if (FileOf(id) is not { } path)
            {
                return FailureOr<Subscription?>.ForValue(null);
            }

            var subscription = ReadFile(path);
            return subscription.IsFailure ? subscription.Failure! : subscription.Value;
        }));

    /// <inheritdoc />
    public ValueTask<Failure?> AddAsync(Subscription subscription, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(subscription);
        return ValueTask.FromResult(ChangeOwner(subscription, () =>
            ConflictsWithASubscriptionOfTheOwner(subscription) ? ConflictWithTheOwner(subscription) : Write(subscription)));
    }

    /// <inheritdoc />
    public ValueTask<Failure?> UpdateAsync(Subscription subscription, int expectedRevision, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(subscription);
        return ValueTask.FromResult(ChangeOwner(subscription, () => FileOf(subscription.Id) is { } path
            ? Replace(path, subscription, expectedRevision)
            : new Failure(FailureTypes.NotFound, $"The store has no subscription with the id {subscription.Id}.")));
    }

    /// <inheritdoc />
    public ValueTask<Failure?> DeleteAsync(Guid id, CancellationToken ct) =>
        ValueTask.FromResult(FileFailures.Run(RootPath, () =>
        {
            if (FileOf(id) is { } path)
            {
                using var ownerLock = LockFolder(Path.GetDirectoryName(path)!);
                File.Delete(path);
            }

            return null;
        }));

    private Failure? Replace(string path, Subscription subscription, int expectedRevision)
    {
        var stored = ReadFile(path);
        Failure? error =
            stored.IsFailure ? stored.Failure
            : stored.Value.Revision != expectedRevision
                ? new Failure(FailureTypes.Conflict, $"The stored revision of subscription {subscription.Id} is {stored.Value.Revision}, not the expected {expectedRevision}. Read the subscription again.")
            : ConflictsWithASubscriptionOfTheOwner(subscription) ? ConflictWithTheOwner(subscription)
            : Write(subscription);
        if (error is null && !string.Equals(path, PathOf(subscription), StringComparison.Ordinal))
        {
            File.Delete(path);
        }

        return error;
    }

    private Failure? ChangeOwner(Subscription subscription, Func<Failure?> change) =>
        FileFailures.Run(RootPath, () =>
        {
            FileFailures.ThrowIfANameIsTooLong(PathOf(subscription));
            using var ownerLock = LockFolder(OwnerFolder(subscription.Type, subscription.Owner));
            return change();
        });

    private FailureOr<IReadOnlyList<Subscription>> Read(IEnumerable<string> files, Func<Subscription, bool> match) =>
        FileFailures.Run<IReadOnlyList<Subscription>>(RootPath, () =>
        {
            var subscriptions = new List<Subscription>();
            foreach (var path in files)
            {
                var subscription = ReadFile(path);
                if (subscription.IsFailure)
                {
                    return subscription.Failure!;
                }

                if (match(subscription.Value))
                {
                    subscriptions.Add(subscription.Value);
                }
            }

            return subscriptions;
        });

    private FailureOr<Subscription> ReadFile(string path)
    {
        try
        {
            return FileFailures.ReadJson(RootPath, path, () => ReadDocument(path).ToSubscription(_settingsJson)).InFile(RootPath, path);
        }
        catch (ArgumentException exception)
        {
            return FileFailures.InFile(new Failure(FailureTypes.SerializationFailed, exception.Message, exception), RootPath, path);
        }
    }

    private Failure? Write(Subscription subscription)
    {
        var file = SubscriptionFile.From(subscription, _tenant, _settingsJson);
        if (file.IsFailure)
        {
            return file.Failure;
        }

        MessageFiles.Overwrite(PathOf(subscription), JsonSerializer.SerializeToUtf8Bytes(file.Value, SubscriptionFileJson.Default.SubscriptionFile));
        return null;
    }

    /// <summary>The rules 2.4.1 to 2.4.3 of the subscription domain, under the lock of the owner folder (D385).</summary>
    private bool ConflictsWithASubscriptionOfTheOwner(Subscription subscription) =>
        FilesOf(OwnerFolder(subscription.Type, subscription.Owner))
            .Select(path => FileFailures.ReadJson(RootPath, path, () => ReadDocument(path)))
            .Any(stored => stored.Id != subscription.Id && ConflictsWith(stored, subscription));

    private static bool ConflictsWith(SubscriptionFile stored, Subscription subscription) =>
        (string.Equals(stored.Channel, subscription.Channel?.Name, StringComparison.Ordinal) && stored.Recipients.Kind == subscription.Recipients.Kind)
        || (IsOptOutForAllChannels(subscription.Kind, subscription.Channel?.Name) && stored.Recipients.Kind == RecipientKind.ScopeUsers)
        || (subscription.Recipients.Kind == RecipientKind.ScopeUsers && IsOptOutForAllChannels(stored.Kind, stored.Channel));

    private static bool IsOptOutForAllChannels(SubscriptionKind kind, string? channel) => kind == SubscriptionKind.OptOut && channel is null;

    private static SubscriptionFile ReadDocument(string path) =>
        JsonSerializer.Deserialize(File.ReadAllBytes(path), SubscriptionFileJson.Default.SubscriptionFile)
        ?? throw new JsonException("A subscription file must hold a JSON object, not the JSON null.");

    private static Failure ConflictWithTheOwner(Subscription subscription) =>
        new(FailureTypes.Conflict, $"The change of subscription {subscription.Id} conflicts with a stored subscription of the owner for the message type {subscription.Type.Name} (rules 2.4.1 to 2.4.3).");

    private string? FileOf(Guid id) => FilesOf(_tenantFolder, SearchOption.AllDirectories, $"{id:D}.json").FirstOrDefault();

    private string PathOf(Subscription subscription) =>
        Path.Combine(OwnerFolder(subscription.Type, subscription.Owner), $"{subscription.Id:D}.json");

    private string OwnerFolder(MessageType type, SubscriptionOwner owner) => owner.Level switch
    {
        SubscriptionLevel.Default => Path.Combine(_tenantFolder, FileNames.Escape(type.Name), "default", "default"),
        SubscriptionLevel.Company => Path.Combine(_tenantFolder, FileNames.Escape(type.Name), "company", FileNames.Escape(owner.Company!.Value.Value)),
        _ => Path.Combine(_tenantFolder, FileNames.Escape(type.Name), "user", FileNames.Escape(owner.User!.Value.Value)),
    };

    private static IEnumerable<string> FilesOf(string folder, SearchOption search = SearchOption.TopDirectoryOnly, string pattern = _jsonPattern) =>
        Directory.Exists(folder) ? Directory.EnumerateFiles(folder, pattern, search) : [];

    private static FileStream LockFolder(string folder)
    {
        Directory.CreateDirectory(folder);
        return new FileStream(Path.Combine(folder, _lockFile), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    }
}
