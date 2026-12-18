using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Management;
using MsgHatch.Domain.Routing;

namespace MsgHatch.Api.Contracts;

/// <summary>
/// The delivery state of a message in the bodies of the delivery API (D19, D550), with the members and the JSON names of
/// <see cref="DeliveryState"/>.
/// </summary>
public sealed record DeliveryStateBody
{
    /// <summary>The id of the message.</summary>
    public required Guid Id { get; init; }

    /// <summary>The status. A status that the client does not know has the value -1 (D549).</summary>
    public required DeliveryStatus Status { get; init; }

    /// <summary>The number of tries so far.</summary>
    public required int TryCount { get; init; }

    /// <summary>The maximum number of tries.</summary>
    public required int MaxTryCount { get; init; }

    /// <summary>The time when the message was made.</summary>
    public required DateTime CreatedAtUtc { get; init; }

    /// <summary>The finish time of the last try, or null.</summary>
    public required DateTime? LastTryAtUtc { get; init; }

    /// <summary>The time when the message is due.</summary>
    public required DateTime NextTryAtUtc { get; init; }

    /// <summary>The end of the lease of a claimed message, or null.</summary>
    public required DateTime? LeaseUntilUtc { get; init; }

    /// <summary>The expiry, or null for no expiry.</summary>
    public required DateTime? ExpiresAtUtc { get; init; }

    /// <summary>The text of the last error, or null.</summary>
    public required string? LastError { get; init; }

    /// <summary>The number of the claims of the message that no release gave back (D515).</summary>
    public int ClaimCount { get; init; }

    /// <summary>Gives the body of a delivery state (D228).</summary>
    /// <param name="state">The delivery state.</param>
    /// <returns>The body.</returns>
    public static DeliveryStateBody From(DeliveryState state) =>
        new()
        {
            Id = state.Id,
            Status = state.Status,
            TryCount = state.TryCount,
            MaxTryCount = state.MaxTryCount,
            CreatedAtUtc = state.CreatedAtUtc,
            LastTryAtUtc = state.LastTryAtUtc,
            NextTryAtUtc = state.NextTryAtUtc,
            LeaseUntilUtc = state.LeaseUntilUtc,
            ExpiresAtUtc = state.ExpiresAtUtc,
            LastError = state.LastError,
            ClaimCount = state.ClaimCount,
        };

    /// <summary>Gives the delivery state of the body.</summary>
    /// <returns>The delivery state.</returns>
    public DeliveryState ToState() =>
        new()
        {
            Id = Id,
            Status = Status,
            TryCount = TryCount,
            MaxTryCount = MaxTryCount,
            CreatedAtUtc = CreatedAtUtc,
            LastTryAtUtc = LastTryAtUtc,
            NextTryAtUtc = NextTryAtUtc,
            LeaseUntilUtc = LeaseUntilUtc,
            ExpiresAtUtc = ExpiresAtUtc,
            LastError = LastError,
            ClaimCount = ClaimCount,
        };
}

/// <summary>The delivery target of an outgoing message in the bodies of the delivery API (D550), with the members of <see cref="DeliveryTarget"/>.</summary>
public sealed record DeliveryTargetBody
{
    /// <summary>The kind of the target. A kind that the client does not know has the value -1 (D549).</summary>
    public required DeliveryTargetKind Kind { get; init; }

    /// <summary>The id of the target, which is empty for a tenant target.</summary>
    public required string Id { get; init; }

    /// <summary>Gives the body of a delivery target (D228).</summary>
    /// <param name="target">The delivery target.</param>
    /// <returns>The body.</returns>
    public static DeliveryTargetBody From(DeliveryTarget target) => new() { Kind = target.Kind, Id = target.Id };

    /// <summary>Gives the delivery target of the body.</summary>
    /// <returns>The delivery target.</returns>
    public DeliveryTarget ToTarget() => new(Kind, Id);
}

/// <summary>One try to publish an outgoing message in the body of <c>GET {prefix}/outbox/{id}</c> (D550), with the members of <see cref="PublishTry"/>.</summary>
public sealed record PublishTryBody
{
    /// <summary>The id of the outgoing message.</summary>
    public required Guid OutgoingMessageId { get; init; }

    /// <summary>The number of the try. The first try has the number 1.</summary>
    public required int TryNumber { get; init; }

    /// <summary>The start time of the try.</summary>
    public required DateTime StartedAtUtc { get; init; }

    /// <summary>The finish time of the try.</summary>
    public required DateTime FinishedAtUtc { get; init; }

