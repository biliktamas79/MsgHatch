using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace MsgHatch.AdminUI.Blazor.DependencyInjection;

/// <summary>The setup method of the registry pages of the core admin UI (D272, D273).</summary>
public static class AdminUIExtensions
{
    /// <summary>
    /// Adds the registry pages, the delivery pages, the live traffic page, and the tenant pages of the core admin UI. The
    /// pages use <c>IRegistryQueries</c>, <c>IRegistryCommands</c>, <c>IDeliveryQueries</c>, <c>IDeliveryCommands</c>,
    /// <c>ITrafficQueries</c>, <c>ITenantQueries</c>, and <c>ITenantCommands</c> of <c>TenantKey.None</c> (D394), so the
    /// host selects the clients or the in-process implementations in its setup (D235, D269, D295, D348). The host adds the
    /// authorization, and maps the pages with the assembly of <see cref="RegistryAdminRoutes"/> as an additional assembly of
    /// its router. The method keeps the pages and their base class <see cref="AdminPageBase"/> in a trimmed host (D250,
    /// D486). The channel pages read the time from <see cref="TimeProvider"/>, so the method adds
    /// <see cref="TimeProvider.System"/> when the host has none (D279).
    /// </summary>
    /// <param name="services">The services of the host.</param>
    /// <returns>The same services.</returns>
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(AdminPageBase))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(ChannelListPage))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(ChannelViewPage))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(ChannelEditPage))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(MessageTypeListPage))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(MessageTypeEditPage))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(OutboxListPage))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(OutgoingMessagePage))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(InboxListPage))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(ReceivedMessagePage))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(TrafficPage))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(LiveTrafficPage))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(TenantListPage))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(TenantEditPage))]
    public static IServiceCollection AddMsgHatchAdminUI(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton(TimeProvider.System);
        return services;
    }

    /// <summary>
    /// Adds a column of the message types page (D275). The page shows the columns after its own columns, in the order of
    /// registration. A second call with the same column adds nothing. The container makes the column in the scope of the page.
    /// </summary>
    /// <typeparam name="TColumn">The column. The trimming keeps its public constructors (D237).</typeparam>
    /// <param name="services">The services of the host.</param>
    /// <returns>The same services.</returns>
    public static IServiceCollection AddMessageTypeColumn<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TColumn>(
        this IServiceCollection services)
        where TColumn : class, IMessageTypeColumn
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IMessageTypeColumn, TColumn>());
        return services;
    }
}
