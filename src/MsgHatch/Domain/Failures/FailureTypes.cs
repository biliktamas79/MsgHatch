namespace MsgHatch.Domain.Failures;

/// <summary>The error kinds of MsgHatch.</summary>
public static class FailureTypes
{
    /// <summary>Invalid input or configuration at run time.</summary>
    public static readonly FailureType ValidationFailed = new(400, nameof(ValidationFailed), false);

    /// <summary>A provider refused the credentials of a channel, for example a refused login (D440).</summary>
    public static readonly FailureType Unauthenticated = new(401, nameof(Unauthenticated), true);

    /// <summary>A provider rejected the message.</summary>
    public static readonly FailureType Rejected = new(403, nameof(Rejected), false);

    /// <summary>No template, or no registration for a type.</summary>
    public static readonly FailureType NotFound = new(404, nameof(NotFound), false);

    /// <summary>A duplicate, or an update with a revision that is not the stored revision.</summary>
    public static readonly FailureType Conflict = new(409, nameof(Conflict), false);

    /// <summary>An outgoing message after its expiry.</summary>
    public static readonly FailureType Expired = new(410, nameof(Expired), false);

    /// <summary>A stored record that the code cannot read.</summary>
    public static readonly FailureType SerializationFailed = new(415, nameof(SerializationFailed), false);

    /// <summary>A template with a syntax error or an unknown placeholder.</summary>
    public static readonly FailureType TemplateInvalid = new(422, nameof(TemplateInvalid), false);

    /// <summary>The credential source of a channel gave no credentials, for example a failed access token source (D440).</summary>
    public static readonly FailureType CredentialsUnavailable = new(424, nameof(CredentialsUnavailable), true);

    /// <summary>A stored version that is newer than the code. A newer instance can read it.</summary>
    public static readonly FailureType UnsupportedVersion = new(426, nameof(UnsupportedVersion), true);

    /// <summary>A provider limit.</summary>
    public static readonly FailureType RateLimited = new(429, nameof(RateLimited), true);

    /// <summary>A cancelled operation. No try is recorded for it.</summary>
    public static readonly FailureType OperationCancelled = new(460, nameof(OperationCancelled), true);

    /// <summary>A <c>default</c> <see cref="FailureOr{T}"/>.</summary>
    public static readonly FailureType Uninitialized = new(499, nameof(Uninitialized), false);

    /// <summary>An unexpected exception at a boundary.</summary>
    public static readonly FailureType Exception = new(500, nameof(Exception), true);

    /// <summary>A provider or a network that is not available.</summary>
    public static readonly FailureType Unavailable = new(503, nameof(Unavailable), true);

    /// <summary>A message with more than 5 claims that ended with no recorded try and no release (D514).</summary>
    public static readonly FailureType TooManyClaims = new(508, nameof(TooManyClaims), false);

    /// <summary>Gives the kind of MsgHatch with a code, for example the code of a kind that an HTTP API sent (D238).</summary>
    /// <param name="code">The code.</param>
    /// <returns>The kind of this class with the code, or null for a code of no kind of this class.</returns>
    public static FailureType? Find(int code) => code switch
    {
        400 => ValidationFailed,
        401 => Unauthenticated,
        403 => Rejected,
        404 => NotFound,
        409 => Conflict,
        410 => Expired,
        415 => SerializationFailed,
        422 => TemplateInvalid,
        424 => CredentialsUnavailable,
        426 => UnsupportedVersion,
        429 => RateLimited,
        460 => OperationCancelled,
        499 => Uninitialized,
        500 => Exception,
        503 => Unavailable,
        508 => TooManyClaims,
        _ => null,
    };
}
