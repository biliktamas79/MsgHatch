using MsgHatch.Domain.Failures;

namespace MsgHatch.AdminUI.Blazor;

/// <summary>The text that an admin page shows for an error (D239).</summary>
public static class AdminErrors
{
    /// <summary>The text of <see cref="FailureTypes.Rejected"/>: the signed-in user has no permission.</summary>
    public const string RejectedText = "You have no permission to do this action.";

    /// <summary>The text of <see cref="FailureTypes.Unavailable"/>: the API is not available.</summary>
    public const string UnavailableText = "The API is not available. Try again later.";

    /// <summary>The text of <see cref="FailureTypes.Conflict"/>: the page loads the stored version again.</summary>
    public const string ConflictText = "Another person changed this item. The page shows the stored version now.";

    /// <summary>
    /// Gives the text of an error: a fixed text for <see cref="FailureTypes.Rejected"/>, <see cref="FailureTypes.Unavailable"/>, and
    /// <see cref="FailureTypes.Conflict"/>, and the message of each other error, or the name of its type when it has no message.
    /// </summary>
    /// <param name="failure">The failure.</param>
    /// <returns>The text for the user.</returns>
    public static string TextOf(Failure failure)
    {
        ArgumentNullException.ThrowIfNull(failure);
        return failure.Type == FailureTypes.Rejected ? RejectedText
            : failure.Type == FailureTypes.Unavailable ? UnavailableText
            : failure.Type == FailureTypes.Conflict ? ConflictText
            : string.IsNullOrWhiteSpace(failure.Message) ? failure.Type.Name
            : failure.Message;
    }
}
