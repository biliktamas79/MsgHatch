using MsgHatch.Dispatch.RabbitMq.Tests.Integration.TestTypes;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Tests.RabbitMq;
using MsgHatch.Tests.Unit.Contracts;

namespace MsgHatch.Dispatch.RabbitMq.Tests.Integration;

/// <summary>
/// The use cases of each signal with the RabbitMQ signal (D305), on the broker of <see cref="RabbitMqContainer"/>.
/// </summary>
public sealed class RabbitMqDispatchSignalContractIntegTests : DispatchSignalTestsBase<IDispatchSignal>, IAsyncDisposable
{
    private readonly SignalHosts _hosts;

    public RabbitMqDispatchSignalContractIntegTests(RabbitMqContainer broker)
        : this(new SignalHosts(broker.Uri))
    {
    }

    private RabbitMqDispatchSignalContractIntegTests(SignalHosts hosts)
        : base(hosts.NewSignal()) => _hosts = hosts;

    public ValueTask DisposeAsync() => _hosts.DisposeAsync();
}
