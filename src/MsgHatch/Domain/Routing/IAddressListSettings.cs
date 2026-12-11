using System.Diagnostics.CodeAnalysis;

namespace MsgHatch.Domain.Routing;

/// <summary>
/// Channel settings with fixed address lists (D351). A router and the subscription manager read the lists through it,
/// with no reference to the channel package. Each address is a text that the channel defines, for example an email
/// address or <c>Name &lt;address&gt;</c>.
/// </summary>
public interface IAddressListSettings
{
    /// <summary>The addresses of the main recipients, or null for none.</summary>
    [SuppressMessage("Naming", "CA1716", Justification = "To is the name of the email header (D351), and the settings records implement it in C#.")]
    IReadOnlyList<string>? To { get; }

    /// <summary>The copy addresses, or null for none.</summary>
    IReadOnlyList<string>? Cc { get; }

    /// <summary>The blind copy addresses, or null for none.</summary>
    IReadOnlyList<string>? Bcc { get; }
}
