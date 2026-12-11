using System.Globalization;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;

namespace MsgHatch.Domain.Dispatch;

/// <summary>
/// The limit of the claims of one message with no recorded try (D514). A claim that ends with no recorded try and no
/// release is, for example, a send whose record failed, or a process that stopped during the work. A message gets at most
/// <see cref="MaxClaimsWithNoTry"/> such claims, and the next claim ends it with no send and no pipeline run.
/// </summary>
internal static class ClaimLimit
{
    public const int MaxClaimsWithNoTry = 5;

    public static bool IsReached(DeliveryState delivery) => delivery.ClaimCount - delivery.TryCount > MaxClaimsWithNoTry;

    /// <summary>The text of <see cref="FailureTypes.TooManyClaims"/> for a message at the limit, with the rule and its data (D397).</summary>
    public static string TextOf(DeliveryState delivery) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"A message must have at most {MaxClaimsWithNoTry} claims with no recorded try. It has {delivery.ClaimCount - delivery.TryCount}.");
}
