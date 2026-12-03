using System.ComponentModel.DataAnnotations;

namespace MsgHatch.Channels.Email;

/// <summary>
/// The sender and the Reply-To of the emails of one email registration (D354). The name of the options is the content
/// type of the registration, for example <c>Email:OrderEmail</c>. Each address is the address only, or
/// <c>Name &lt;address&gt;</c> (D355).
/// </summary>
public sealed class EmailSenderOptions : IValidatableObject
{
    /// <summary>
    /// The key of the section under the root of <c>AddMsgHatch</c> (D329). The section <c>{root}:EmailSender</c> binds for
    /// each email registration, and then the section <c>{root}:EmailSender:{name}</c> for the registration of that name,
    /// by default <c>MsgHatch:EmailSender</c> and <c>MsgHatch:EmailSender:{name}</c>.
    /// </summary>
    public const string SectionKey = "EmailSender";

    /// <summary>The sender address of each email, or null for the sender of the email client.</summary>
    public string? From { get; set; }

    /// <summary>
    /// The address of a reply, or null for no Reply-To. The Reply-To of the route settings wins over it. It is one address,
    /// because the configuration binder joins the lists of two sections.
    /// </summary>
    public string? ReplyTo { get; set; }

    /// <inheritdoc />
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (From is not null && EmailAddresses.ProblemOf(From, out _, out _) is { } fromProblem)
        {
            yield return new ValidationResult($"From {fromProblem} (D355).", [nameof(From)]);
        }

        if (ReplyTo is not null && EmailAddresses.ProblemOf(ReplyTo, out _, out _) is { } replyToProblem)
        {
            yield return new ValidationResult($"ReplyTo {replyToProblem} (D355).", [nameof(ReplyTo)]);
        }
    }
}
