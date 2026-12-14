using System.Text;
using MassTransit;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Domain.Routing;
using MsgHatch.Tests.Unit.TestTypes;
using MsgHatch.Inbound.MassTransit.Tests.Unit.TestTypes;
using RabbitMQ.Client;
using RabbitMQ.Client.Exceptions;

namespace MsgHatch.Inbound.MassTransit.Tests.Integration.TestTypes;

/// <summary>
/// A MassTransit bus of one test on a RabbitMQ broker, with the real pipeline of MsgHatch on the in-memory stores (D424).
/// The name of each queue and exchange starts with the name of the test project and a run id. The dispose stops the bus,
/// and deletes the queues and the exchanges through <c>RabbitMQ.Client</c>, also the error queue that MassTransit makes.
/// </summary>
/// <param name="broker">The AMQP URI of the broker.</param>
public sealed class RabbitMqTestBus(Uri broker) : IAsyncDisposable
{
    private const int _notFound = 404;
    private static readonly TimeSpan _gapBetweenReads = TimeSpan.FromMilliseconds(100);

    private readonly string _prefix = $"MsgHatch.Inbound.MassTransit.Tests.Integration-{Guid.NewGuid():N}";
    private ServiceProvider? _provider;

    public string Queue => $"{_prefix}-orders";

    public string ErrorQueue => $"{Queue}_error";

    public ConsumeWatch Consumes { get; } = new();

    public IServiceProvider Services => _provider ?? throw new InvalidOperationException("The test bus must start first.");

    public IBusControl Bus => Services.GetRequiredService<IBusControl>();

    private string OrderPlacedExchange => $"{_prefix}-OrderPlaced";

    private string[] Queues => [Queue, ErrorQueue, $"{Queue}_skipped"];

    private string[] Exchanges => [.. Queues, OrderPlacedExchange];

    /// <summary>
    /// Starts a bus with one receive endpoint on <see cref="Queue"/>, with <c>PrefetchCount</c> 1 and
    /// <c>ConcurrentMessageLimit</c> 1, and with no publish of <c>Fault&lt;T&gt;</c>, so the test makes no fault exchange.
    /// </summary>
    public async Task StartAsync(
        IMessageRouter<OrderPlaced> router, Action<IBusRegistrationContext, IReceiveEndpointConfigurator> endpoint, CancellationToken ct)
    {
        var services = TestHost.CreateServices();
        services.AddOrderPipeline(MassTransitInboundMode.Process, router);
        services.AddMassTransit(x => x.UsingRabbitMq((context, bus) =>
        {
            bus.Host(broker, static _ => { });
            bus.Message<OrderPlaced>(m => m.SetEntityName(OrderPlacedExchange));
            bus.ReceiveEndpoint(Queue, e =>
            {
                e.PrefetchCount = 1;
                e.ConcurrentMessageLimit = 1;
                e.PublishFaults = false;
                endpoint(context, e);
            });
        }));
        _provider = services.Build();
        Bus.ConnectConsumeObserver(Consumes);
        await Bus.StartAsync(ct);
    }

    /// <summary>
    /// Waits for the next message of <see cref="ErrorQueue"/>, at most <see cref="TestHost.HangGuard"/>, and takes it from the
    /// queue. MassTransit makes the error queue at the first move of a message.
    /// </summary>
    public async Task<BasicGetResult> NextErrorMessageAsync(CancellationToken ct)
    {
        using var hang = new CancellationTokenSource(TestHost.HangGuard, TimeProvider.System);
        using var guard = CancellationTokenSource.CreateLinkedTokenSource(ct, hang.Token);
        await using var connection = await ConnectAsync(guard.Token);
        var message = await TryGetAsync(connection, ErrorQueue, guard.Token);
        while (message is null)
        {
            await Task.Delay(_gapBetweenReads, TimeProvider.System, guard.Token);
            message = await TryGetAsync(connection, ErrorQueue, guard.Token);
        }

        return message;
    }

    /// <summary>The counts of the messages that wait in <see cref="Queue"/> and in <see cref="ErrorQueue"/>, with 0 for a queue that does not exist.</summary>
    public async Task<(uint Queue, uint ErrorQueue)> MessageCountsAsync(CancellationToken ct)
    {
        await using var connection = await ConnectAsync(ct);
        return (await MessageCountAsync(connection, Queue, ct), await MessageCountAsync(connection, ErrorQueue, ct));
    }

    /// <summary>The value of a header of a message that <c>RabbitMQ.Client</c> read, as text.</summary>
    public static string? HeaderOf(BasicGetResult message, string name) =>
        message.BasicProperties.Headers?.TryGetValue(name, out var value) is true
            ? value is byte[] bytes ? Encoding.UTF8.GetString(bytes) : value?.ToString()
            : null;

    public async ValueTask DisposeAsync()
    {
        if (_provider is null)
        {
            return;
        }

        using (var hang = new CancellationTokenSource(TestHost.HangGuard, TimeProvider.System))
        {
            await Bus.StopAsync(hang.Token);
        }

        await _provider.DisposeAsync();
        await DeleteQueuesAndExchangesAsync();
    }

    private async Task DeleteQueuesAndExchangesAsync()
    {
        await using var connection = await ConnectAsync(CancellationToken.None);
        await using var channel = await connection.CreateChannelAsync();
        foreach (var queue in Queues)
        {
            await channel.QueueDeleteAsync(queue);
        }

        foreach (var exchange in Exchanges)
        {
            await channel.ExchangeDeleteAsync(exchange);
        }
    }

    private Task<IConnection> ConnectAsync(CancellationToken ct) =>
        new ConnectionFactory { Uri = broker }.CreateConnectionAsync(ct);

    private static async Task<uint> MessageCountAsync(IConnection connection, string queue, CancellationToken ct)
    {
        await using var channel = await connection.CreateChannelAsync(cancellationToken: ct);
        try
        {
            return (await channel.QueueDeclarePassiveAsync(queue, ct)).MessageCount;
        }
        catch (OperationInterruptedException e) when (e.ShutdownReason?.ReplyCode == _notFound)
        {
            return 0;
        }
    }

    private static async Task<BasicGetResult?> TryGetAsync(IConnection connection, string queue, CancellationToken ct)
    {
        await using var channel = await connection.CreateChannelAsync(cancellationToken: ct);
        try
        {
            return await channel.BasicGetAsync(queue, autoAck: true, ct);
        }
        catch (OperationInterruptedException e) when (e.ShutdownReason?.ReplyCode == _notFound)
        {
            return null;
        }
    }
}
