using System.Buffers.Binary;
using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MsgHatch.Data.EFCore;
using MsgHatch.Data.EFCore.Model;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Routing;

namespace MsgHatch.Subscriptions.Data.EFCore;

/// <summary>
/// The subscription store on EF Core (section 4.5, D78, D120): one row of the table <c>Subscription</c> for
/// each subscription, with its fields as columns and its channel settings as JSON (D149). The store of one tenant key
/// reads and writes only the rows of its tenant. A second subscription with the same owner, message type, channel, and
/// recipient kind, or with a stored id, gives <see cref="FailureTypes.Conflict"/>, and so do the rules 2.4.2 and 2.4.3 in a
/// serializable transaction with the write (D385). The unique index of the owner is on the
/// SHA-256 of these 7 key values, which the store calculates before each insert and each update (D327). Each operation makes its own context through
/// the pooled factory (D130).
/// </summary>
public sealed class EntityFrameworkSubscriptionStore : ISubscriptionStore
{
    private const string _default = nameof(SubscriptionLevel.Default);

    private const string _company = nameof(SubscriptionLevel.Company);

    private const string _user = nameof(SubscriptionLevel.User);

    private const string _optOut = nameof(SubscriptionKind.OptOut);

    private const string _scopeUsers = nameof(RecipientKind.ScopeUsers);

    private const int _triesOfAWrite = 5;

    private const int _shortestWaitMilliseconds = 10;

    private const int _longestWaitMilliseconds = 200;

    private const int _idsPerBatch = 1_000;

    /// <summary>
    /// One try of a write runs at a time in the process, for each store of each tenant and database (D539). On an empty
    /// or small table the serializable reads of all writers lock the same range, so overlapping tries always conflict, and
    /// a wait before a new try cannot drain many writers. The wait and the check after a failed try stay outside the gate.
    /// </summary>
    private static readonly SemaphoreSlim _oneTryAtATime = new(1, 1);

    private readonly StoreContexts<MsgHatchSubscriptionDbContext> _contexts;
    private readonly string _tenant;
    private readonly ChannelSettingsJson _settingsJson;
    private readonly TimeProvider _time;

    /// <summary>Makes the store of one tenant key on the contexts of a factory.</summary>
    /// <param name="contexts">The pooled factory of the contexts.</param>
    /// <param name="key">The tenant key of the store.</param>
    /// <param name="settingsJson">The JSON of the channel settings.</param>
    /// <param name="time">The clock of the wait before a new try of a write (D538).</param>
    /// <param name="classifiers">
    /// The exception classifiers of the host (D141, D322). The store asks them before the dialect and its built-in mapping.
    /// Null means none.
    /// </param>
    public EntityFrameworkSubscriptionStore(
        IDbContextFactory<MsgHatchSubscriptionDbContext> contexts, TenantKey key, ChannelSettingsJson settingsJson, TimeProvider time,
        IEnumerable<IExceptionClassifier<MsgHatchSubscriptionDbContext>>? classifiers = null)
    {
        ArgumentNullException.ThrowIfNull(contexts);
        ArgumentNullException.ThrowIfNull(settingsJson);
        ArgumentNullException.ThrowIfNull(time);
        _contexts = new StoreContexts<MsgHatchSubscriptionDbContext>(contexts, classifiers);
        _tenant = key.Tenant?.Value ?? string.Empty;
        _settingsJson = settingsJson;
        _time = time;
    }

