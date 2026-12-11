using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Domain.Management;
using MsgHatch.Tests.Unit.Contracts;
using MsgHatch.Tests.Unit.TestTypes;

namespace MsgHatch.Tests.Unit.Management;

/// <summary>The use cases of <see cref="IRegistryQueries"/> on the in-process registry manager, the default of <c>AddMsgHatch</c>.</summary>
public sealed class RegistryManagerUnitTests : RegistryQueriesTestsBase<IRegistryQueries>
{
    protected override ValueTask<IRegistryQueriesTestHost<IRegistryQueries>> StartAsync(Action<IServiceCollection> addServerServices) =>
        InProcessRegistryQueriesHost.StartAsync<IRegistryQueries>(addServerServices);
}
