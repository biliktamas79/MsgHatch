namespace MsgHatch.Domain.Delivery;

/// <summary>One try to publish an outgoing message, with its outcome. All times are UTC.</summary>
public sealed record PublishTry
{
    /// <summary>The id of the outgoing message.</summary>
    public required Guid OutgoingMessageId { get; init; }

    /// <summary>The number of the try. The first try has the number 1.</summary>
    public required int TryNumber { get; init; }

    /// <summary>The start time of the try.</summary>
    public required DateTime StartedAtUtc { get; init; }

    /// <summary>The finish time of the try.</summary>
    public required DateTime FinishedAtUtc { get; init; }

    /// <summary>The outcome.</summary>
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

    /// <summary>
    /// Gives the status of the stored message after this try (section 4.5): <see cref="DeliveryStatus.Done"/> for
    /// <see cref="PublishOutcome.Succeeded"/> and <see cref="PublishOutcome.Suppressed"/>,
    /// <see cref="DeliveryStatus.Pending"/> for a <see cref="PublishOutcome.TransientError"/> with a next try time,
    /// <see cref="DeliveryStatus.Cancelled"/> for <see cref="PublishOutcome.Cancelled"/> (D166), and
    /// <see cref="DeliveryStatus.Failed"/> for all other outcomes.
    /// </summary>
    /// <param name="nextTryAtUtc">The time of the next try, or null for no next try.</param>
    /// <returns>The status.</returns>
    public DeliveryStatus StatusAfter(DateTime? nextTryAtUtc) => Outcome switch
    {
        PublishOutcome.Succeeded or PublishOutcome.Suppressed => DeliveryStatus.Done,
        PublishOutcome.TransientError when nextTryAtUtc is not null => DeliveryStatus.Pending,
        PublishOutcome.Cancelled => DeliveryStatus.Cancelled,
        _ => DeliveryStatus.Failed,
    };

    /// <summary>
    /// Makes the try that a cancel records (D110): the outcome <see cref="PublishOutcome.Cancelled"/>, the cancel time as
    /// its start and finish time, and no provider message id and no error fields.
    /// </summary>
    /// <param name="outgoingMessageId">The id of the outgoing message.</param>
    /// <param name="tryNumber">The next try number of the message.</param>
    /// <param name="nowUtc">The time of the cancel.</param>
    /// <returns>The try.</returns>
    public static PublishTry Cancel(Guid outgoingMessageId, int tryNumber, DateTime nowUtc) =>
        new()
        {
            OutgoingMessageId = outgoingMessageId,
            TryNumber = tryNumber,
            StartedAtUtc = nowUtc,
            FinishedAtUtc = nowUtc,
            Outcome = PublishOutcome.Cancelled,
            ProviderMessageId = null,
            ErrorCode = null,
            ErrorName = null,
            ErrorMessage = null,
        };

    /// <summary>
    /// Gives the <c>LastError</c> text of this try: <c>{ErrorName}: {ErrorMessage}</c>, only the error name when the try
    /// has no error message, or null when the try has no error.
    /// </summary>
    /// <returns>The text, or null.</returns>
    public string? ErrorText() =>
        ErrorName is null ? null
        : ErrorMessage is null ? ErrorName
        : $"{ErrorName}: {ErrorMessage}";
}
