using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Api.Client.DependencyInjection;
using MsgHatch.Api.Client.Tests.Unit.TestTypes;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;
using MsgHatch.Domain.Tests.Unit.Contracts;
using MsgHatch.Domain.Tests.Unit.TestTypes;

namespace MsgHatch.Api.Client.Tests.Unit;

/// <summary>The use cases of <see cref="ITenantQueries"/> on the HTTP client of <c>UseTenantApiClient</c>, against the tenant endpoints.</summary>
public sealed class HttpTenantQueriesUnitTests : TenantQueriesTestsBase<ITenantQueries>
{
    protected override async ValueTask<IRegistryQueriesTestHost<ITenantQueries>> StartAsync(Action<IServiceCollection> addServerServices) =>
        new TenantClientHost<ITenantQueries>(await TenantClientHost.StartAsync(addServerServices));
}

/// <summary>The use cases of <see cref="ITenantCommands"/> on the HTTP client of <c>UseTenantApiClient</c>, against the tenant endpoints.</summary>
public sealed class HttpTenantCommandsUnitTests : TenantCommandsTestsBase<ITenantCommands>
{
    protected override async ValueTask<IRegistryQueriesTestHost<ITenantCommands>> StartAsync(Action<IServiceCollection> addServerServices) =>
        new TenantClientHost<ITenantCommands>(await TenantClientHost.StartAsync(addServerServices));
}

/// <summary>The service of a tenant key of the client host of <see cref="HttpRegistryHost"/>, with only <c>UseTenantApiClient</c>.</summary>
/// <typeparam name="T">The tenant query or command interface.</typeparam>
public sealed class TenantClientHost<T>(HttpRegistryHost host) : IRegistryQueriesTestHost<T>
    where T : notnull
{
    public IServiceProvider Server => host.Server;

    public T Service(TenantKey key) => host.Client.GetRequiredKeyedService<T>(key);

    public ValueTask DisposeAsync() => host.DisposeAsync();
}

/// <summary>Starts the host of the tenant client.</summary>
public static class TenantClientHost
{
    public static ValueTask<HttpRegistryHost> StartAsync(Action<IServiceCollection> addServerServices) =>
        HttpRegistryHost.StartAsync(addServerServices, static (builder, http) => builder.UseTenantApiClient(HttpRegistryHost.BaseAddress, http));
}