    /// <inheritdoc />
    /// <remarks>
    /// The store reads the ids in batches of 1,000 ids of each list, because EF Core gives each id its own SQL parameter,
    /// and SQL Server allows at most 2,100 parameters in one command (E-8 of D385). Only the first batch reads the default
    /// level, so each subscription comes one time.
    /// </remarks>
    public async ValueTask<FailureOr<IReadOnlyList<Subscription>>> FindForDeliveryAsync(
        MessageType type, IReadOnlyList<CompanyId> companies, IReadOnlyList<UserId> users, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(companies);
        ArgumentNullException.ThrowIfNull(users);
        var companyBatches = Batches(companies.Select(static company => company.Value));
        var userBatches = Batches(users.Select(static user => user.Value));
        var found = new List<Subscription>();
        for (var batch = 0; batch < Math.Max(1, Math.Max(companyBatches.Length, userBatches.Length)); batch++)
        {
            var withDefault = batch == 0;
            var companyIds = BatchAt(companyBatches, batch);
            var userIds = BatchAt(userBatches, batch);
            var subscriptions = await ReadAllAsync(
                rows => rows.Where(row => row.MessageType == type.Name && ((withDefault && row.Level == _default)
                    || (row.Level == _company && companyIds.Contains(row.CompanyId))
                    || (row.Level == _user && userIds.Contains(row.UserId)))),
                ct);
            if (subscriptions.IsFailure)
            {
                return subscriptions.Failure;
            }

            found.AddRange(subscriptions.Value);
        }

        return found;
    }

    private static string[][] Batches(IEnumerable<string> ids) => [.. ids.Distinct(StringComparer.Ordinal).Chunk(_idsPerBatch)];

    private static string[] BatchAt(string[][] batches, int index) => index < batches.Length ? batches[index] : [];

    /// <inheritdoc />
    [SuppressMessage("Globalization", "CA1309", Justification = "EF Core translates string.Compare to SQL, where the binary collation compares ordinally.")]
    public async ValueTask<FailureOr<SubscriptionPage>> QueryAsync(SubscriptionQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var after = query.After?.ToString("D");
        var page = await ReadAllAsync(
            rows =>
            {
                rows = Filtered(rows, query);
                rows = after is null ? rows : rows.Where(row => string.Compare(row.Id, after) > 0);
                return rows.OrderBy(static row => row.Id).Take(query.Limit);
            },
            ct);
        return page.ThenIfSuccess(subscriptions => FailureOr<SubscriptionPage>.ForValue(SubscriptionPage.Of(subscriptions, query)));
    }

    /// <inheritdoc />
    public ValueTask<FailureOr<IReadOnlyList<SubscriptionCount>>> CountAsync(SubscriptionQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        return _contexts.RunAsync<IReadOnlyList<SubscriptionCount>>(
            async context =>
            {
                var groups = await Filtered(Rows(context), query)
                    .GroupBy(static row => new { row.MessageType, row.Level })
                    .Select(static group => new { group.Key.MessageType, group.Key.Level, Count = group.Count() })
                    .ToListAsync(ct);
                return FailureOr<IReadOnlyList<SubscriptionCount>>.ForValue([
                    .. groups.Select(static group => new SubscriptionCount(
                        new MessageType(group.MessageType), Enum.Parse<SubscriptionLevel>(group.Level), group.Count)),
                ]);
            },
            ct);
    }

    /// <inheritdoc />
    public ValueTask<FailureOr<Subscription?>> GetAsync(Guid id, CancellationToken ct)
    {
        var text = id.ToString("D");
        return _contexts.RunAsync<Subscription?>(
            async context =>
                await Rows(context).FirstOrDefaultAsync(row => row.Id == text, ct) is { } row
                    ? Read(row).ThenIfSuccess(static subscription => FailureOr<Subscription?>.ForValue(subscription))
                    : FailureOr<Subscription?>.ForValue(null),
            ct);
    }

    /// <inheritdoc />
    public ValueTask<Failure?> AddAsync(Subscription subscription, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(subscription);
        var row = RowOf(subscription);
        return row.IsFailure
            ? ValueTask.FromResult<Failure?>(row.Failure)
            : _contexts.RunAsync(
                context => WriteInATransactionAsync(
                    context,
                    row.Value,
                    isNew: true,
                    async () =>
                    {
                        if (await BreaksARuleAsync(context, row.Value, isNew: true, ct))
                        {
                            return ConflictWithTheOwner(row.Value);
                        }

                        context.Subscriptions.Add(row.Value);
                        await context.SaveChangesAsync(ct);
                        return null;
                    },
                    ct),
                ct);
    }

