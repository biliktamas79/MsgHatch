namespace MsgHatch.Domain.Routing;

/// <summary>The kind of a delivery target.</summary>
public enum DeliveryTargetKind
{
    /// <summary>A user. The target id is the text of a <see cref="Identity.UserId"/>.</summary>
    User,

    /// <summary>A company. The target id is the text of a <see cref="Identity.CompanyId"/>.</summary>
    Company,

    /// <summary>All users of the tenant of the message (D315). The target id is empty.</summary>
    Tenant,

    /// <summary>
    /// The fixed address lists of the channel settings (D351, D352). The target id names the list: the subscription router
    /// gives the id of the owner company, or an empty id for a default subscription.
    /// </summary>
    Addresses,
}
