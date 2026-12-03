using System.Diagnostics.CodeAnalysis;

namespace MsgHatch.Domain.Delivery;

/// <summary>
/// The flags of a message (D82). The stores keep them as a signed 64-bit number, and find a test message by its bit, so a
/// new member needs no migration of a store. Each member is one bit from bit 0 to bit 62, because the sign bit gives a
/// negative number (D375).
/// </summary>
[Flags]
[SuppressMessage("Naming", "CA1711", Justification = "Section 4.4 of the design fixes the name MessageFlags.")]
public enum MessageFlags : long
{
    /// <summary>No flag.</summary>
    None = 0,

    /// <summary>A test message. Its data stays apart from the real data, and a test run deletes it.</summary>
    Test = 1,
}
