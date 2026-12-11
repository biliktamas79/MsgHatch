namespace MsgHatch.Domain.Dispatch;

/// <summary>What the event path does with an event of a tenant that the tenant source of the host does not know (D479).</summary>
public enum UnknownTenantHandling
{
    /// <summary>The event gives <c>FailureTypes.NotFound</c>, and the event path stores nothing and resolves no keyed service of the tenant.</summary>
    Refuse,

    /// <summary>The event path goes on, as before phase 79, and logs a Warning with the tenant id.</summary>
    Store,
}
