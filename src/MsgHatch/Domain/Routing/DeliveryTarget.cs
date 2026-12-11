namespace MsgHatch.Domain.Routing;

/// <summary>
/// The receiver of one message: a user, a company, all users of the tenant of the message, or the address lists of the
/// channel settings.
/// </summary>
/// <param name="Kind">The kind of the target.</param>
/// <param name="Id">
/// The text of the <see cref="Identity.UserId"/> or of the <see cref="Identity.CompanyId"/>, empty for a tenant target, or
/// the name of the lists, which can be empty, for an address target.
/// </param>
public readonly record struct DeliveryTarget(DeliveryTargetKind Kind, string Id);
