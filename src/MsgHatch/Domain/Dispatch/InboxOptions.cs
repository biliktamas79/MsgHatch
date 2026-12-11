namespace MsgHatch.Domain.Dispatch;

/// <summary>
/// The settings of the dispatch loop of the inbox processor (section 4.9), with the name <c>Inbox</c> in the section
/// <c>{root}:Dispatch:Inbox</c>, and the check of the tenant of an event in the event path (D479).
/// </summary>
public sealed class InboxOptions : DispatchOptions
{
    /// <summary>
    /// What the event path does with an event of a tenant that the tenant source of the host does not know (D479, D480,
    /// D492). <see cref="UnknownTenantHandling.Refuse"/> gives <c>FailureTypes.NotFound</c> and stores nothing.
    /// <see cref="UnknownTenantHandling.Store"/> stores the message in the store of that tenant, and logs a Warning, but the
    /// keyed services of each new tenant id then stay in the host. Only a host with an <c>ITenantSource</c> checks the tenant,
    /// and only an event with a tenant.
    /// </summary>
    public UnknownTenantHandling UnknownTenant { get; set; } = UnknownTenantHandling.Refuse;
}
