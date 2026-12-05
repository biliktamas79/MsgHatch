using MsgHatch.Domain.Identity;

namespace MsgHatch.Inbound.MassTransit;

/// <summary>The tenant function of one message type, which <c>WithMassTransitTenant</c> registers (D419).</summary>
/// <typeparam name="TEvent">The type of the domain event.</typeparam>
internal sealed class MassTransitTenant<TEvent>(Func<TEvent, TenantId?> tenantOf)
{
    public TenantId? Of(TEvent domainEvent) => tenantOf(domainEvent);
}
