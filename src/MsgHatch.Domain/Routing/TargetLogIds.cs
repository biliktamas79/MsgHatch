namespace MsgHatch.Domain.Routing;

/// <summary>The user id and the company id of a delivery target for a log event (D37). A target of another kind gives null for both.</summary>
/// <param name="UserId">The id of a user target, or null.</param>
/// <param name="CompanyId">The id of a company target, or null.</param>
internal readonly record struct TargetLogIds(string? UserId, string? CompanyId)
{
    public static TargetLogIds Of(DeliveryTarget target) => target.Kind switch
    {
        DeliveryTargetKind.User => new(target.Id, null),
        DeliveryTargetKind.Company => new(null, target.Id),
        _ => default,
    };
}
