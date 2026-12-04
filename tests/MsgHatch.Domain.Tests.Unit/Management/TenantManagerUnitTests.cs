using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Domain.Management;
using MsgHatch.Domain.Tests.Unit.Contracts;
using MsgHatch.Domain.Tests.Unit.TestTypes;

namespace MsgHatch.Domain.Tests.Unit.Management;

/// <summary>The use cases of <see cref="ITenantQueries"/> on the in-process tenant manager, the default of <c>AddMsgHatch</c>.</summary>
public sealed class TenantManagerQueriesUnitTests : TenantQueriesTestsBase<ITenantQueries>
{
    protected override ValueTask<IRegistryQueriesTestHost<ITenantQueries>> StartAsync(Action<IServiceCollection> addServerServices) =>
        InProcessRegistryQueriesHost.StartAsync<ITenantQueries>(addServerServices);
}

/// <summary>The use cases of <see cref="ITenantCommands"/> on the in-process tenant manager, the default of <c>AddMsgHatch</c>.</summary>
public sealed class TenantManagerCommandsUnitTests : TenantCommandsTestsBase<ITenantCommands>
{
    protected override ValueTask<IRegistryQueriesTestHost<ITenantCommands>> StartAsync(Action<IServiceCollection> addServerServices) =>
        InProcessRegistryQueriesHost.StartAsync<ITenantCommands>(addServerServices);
}