    /// <inheritdoc />
    public ValueTask<Failure?> UpdateAsync(Subscription subscription, int expectedRevision, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(subscription);
        var row = RowOf(subscription);
        return row.IsFailure ? ValueTask.FromResult<Failure?>(row.Failure) : UpdateAsync(row.Value, expectedRevision, ct);
    }

    /// <inheritdoc />
    public ValueTask<Failure?> DeleteAsync(Guid id, CancellationToken ct)
    {
        var text = id.ToString("D");
        return _contexts.RunAsync(
            async context =>
            {
                await context.Subscriptions.Where(row => row.TenantId == _tenant && row.Id == text).ExecuteDeleteAsync(ct);
                return (Failure?)null;
            },
            ct);
    }

    private ValueTask<Failure?> UpdateAsync(SubscriptionRow changed, int expectedRevision, CancellationToken ct) =>
        _contexts.RunAsync(
            context => WriteInATransactionAsync(
                context,
                changed,
                isNew: false,
                async () =>
                {
                    var updated = await Rows(context).Where(row => row.Id == changed.Id && row.Revision == expectedRevision).ExecuteUpdateAsync(
                        set => set
                            .SetProperty(static row => row.Revision, changed.Revision)
                            .SetProperty(static row => row.Level, changed.Level)
                            .SetProperty(static row => row.CompanyId, changed.CompanyId)
                            .SetProperty(static row => row.UserId, changed.UserId)
                            .SetProperty(static row => row.MessageType, changed.MessageType)
                            .SetProperty(static row => row.Kind, changed.Kind)
                            .SetProperty(static row => row.Channel, changed.Channel)
                            .SetProperty(static row => row.SettingsType, changed.SettingsType)
                            .SetProperty(static row => row.SettingsVersion, changed.SettingsVersion)
                            .SetProperty(static row => row.Settings, changed.Settings)
                            .SetProperty(static row => row.Recipients, changed.Recipients)
                            .SetProperty(static row => row.OwnerKey, changed.OwnerKey)
                            .SetProperty(static row => row.NamedUsers, changed.NamedUsers)
                            .SetProperty(static row => row.Mandatory, changed.Mandatory)
                            .SetProperty(static row => row.CreatedAtUtc, changed.CreatedAtUtc)
                            .SetProperty(static row => row.LastModifiedAtUtc, changed.LastModifiedAtUtc),
                        ct);
                    return updated == 0 ? await IsStoredAsync(context, changed.Id, ct)
                        ? new Failure(FailureTypes.Conflict, $"The stored revision of subscription {changed.Id} is not the expected {expectedRevision}. Read the subscription again.")
                        : new Failure(FailureTypes.NotFound, $"The store has no subscription with the id {changed.Id}.")
                        : await HasAnOptOutConflictAsync(context, changed, ct) ? ConflictWithTheOwner(changed) : null;
                },
                ct),
            ct);

