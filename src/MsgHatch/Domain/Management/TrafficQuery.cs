using MsgHatch.Domain.Delivery;

namespace MsgHatch.Domain.Management;

/// <summary>The filters of a count of the traffic (section 4.19). A null filter matches each value.</summary>
public sealed record TrafficQuery
{
    /// <summary>The earliest creation time, included, or null.</summary>
    public DateTime? CreatedFromUtc { get; init; }

    /// <summary>The creation time that ends the range, not included, or null.</summary>
    public DateTime? CreatedToUtc { get; init; }

    /// <summary>The status, or null for each status.</summary>
    public DeliveryStatus? Status { get; init; }

    /// <summary>
    /// False leaves out the messages with <see cref="MessageFlags.Test"/>. True adds them as rows of their own (D164).
    /// </summary>
    public bool IncludeTest { get; init; }

    /// <summary>Tells whether a message matches the filters, for a store that reads the messages into memory.</summary>
    /// <param name="delivery">The delivery state of the message.</param>
    /// <param name="flags">The flags of the message.</param>
    /// <returns>True when the message matches.</returns>
    public bool Matches(DeliveryState delivery, MessageFlags flags) =>
        QueryFilters.Match(delivery, flags, Status, CreatedFromUtc, CreatedToUtc, dueBeforeUtc: null, IncludeTest);
}