    /// <summary>The outcome. An outcome that the client does not know has the value -1 (D549).</summary>
    public required PublishOutcome Outcome { get; init; }

    /// <summary>The message id of the provider for a success, or null.</summary>
    public required string? ProviderMessageId { get; init; }

    /// <summary>The code of the error type, or null.</summary>
    public required int? ErrorCode { get; init; }

    /// <summary>The name of the error type, or null.</summary>
    public required string? ErrorName { get; init; }

    /// <summary>The text of the error, or null.</summary>
    public required string? ErrorMessage { get; init; }

    /// <summary>The text of the reply of the provider for a success, with no status code, or null (D409).</summary>
    public string? ProviderResponse { get; init; }

    /// <summary>Gives the body of a try (D228).</summary>
    /// <param name="publishTry">The try.</param>
    /// <returns>The body.</returns>
    /// <exception cref="ArgumentNullException">The try is null.</exception>
    public static PublishTryBody From(PublishTry publishTry)
    {
        ArgumentNullException.ThrowIfNull(publishTry);
        return new()
        {
            OutgoingMessageId = publishTry.OutgoingMessageId,
            TryNumber = publishTry.TryNumber,
            StartedAtUtc = publishTry.StartedAtUtc,
            FinishedAtUtc = publishTry.FinishedAtUtc,
            Outcome = publishTry.Outcome,
            ProviderMessageId = publishTry.ProviderMessageId,
            ErrorCode = publishTry.ErrorCode,
            ErrorName = publishTry.ErrorName,
            ErrorMessage = publishTry.ErrorMessage,
            ProviderResponse = publishTry.ProviderResponse,
        };
    }

    /// <summary>Gives the try of the body.</summary>
    /// <returns>The try.</returns>
    public PublishTry ToTry() =>
        new()
        {
            OutgoingMessageId = OutgoingMessageId,
            TryNumber = TryNumber,
            StartedAtUtc = StartedAtUtc,
            FinishedAtUtc = FinishedAtUtc,
            Outcome = Outcome,
            ProviderMessageId = ProviderMessageId,
            ErrorCode = ErrorCode,
            ErrorName = ErrorName,
            ErrorMessage = ErrorMessage,
            ProviderResponse = ProviderResponse,
        };
}

/// <summary>The body of a retry or a cancel of the inbox or the outbox (D110, D111, D550), with the members of <see cref="DeliveryActionResult"/>.</summary>
public sealed record DeliveryActionResponse
{
    /// <summary>The number of messages that the filters matched.</summary>
    public required int Matched { get; init; }

    /// <summary>The number of messages that the action changed.</summary>
    public required int Changed { get; init; }

    /// <summary>Gives the body of a result (D228).</summary>
    /// <param name="result">The result.</param>
    /// <returns>The body.</returns>
    public static DeliveryActionResponse From(DeliveryActionResult result) => new() { Matched = result.Matched, Changed = result.Changed };

    /// <summary>Gives the result of the body.</summary>
    /// <returns>The result.</returns>
    public DeliveryActionResult ToResult() => new(Matched, Changed);
}

/// <summary>The body of a purge and of a delete of the test data (D128, D550), with the members of <see cref="DeletedMessages"/>.</summary>
public sealed record DeletedMessagesResponse
{
    /// <summary>The number of deleted received messages.</summary>
    public required int InboxMessages { get; init; }

    /// <summary>The number of deleted outgoing messages.</summary>
    public required int OutboxMessages { get; init; }

    /// <summary>The number of deleted day folders of the attachment store (D608), or 0 when a server of an earlier version gives no member.</summary>
    public int AttachmentDays { get; init; }

    /// <summary>The number of deleted static versions of the attachment store (D616), or 0 when a server of an earlier version gives no member.</summary>
    public int StaticVersions { get; init; }

    /// <summary>Gives the body of the deleted messages (D228).</summary>
    /// <param name="deleted">The deleted messages.</param>
    /// <returns>The body.</returns>
    public static DeletedMessagesResponse From(DeletedMessages deleted) =>
        new()
        {
            InboxMessages = deleted.InboxMessages,
            OutboxMessages = deleted.OutboxMessages,
            AttachmentDays = deleted.AttachmentDays,
            StaticVersions = deleted.StaticVersions,
        };

    /// <summary>Gives the deleted messages of the body.</summary>
    /// <returns>The deleted messages.</returns>
    public DeletedMessages ToDeletedMessages() => new(InboxMessages, OutboxMessages, AttachmentDays, StaticVersions);
}
