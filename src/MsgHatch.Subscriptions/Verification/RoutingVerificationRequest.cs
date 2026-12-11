using MsgHatch.Domain.Identity;

namespace MsgHatch.Subscriptions.Verification;

/// <summary>The input of a routing verification (D85, section 4.18).</summary>
[Equatable]
public sealed partial record RoutingVerificationRequest
{
    /// <summary>The real users of the recipient directory for whom the verifier makes the test events.</summary>
    [SequenceEquality]
    public required IReadOnlyList<UserId> TestUsers { get; init; }

    /// <summary>The UI languages of the test profiles. Each language gives one variation for each test user.</summary>
    [SequenceEquality]
    public required IReadOnlyList<string> Languages { get; init; }

    /// <summary>Only this message type, or null for each message type with a scope function.</summary>
    public MessageType? Type { get; init; }
}
