using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Domain.Management;

/// <summary>
/// The stateless rules of a delivery request (section 4.19, D292). A rule that fails gives
/// <see cref="FailureTypes.ValidationFailed"/>. The rules need no store and no clock, so a client runs them before a call (D234).
/// The check that the finish time of a purge is not after the current time needs the clock of the server, so the delivery
/// manager runs it after the rules. Each time is UTC, so a time of the kind <see cref="DateTimeKind.Local"/> fails, and a
/// filter with the default of an id fails (D385).
/// </summary>
public static class DeliveryRules
{
    private const int _maxLimit = 500;
    private const int _maxIds = 1000;
    private const int _maxNoteLength = 500;
    private const int _maxPurgeCount = 10_000;

    /// <summary>Checks that the created times of a traffic query are not local times, and are in order.</summary>
    /// <param name="query">The query.</param>
    /// <returns>Null for a valid query, or the error of the first rule that fails.</returns>
    /// <exception cref="ArgumentNullException">The query is null.</exception>
    public static Failure? Check(TrafficQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return LocalTimeError(query.CreatedFromUtc, query.CreatedToUtc) ?? CheckRange(query.CreatedFromUtc, query.CreatedToUtc);
    }

    /// <summary>
    /// Checks the limit of a page of the inbox, the ids, the times, which are not local times and are in order, and the
    /// message type, which is not the default of its type.
    /// </summary>
    /// <param name="query">The query.</param>
    /// <returns>Null for a valid query, or the error of the first rule that fails.</returns>
    /// <exception cref="ArgumentNullException">The query is null.</exception>
    public static Failure? Check(InboxQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return CheckPage(query.Ids, query.CreatedFromUtc, query.CreatedToUtc, query.DueBeforeUtc, query.Limit)
            ?? (query.Type is { Name: null } ? DefaultId() : null);
    }

    /// <summary>
    /// Checks the limit of a page of the outbox, the ids, the times, which are not local times and are in order, and the
    /// message type and the channel, which are not the default of their type.
    /// </summary>
    /// <param name="query">The query.</param>
    /// <returns>Null for a valid query, or the error of the first rule that fails.</returns>
    /// <exception cref="ArgumentNullException">The query is null.</exception>
    public static Failure? Check(OutboxQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return CheckPage(query.Ids, query.CreatedFromUtc, query.CreatedToUtc, query.DueBeforeUtc, query.Limit)
            ?? (query is { Type.Name: null } or { Channel.Name: null } ? DefaultId() : null);
    }

    /// <summary>
    /// Checks the query of a retry or a cancel of the inbox: the rules of <see cref="Check(InboxQuery)"/>, and at least one
    /// filter, so that one call cannot change the whole store. The limit, the cursor, and the test flag are no filters.
    /// </summary>
    /// <param name="query">The query.</param>
    /// <returns>Null for a valid query, or the error of the first rule that fails.</returns>
    /// <exception cref="ArgumentNullException">The query is null.</exception>
    public static Failure? CheckBulkAction(InboxQuery query) =>
        Check(query)
        ?? (query is { Ids: null, Status: null, Type: null, CreatedFromUtc: null, CreatedToUtc: null, DueBeforeUtc: null } ? NoFilter() : null);

    /// <summary>
    /// Checks the query of a retry or a cancel of the outbox: the rules of <see cref="Check(OutboxQuery)"/>, and at least one
    /// filter, so that one call cannot change the whole store. The limit, the cursor, and the test flag are no filters.
    /// </summary>
    /// <param name="query">The query.</param>
    /// <returns>Null for a valid query, or the error of the first rule that fails.</returns>
    /// <exception cref="ArgumentNullException">The query is null.</exception>
    public static Failure? CheckBulkAction(OutboxQuery query) =>
        Check(query)
        ?? (query is
        {
            Ids: null, Status: null, Type: null, Channel: null, Target: null, SourceMessageId: null, CreatedFromUtc: null,
            CreatedToUtc: null, DueBeforeUtc: null,
        } ? NoFilter() : null);

