using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using MsgHatch.Dispatch.RabbitMq.DependencyInjection;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Tests.Unit.TestTypes;

namespace MsgHatch.Dispatch.RabbitMq.Tests.Integration.TestTypes;

/// <summary>
/// DI containers that act as separate processes on one RabbitMQ broker: each one has its own RabbitMQ signal, and all of
/// them use one random exchange and one fake clock.
/// </summary>
/// <param name="broker">The AMQP URI of the broker.</param>
public sealed class SignalHosts(Uri broker) : IAsyncDisposable
{
    private readonly List<ServiceProvider> _hosts = [];

    public string ExchangeName { get; } = $"msghatch-test-{Guid.NewGuid():N}";

    public FakeTimeProvider Time { get; } = TestHost.NewFakeTime();

    public IDispatchSignal NewSignal(Uri? address = null) => NewHost(address).GetRequiredService<IDispatchSignal>();

    /// <summary>A new container with its signal, for a test that disposes the container itself.</summary>
    public ServiceProvider NewHost(Uri? address = null)
    {
        var services = TestHost.CreateServices(Time);
        services.AddMsgHatch().UseInMemoryStores()
            .UseRabbitMqDispatchSignal(o => (o.Uri, o.ExchangeName) = (address ?? broker, ExchangeName));
        var host = services.Build();
        _hosts.Add(host);
        return host;
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var host in _hosts)
        {
            await host.DisposeAsync();
        }
    }
}
