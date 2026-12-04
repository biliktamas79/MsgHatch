using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Domain.DependencyInjection;

/// <summary>
/// The service provider of one tenant key (D126). It gives the key itself, each tenant service of the same key, each
/// keyed service with its own key, and each other service as the inner provider gives it. It gives itself for
/// <see cref="IServiceProvider"/> and <see cref="IKeyedServiceProvider"/>, so a tenant service that takes the provider
/// gets the services of its own key (B-4).
/// </summary>
internal sealed class TenantServiceProvider(IServiceProvider services, TenantKey key, IReadOnlySet<Type> tenantServiceTypes)
    : IKeyedServiceProvider, IServiceProviderIsService
{
    public object? GetKeyedService(Type serviceType, object? serviceKey) => KeyedServices().GetKeyedService(serviceType, serviceKey);

    public object GetRequiredKeyedService(Type serviceType, object? serviceKey) =>
        KeyedServices().GetRequiredKeyedService(serviceType, serviceKey);

    public object? GetService(Type serviceType)
    {
        if (serviceType == typeof(TenantKey))
        {
            return key;
        }

        if (serviceType == typeof(IServiceProviderIsService) || serviceType == typeof(IServiceProvider) || serviceType == typeof(IKeyedServiceProvider))
        {
            return this;
        }

        return tenantServiceTypes.Contains(serviceType) ? KeyedServices().GetKeyedService(serviceType, key) : services.GetService(serviceType);
    }

    public bool IsService(Type serviceType) =>
        serviceType == typeof(TenantKey) || (services.GetService<IServiceProviderIsService>()?.IsService(serviceType) ?? false);

    private IKeyedServiceProvider KeyedServices() =>
        services as IKeyedServiceProvider
        ?? throw new InvalidOperationException(
            $"The service provider of a tenant service must implement IKeyedServiceProvider. The provider {services.GetType().Name} does not implement it.");
}