    /// <summary>
    /// Runs a write with its check of the rules 2.4.1 to 2.4.3 in one serializable transaction, so two parallel writes of
    /// one owner cannot break the rules (D385). The transaction commits only when the write gives no error. Of two parallel
    /// transactions, the database can end one with a deadlock, a serialization failure, or a unique key violation, also
    /// when the execution strategy of the provider puts the error into an <see cref="InvalidOperationException"/>. The
    /// store then checks the rules again, and gives <see cref="FailureTypes.Conflict"/> for the row of the other write, or tries
    /// the write again, at most <see cref="_triesOfAWrite"/> times, after a random wait of 10 to 200 milliseconds before each
    /// new try (D523). Each try runs in the gate of <see cref="_oneTryAtATime"/> (D539). A failure before the transaction
    /// starts, for example a failed open, ends the write at once.
    /// </summary>
    private async ValueTask<Failure?> WriteInATransactionAsync(
        MsgHatchSubscriptionDbContext context, SubscriptionRow row, bool isNew, Func<ValueTask<Failure?>> write, CancellationToken ct)
    {
        for (var tryNumber = 1; ; tryNumber++)
        {
            var started = false;
            try
            {
                return await RunInTheGateAsync(
                    () => context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
                    {
                        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
                        started = true;
                        var error = await write();
                        if (error is null)
                        {
                            await transaction.CommitAsync(ct);
                        }

                        return error;
                    }),
                    ct);
            }
            catch (Exception exception) when (started && IsADatabaseError(exception))
            {
                context.ChangeTracker.Clear();
                if (await BreaksARuleAfterAFailedTryAsync(context, row, isNew, ct))
                {
                    return ConflictWithTheOwner(row);
                }

                if (tryNumber == _triesOfAWrite)
                {
                    throw;
                }

                await WaitBeforeANewTryAsync(ct);
            }
        }
    }

    private static async Task<T> RunInTheGateAsync<T>(Func<Task<T>> run, CancellationToken ct)
    {
        await _oneTryAtATime.WaitAsync(ct);
        try
        {
            return await run();
        }
        finally
        {
            _oneTryAtATime.Release();
        }
    }

    private Task WaitBeforeANewTryAsync(CancellationToken ct) =>
        Task.Delay(TimeSpan.FromMilliseconds(Random.Shared.Next(_shortestWaitMilliseconds, _longestWaitMilliseconds + 1)), _time, ct);

    private static bool IsADatabaseError(Exception exception) =>
        exception is DbException or DbUpdateException or InvalidOperationException { InnerException: DbException or DbUpdateException };

    /// <summary>A database error of the check is a failed try too: the check then says no, and the write tries again.</summary>
    private static async Task<bool> BreaksARuleAfterAFailedTryAsync(MsgHatchSubscriptionDbContext context, SubscriptionRow row, bool isNew, CancellationToken ct)
    {
        try
        {
            return await BreaksARuleAsync(context, row, isNew, ct);
        }
        catch (Exception exception) when (IsADatabaseError(exception))
        {
            return false;
        }
    }

    private static async Task<bool> BreaksARuleAsync(MsgHatchSubscriptionDbContext context, SubscriptionRow row, bool isNew, CancellationToken ct) =>
        (isNew && await IdIsStoredAsync(context, row, ct)) || await OwnerIsTakenAsync(context, row, ct) || await HasAnOptOutConflictAsync(context, row, ct);

    private static IQueryable<SubscriptionRow> Filtered(IQueryable<SubscriptionRow> rows, SubscriptionQuery query)
    {
        var level = query.Level?.ToString();
        var kind = query.Kind?.ToString();
        rows = query.Type is { } type ? rows.Where(row => row.MessageType == type.Name) : rows;
        rows = query.Company is { } company ? rows.Where(row => row.CompanyId == company.Value) : rows;
        rows = query.User is { } user ? rows.Where(row => row.UserId == user.Value) : rows;
        rows = level is null ? rows : rows.Where(row => row.Level == level);
        rows = kind is null ? rows : rows.Where(row => row.Kind == kind);
        rows = query.Channel is { } channel ? rows.Where(row => row.Channel == channel.Name) : rows;
        return query.Mandatory is { } mandatory ? rows.Where(row => row.Mandatory == mandatory) : rows;
    }

    private IQueryable<SubscriptionRow> Rows(MsgHatchSubscriptionDbContext context) =>
        context.Subscriptions.AsNoTracking().Where(row => row.TenantId == _tenant);

    private Task<bool> IsStoredAsync(MsgHatchSubscriptionDbContext context, string id, CancellationToken ct) =>
        Rows(context).AnyAsync(row => row.Id == id, ct);

    /// <summary>Whether a row of any tenant has the id of a new row. One seek on the primary key.</summary>
    private static Task<bool> IdIsStoredAsync(MsgHatchSubscriptionDbContext context, SubscriptionRow row, CancellationToken ct) =>
        context.Subscriptions.AsNoTracking().AnyAsync(stored => stored.Id == row.Id, ct);

    /// <summary>
    /// Whether another row has the owner, message type, channel, and recipient kind of the row (rule 2.4.1). One seek on
    /// the unique index of the owner key.
    /// </summary>
    private static Task<bool> OwnerIsTakenAsync(MsgHatchSubscriptionDbContext context, SubscriptionRow row, CancellationToken ct) =>
        context.Subscriptions.AsNoTracking().AnyAsync(stored => stored.OwnerKey == row.OwnerKey && stored.Id != row.Id, ct);

    /// <summary>
    /// Whether another row of the owner and the message type breaks the rule 2.4.2 or 2.4.3 with the row: an opt-out for all
    /// channels and a subscription for the scope users.
    /// </summary>
    private static Task<bool> HasAnOptOutConflictAsync(MsgHatchSubscriptionDbContext context, SubscriptionRow row, CancellationToken ct)
    {
        var isOptOutForAllChannels = row.Kind == _optOut && row.Channel.Length == 0;
        var isForTheScopeUsers = row.Recipients == _scopeUsers;
        return context.Subscriptions.AsNoTracking().AnyAsync(
            stored => stored.TenantId == row.TenantId && stored.MessageType == row.MessageType && stored.Level == row.Level
                && stored.CompanyId == row.CompanyId && stored.UserId == row.UserId && stored.Id != row.Id
                && ((isOptOutForAllChannels && stored.Recipients == _scopeUsers)
                    || (isForTheScopeUsers && stored.Kind == _optOut && stored.Channel == string.Empty)),
            ct);
    }

    private ValueTask<FailureOr<IReadOnlyList<Subscription>>> ReadAllAsync(
        Func<IQueryable<SubscriptionRow>, IQueryable<SubscriptionRow>> filter, CancellationToken ct) =>
        _contexts.RunAsync<IReadOnlyList<Subscription>>(
            async context =>
            {
                var rows = await filter(Rows(context)).ToListAsync(ct);
                var subscriptions = new List<Subscription>(rows.Count);
                foreach (var row in rows)
                {
                    var subscription = Read(row);
                    if (subscription.IsFailure)
                    {
                        return subscription.Failure!;
                    }

                    subscriptions.Add(subscription.Value);
                }

                return subscriptions;
            },
            ct);

    private FailureOr<SubscriptionRow> RowOf(Subscription subscription)
    {
        SerializedSettings? settings = null;
        if (subscription.Settings is { } value)
        {
            var serialized = _settingsJson.Serialize(subscription.Channel.GetValueOrDefault(), value);
            if (serialized.IsFailure)
            {
                return serialized.Failure!;
            }

            settings = serialized.Value;
        }

        var row = new SubscriptionRow
        {
            Id = subscription.Id.ToString("D"),
            Revision = subscription.Revision,
            TenantId = _tenant,
            Level = subscription.Owner.Level.ToString(),
            CompanyId = subscription.Owner.Company?.Value ?? string.Empty,
            UserId = subscription.Owner.User?.Value ?? string.Empty,
            MessageType = subscription.Type.Name,
            Kind = subscription.Kind.ToString(),
            Channel = subscription.Channel?.Name ?? string.Empty,
            SettingsType = settings?.ContentType,
            SettingsVersion = settings?.Version,
            Settings = settings?.Json,
            Recipients = subscription.Recipients.Kind.ToString(),
            NamedUsers = subscription.Recipients.Kind == RecipientKind.NamedUsers
                ? JsonSerializer.Serialize([.. subscription.Recipients.Users.Select(static user => user.Value)], IdsJson.Default.IReadOnlyListString)
                : null,
            Mandatory = subscription.Mandatory,
            CreatedAtUtc = subscription.CreatedAtUtc,
            LastModifiedAtUtc = subscription.LastModifiedAtUtc,
        };
        row.OwnerKey = OwnerKeyOf(row);
        return row;
    }

    /// <summary>
    /// The SHA-256 of the 7 key values of a row (D327). Each value goes into the hash as its UTF-8 byte count, a 32-bit
    /// integer in little-endian order, and then its UTF-8 bytes, so two different keys never give the same input, also when
    /// they differ only at the border of two values.
    /// </summary>
    private static byte[] OwnerKeyOf(SubscriptionRow row)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Span<byte> byteCount = stackalloc byte[sizeof(int)];
        foreach (var value in (ReadOnlySpan<string>)[row.TenantId, row.MessageType, row.Level, row.CompanyId, row.UserId, row.Channel, row.Recipients])
        {
            var bytes = Encoding.UTF8.GetBytes(value);
            BinaryPrimitives.WriteInt32LittleEndian(byteCount, bytes.Length);
            hash.AppendData(byteCount);
            hash.AppendData(bytes);
        }

        return hash.GetHashAndReset();
    }

    /// <exception cref="ArgumentException">A column has an invalid id, name, or enum value.</exception>
    /// <exception cref="FormatException">The id is not a <see cref="Guid"/>.</exception>
    /// <exception cref="JsonException">The column <c>NamedUsers</c> is not a JSON array of strings.</exception>
    private FailureOr<Subscription> Read(SubscriptionRow row)
    {
        ChannelSettings? settings = null;
        if (row.Settings is { } json)
        {
            var read = _settingsJson.Deserialize(row.SettingsType ?? string.Empty, row.SettingsVersion ?? 0, json);
            if (read.IsFailure)
            {
                return read.Failure!;
            }

            settings = read.Value;
        }

        return new Subscription(
            Guid.Parse(row.Id),
            row.Revision,
            OwnerOf(Enum.Parse<SubscriptionLevel>(row.Level), row.CompanyId, row.UserId),
            new MessageType(row.MessageType),
            Enum.Parse<SubscriptionKind>(row.Kind),
            row.Channel.Length > 0 ? new ChannelId(row.Channel) : null,
            settings,
            RecipientsOf(Enum.Parse<RecipientKind>(row.Recipients), row.NamedUsers),
            row.Mandatory,
            row.CreatedAtUtc,
            row.LastModifiedAtUtc);
    }

    private static SubscriptionOwner OwnerOf(SubscriptionLevel level, string company, string user) => (level, company, user) switch
    {
        (SubscriptionLevel.Default, "", "") => SubscriptionOwner.Default,
        (SubscriptionLevel.Company, { Length: > 0 }, "") => SubscriptionOwner.ForCompany(new CompanyId(company)),
        (SubscriptionLevel.User, "", { Length: > 0 }) => SubscriptionOwner.ForUser(new UserId(user)),
        _ => throw new ArgumentException(
            $"A subscription owner must have the level Default, Company, or User, and only the id of its level: no id for Default, a company id for Company, and a user id for User. The row has the level {level}, {(company.Length > 0 ? "a" : "no")} company id, and {(user.Length > 0 ? "a" : "no")} user id."),
    };

    private static SubscriptionRecipients RecipientsOf(RecipientKind kind, string? namedUsers) => kind switch
    {
        RecipientKind.NamedUsers => SubscriptionRecipients.ForUsers(
            [.. JsonSerializer.Deserialize(namedUsers ?? "null", IdsJson.Default.IReadOnlyListString)!.Select(static user => new UserId(user))]),
        RecipientKind.Company => SubscriptionRecipients.Company,
        RecipientKind.Addresses => SubscriptionRecipients.Addresses,
        _ => SubscriptionRecipients.ScopeUsers,
    };

    private static Failure ConflictWithTheOwner(SubscriptionRow row) =>
        new(FailureTypes.Conflict, $"The change of subscription {row.Id} conflicts with a stored subscription of the owner for the message type {row.MessageType} (rules 2.4.1 to 2.4.3).");
}
