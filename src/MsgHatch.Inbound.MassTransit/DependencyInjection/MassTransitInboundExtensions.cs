using System.Diagnostics.CodeAnalysis;
using MassTransit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Inbox;
using MsgHatch.Domain.Routing;

namespace MsgHatch.Inbound.MassTransit.DependencyInjection;

/// <summary>The setup methods of the inbound MassTransit adapter (section 4.7, D415, D417).</summary>
public static class MassTransitInboundExtensions
{
    /// <summary>
    /// Selects the inbound MassTransit adapter (D417). Each receive endpoint of the host then gives its events to MsgHatch
    /// through <see cref="MsgHatchConsumer{TEvent}"/>. The options bind from the section <c>MassTransitInbound</c> under the
    /// root of <c>AddMsgHatch</c>, by default <c>MsgHatch:MassTransitInbound</c>, and a value from code wins. The startup
    /// validation fails for the mode <see cref="MassTransitInboundMode.Accept"/> when the host has no inbox store, or has the
    /// inbox in its own transaction, and for the mode <see cref="MassTransitInboundMode.Process"/> when the roles of the host
    /// have no <see cref="MsgHatchRoles.Consumer"/> (D418).
    /// </summary>
    /// <param name="builder">The builder of the setup.</param>
    /// <param name="configure">An optional change of the options in code.</param>
    /// <returns>The builder.</returns>
    [RequiresUnreferencedCode(NotTrimSafe.MassTransit)]
    [RequiresDynamicCode(NotTrimSafe.MassTransit)]
    public static MsgHatchBuilder UseMassTransitInbound(this MsgHatchBuilder builder, Action<MassTransitInboundOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var options = builder.Services.AddOptions<MassTransitInboundOptions>()
            .BindConfiguration(builder.SectionPathOf(MassTransitInboundOptions.SectionKey))
            .ValidateOnStart();
        if (configure is not null)
        {
            options.Configure(configure);
        }

        builder.Services.TryAddEnumerable(
            ServiceDescriptor.Singleton<IValidateOptions<MassTransitInboundOptions>, MassTransitInboundOptionsValidator>());
        builder.Services.TryAddScoped(typeof(MassTransitEventConsumer<>));
        AddStartupChecks(builder.Services);
        return builder;
    }

    /// <summary>
    /// Gives each event of the type <typeparamref name="TEvent"/> that the receive endpoint consumes to MsgHatch, in place
    /// of a hand-written consumer (D417). MassTransit binds the exchange of <typeparamref name="TEvent"/> to the queue of
    /// the endpoint, so the endpoint gets each <c>Publish</c> of the type and each <c>Send</c> to its queue. When
    /// MassTransit makes the bus, the method throws <see cref="InvalidOperationException"/> when the host did not call
    /// <see cref="UseMassTransitInbound"/>, or when <typeparamref name="TEvent"/> has no <c>AddMessage</c> registration.
    /// </summary>
    /// <typeparam name="TEvent">The type of the domain event, a class with a namespace.</typeparam>
    /// <param name="endpoint">The receive endpoint of the host.</param>
    /// <param name="context">The registration context of MassTransit.</param>
    [RequiresUnreferencedCode(NotTrimSafe.MassTransit)]
    [RequiresDynamicCode(NotTrimSafe.MassTransit)]
    public static void MsgHatchConsumer<TEvent>(this IReceiveEndpointConfigurator endpoint, IRegistrationContext context)
        where TEvent : class
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        ArgumentNullException.ThrowIfNull(context);
        var eventType = typeof(TEvent).Name;
        if (context.GetService<IServiceProviderIsService>()?.IsService(typeof(MassTransitEventConsumer<TEvent>)) is not true)
        {
            throw new InvalidOperationException(
                $"MsgHatchConsumer<{eventType}> needs the inbound MassTransit adapter, but the host did not select it. Call UseMassTransitInbound after AddMsgHatch.");
        }

        if (!context.GetRequiredService<IMessageRegistry>().MessageTypes.Any(static type => type.EventType == typeof(TEvent)))
        {
            throw new InvalidOperationException(
                $"MsgHatchConsumer<{eventType}> needs a message type of the event type {eventType}, but no AddMessage registration has it. Call AddMessage<{eventType}> after AddMsgHatch.");
        }

        endpoint.Consumer<MassTransitEventConsumer<TEvent>>(context);
    }

    /// <summary>
    /// Registers the tenant function of the message type for the inbound MassTransit adapter (D419). The adapter then takes
    /// the tenant of each consumed event from the function, and does not read the header <c>msghatch-tenant</c>. A second
    /// call for one message type replaces the function.
    /// </summary>
    /// <typeparam name="TEvent">The type of the domain event.</typeparam>
    /// <param name="message">The builder of the message type.</param>
    /// <param name="tenant">The function that gives the tenant of an event, or null for an event of no tenant.</param>
    /// <returns>The builder of the message type.</returns>
    [RequiresUnreferencedCode(NotTrimSafe.MassTransit)]
    [RequiresDynamicCode(NotTrimSafe.MassTransit)]
    public static MessageBuilder<TEvent> WithMassTransitTenant<TEvent>(this MessageBuilder<TEvent> message, Func<TEvent, TenantId?> tenant)
        where TEvent : class
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(tenant);
        message.Services.Replace(ServiceDescriptor.Singleton(new MassTransitTenant<TEvent>(tenant)));
        return message;
    }

    private static void AddStartupChecks(IServiceCollection services) =>
        services.AddOptions<MassTransitInboundSetupCheck>()
            .Validate<IOptions<MassTransitInboundOptions>>(
                (_, inbound) => inbound.Value.Mode != MassTransitInboundMode.Accept || InboxStoreLifetimeOf(services) is not null,
                "UseMassTransitInbound with the mode Accept needs an inbox store, because AcceptAsync adds each event to the inbox (D418). The host has no inbox store. Select a store, for example with UseSqliteStores, or set MassTransitInbound:Mode to Process.")
            .Validate<IOptions<MassTransitInboundOptions>>(
                (_, inbound) => inbound.Value.Mode != MassTransitInboundMode.Accept || InboxStoreLifetimeOf(services) is null or ServiceLifetime.Singleton,
                "UseMassTransitInbound with the mode Accept needs an inbox store with the lifetime Singleton, because the adapter never saves the context of the host, and MassTransit would remove an event that no store has (D418). The inbox of the host is in the transaction of the host (D331). Select the store with the setup method that has no context type of the host, or set MassTransitInbound:Mode to Process.")
            .Validate<IOptions<MassTransitInboundOptions>, IOptions<MsgHatchOptions>>(
                static (_, inbound, core) => inbound.Value.Mode != MassTransitInboundMode.Process || core.Value.Roles.HasFlag(MsgHatchRoles.Consumer),
                "UseMassTransitInbound with the mode Process needs the role Consumer, because ProcessAsync routes each event (D105, D418). The roles of the host do not have it. Add Consumer to Roles under the root of AddMsgHatch, or set MassTransitInbound:Mode to Accept.")
            .ValidateOnStart();

    private static ServiceLifetime? InboxStoreLifetimeOf(IServiceCollection services) =>
        services.LastOrDefault(static descriptor => descriptor.ServiceType == typeof(IInboxStore))?.Lifetime;
}