    /// <summary>
    /// Checks an action on all tenants: a resume and a delete of the test data. A channel and the test data are global, so only
    /// the services of <see cref="TenantKey.None"/> change them (D106).
    /// </summary>
    /// <param name="key">The tenant key of the service.</param>
    /// <returns>Null for <see cref="TenantKey.None"/>, or the error.</returns>
    public static Failure? CheckGlobalAction(TenantKey key) =>
        key.Tenant is null ? null
        : Invalid(
            $"A change of a channel or of the registry, a delete of the test data, and a purge act on all tenants, so they must use the services of TenantKey.None (D106). These services have the tenant {key.Tenant?.Value}.");

    /// <summary>Checks a pause: an action on all tenants, with a note of at most 500 characters.</summary>
    /// <param name="key">The tenant key of the service.</param>
    /// <param name="note">The note, or null.</param>
    /// <returns>Null for a valid pause, or the error of the first rule that fails.</returns>
    public static Failure? CheckPause(TenantKey key, string? note) =>
        CheckGlobalAction(key)
        ?? (note is { Length: > _maxNoteLength } ? Invalid($"note must have at most {_maxNoteLength} characters. It has {note.Length}.") : null);

    /// <summary>
    /// Checks a purge: an action on all tenants, with a finish time that is not a local time and a maximum count of 1 to
    /// 10,000 (D484). A caller that wants to delete more messages repeats the purge. The delivery manager also checks that the
    /// finish time is not after the current time.
    /// </summary>
    /// <param name="key">The tenant key of the service.</param>
    /// <param name="finishedBeforeUtc">The finish time before which the purge deletes the messages.</param>
    /// <param name="maxCount">The maximum number of messages of each store, 1 to 10,000.</param>
    /// <returns>Null for a valid purge, or the error of the first rule that fails.</returns>
    public static Failure? CheckPurge(TenantKey key, DateTime finishedBeforeUtc, int maxCount) =>
        CheckGlobalAction(key) ?? LocalTimeError(finishedBeforeUtc)
        ?? (maxCount is < 1 or > _maxPurgeCount ? Invalid($"maxCount must be 1 to {_maxPurgeCount}. It is {maxCount}.") : null);

    /// <summary>Checks the position of an attachment of an outgoing message (D617): 0 or more.</summary>
    /// <param name="position">The position of the file in the attachments of the message.</param>
    /// <returns>Null for a valid position, or <see cref="FailureTypes.ValidationFailed"/>.</returns>
    public static Failure? CheckAttachmentPosition(int position) =>
        position < 0 ? Invalid($"position must be 0 or more. It is {position}.") : null;

    private static Failure? CheckPage(
        IReadOnlyList<Guid>? ids, DateTime? createdFromUtc, DateTime? createdToUtc, DateTime? dueBeforeUtc, int limit) =>
        limit is < 1 or > _maxLimit ? Invalid($"limit must be 1 to {_maxLimit}. It is {limit}.")
        : ids is { Count: 0 or > _maxIds } ? Invalid($"ids must have 1 to {_maxIds} ids, or be null for no id filter. It has {ids.Count}.")
        : LocalTimeError(createdFromUtc, createdToUtc, dueBeforeUtc) ?? CheckRange(createdFromUtc, createdToUtc);

    private static Failure? LocalTimeError(params ReadOnlySpan<DateTime?> times)
    {
        foreach (var time in times)
        {
            if (time?.Kind == DateTimeKind.Local)
            {
                return Invalid("Each time of the API must be UTC, so its kind must not be DateTimeKind.Local. Convert a local time with ToUniversalTime.");
            }
        }

        return null;
    }

    private static Failure DefaultId() =>
        Invalid("A filter of a message type or a channel must not be the default of its id type. Give null for no filter.");

    private static Failure? CheckRange(DateTime? createdFromUtc, DateTime? createdToUtc) =>
        createdFromUtc >= createdToUtc
            ? Invalid($"createdFromUtc must be before createdToUtc. It is {createdFromUtc:O}, and createdToUtc is {createdToUtc:O}.")
            : null;

    private static Failure NoFilter() =>
        Invalid("A retry or a cancel must have at least one filter, so that one call cannot change the whole store. The limit, the cursor, and the test flag are no filters.");

    private static Failure Invalid(string message) => new(FailureTypes.ValidationFailed, message);
}
