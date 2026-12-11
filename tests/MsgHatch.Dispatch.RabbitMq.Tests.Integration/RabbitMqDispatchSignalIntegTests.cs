using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Dispatch.RabbitMq.Tests.Integration.TestTypes;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Tests.Unit.TestTypes;
using MsgHatch.Tests.Shared;

namespace MsgHatch.Dispatch.RabbitMq.Tests.Integration;

/// <summary>
/// The RabbitMQ signals of two DI containers on one exchange of the broker of <see cref="RabbitMqBroker"/> (D305), and a
/// lost connection. A notification that arrives before the queue of the waiting signal is bound is lost, so a test
/// notifies again until the wait completes, with real time and <see cref="TestHost.HangGuard"/>.
/// </summary>
public sealed class RabbitMqDispatchSignalIntegTests : IAsyncDisposable
{
    private const int _defaultAmqpPort = 5672;

    private static readonly DispatchTopic _topic = DispatchTopic.ForChannel(TestChannel.Id);
    private static readonly TimeSpan _reconnectPause = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan _gapBetweenNotifications = TimeSpan.FromMilliseconds(100);

    /// <summary>
    /// The channels of a host that notifies their topics at its stop (D458). With this many topics, the publisher of the
    /// notifier is still busy at the dispose, so a dispose that stops it drops topics.
    /// </summary>
    private const int _channelsOfTheStoppedHost = 1000;

    /// <summary>A real time in which a signal that ends its connection after the dispose sends its close frames.</summary>
    private static readonly TimeSpan _timeForALateClose = TimeSpan.FromMilliseconds(300);

    private readonly SignalHosts _hosts = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask DisposeAsync() => _hosts.DisposeAsync();

    [Fact(Skip = RabbitMqBroker.NotConfigured, SkipUnless = nameof(RabbitMqBroker.IsConfigured), SkipType = typeof(RabbitMqBroker))]
    public async Task WaitAsync_NotificationOfAnotherSignalOnTheExchange_CompletesTheWait()
    {
        // Arrange
        var notifier = _hosts.NewSignal();
        var wait = _hosts.NewSignal().WaitAsync(_topic, Ct);

        // Act
        var error = await NotifyUntilCompletedAsync(notifier, _topic, wait);

        // Assert
        Assert.Null(error);
    }

    [Fact(Skip = RabbitMqBroker.NotConfigured, SkipUnless = nameof(RabbitMqBroker.IsConfigured), SkipType = typeof(RabbitMqBroker))]
    public async Task WaitAsync_InboxNotificationOfAnotherSignal_CompletesOnlyTheInboxWait()
    {
        // Arrange
        var notifier = _hosts.NewSignal();
        var signal = _hosts.NewSignal();
        var channelWait = signal.WaitAsync(_topic, Ct).AsTask();
        var inboxWait = signal.WaitAsync(DispatchTopic.Inbox, Ct);

        // Act
        var error = await NotifyUntilCompletedAsync(notifier, DispatchTopic.Inbox, inboxWait);

        // Assert
        Assert.Null(error);
        Assert.False(channelWait.IsCompleted);
    }

    [Fact(Skip = RabbitMqBroker.NotConfigured, SkipUnless = nameof(RabbitMqBroker.IsConfigured), SkipType = typeof(RabbitMqBroker))]
    public async Task WaitAsync_ConnectionToTheBrokerCloses_ReturnsUnavailable()
    {
        // Arrange
        using var network = NetworkToTheBroker();
        var signal = await ConnectedSignalAsync(ThroughThe(network), _hosts.NewSignal());
        var wait = signal.WaitAsync(_topic, Ct);

        // Act
        network.DropConnections();

        // Assert
        Assert.Equal(FailureTypes.Unavailable, (await CompletedAsync(wait))?.Type);
    }

    [Fact(Skip = RabbitMqBroker.NotConfigured, SkipUnless = nameof(RabbitMqBroker.IsConfigured), SkipType = typeof(RabbitMqBroker))]
    public async Task WaitAsync_ConnectionClosedAndThePauseIsOver_CompletesForANotificationOfAnotherSignal()
    {
        // Arrange
        using var network = NetworkToTheBroker();
        var notifier = _hosts.NewSignal();
        var signal = await ConnectedSignalAsync(ThroughThe(network), notifier);
        var lost = signal.WaitAsync(_topic, Ct);
        network.DropConnections();
        await CompletedAsync(lost);
        var inThePause = await signal.WaitAsync(_topic, Ct);

        // Act
        _hosts.Time.Advance(_reconnectPause);
        await UntilAsync(() => network.Connections == 2);
        var error = await NotifyUntilCompletedAsync(notifier, _topic, signal.WaitAsync(_topic, Ct));

        // Assert
        Assert.Equal((FailureTypes.Unavailable, (Failure?)null), (inThePause?.Type, error));
    }

    [Fact(Skip = RabbitMqBroker.NotConfigured, SkipUnless = nameof(RabbitMqBroker.IsConfigured), SkipType = typeof(RabbitMqBroker))]
    public async Task DisposeAsync_ConnectedSignal_EndsItsConnectionBeforeItReturns_F13()
    {
        // Arrange
        using var network = NetworkToTheBroker();
        var host = _hosts.NewHost(ThroughThe(network));
        await ConnectedAsync(host.GetRequiredService<IDispatchSignal>(), _hosts.NewSignal());

        // Act
        await host.DisposeAsync();
        var bytesAtTheReturn = network.BytesFromTheClients;
        await Task.Delay(_timeForALateClose, TimeProvider.System, Ct);

        // Assert
        Assert.Equal(bytesAtTheReturn, network.BytesFromTheClients);
    }

    [Fact(Skip = RabbitMqBroker.NotConfigured, SkipUnless = nameof(RabbitMqBroker.IsConfigured), SkipType = typeof(RabbitMqBroker))]
    public async Task DisposeAsync_RightAfterTheNotificationsOfManyChannels_PublishesEachNotificationForTheOtherSignal_D467()
    {
        // Arrange
        var receiver = _hosts.NewSignal();
        var host = _hosts.NewHost();
        var notifier = host.GetRequiredService<IDispatchSignal>();
        await ConnectedAsync(receiver, notifier);
        DispatchTopic[] topics = [.. Enumerable.Range(1, _channelsOfTheStoppedHost).Select(i => DispatchTopic.ForChannel(new ChannelId($"Channel{i}")))];
        Task<Failure?>[] waits = [.. topics.Select(topic => receiver.WaitAsync(topic, Ct).AsTask())];
        await NotifyEachAsync(notifier, topics);

        // Act
        await host.DisposeAsync();

        // Assert
        Assert.Equal(Enumerable.Repeat<Failure?>(null, _channelsOfTheStoppedHost), await Task.WhenAll(waits).WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct));
    }

    private static async Task NotifyEachAsync(IDispatchSignal notifier, DispatchTopic[] topics)
    {
        foreach (var topic in topics)
        {
            await notifier.NotifyAsync(topic, Ct);
        }
    }

    private static TcpForwarder NetworkToTheBroker()
    {
        Assert.SkipWhen(RabbitMqBroker.Uri.Scheme == "amqps", "The forwarder of the test gives the broker another host name, which breaks TLS.");
        var broker = RabbitMqBroker.Uri;
        return new TcpForwarder(broker.Host, broker.Port > 0 ? broker.Port : _defaultAmqpPort);
    }

    /// <summary>The URI of the broker with the address of the forwarder.</summary>
    private static Uri ThroughThe(TcpForwarder network) =>
        new UriBuilder(RabbitMqBroker.Uri) { Host = "127.0.0.1", Port = network.Port }.Uri;

    /// <summary>
    /// Gives a signal of a new container that is connected to the broker: an inbox notification of another signal reached
    /// it. The tests then use the topic of a channel, so a late inbox notification changes no wait of a test.
    /// </summary>
    private Task<IDispatchSignal> ConnectedSignalAsync(Uri broker, IDispatchSignal notifier) =>
        ConnectedAsync(_hosts.NewSignal(broker), notifier);

    private static async Task<IDispatchSignal> ConnectedAsync(IDispatchSignal signal, IDispatchSignal notifier)
    {
        Assert.Null(await NotifyUntilCompletedAsync(notifier, DispatchTopic.Inbox, signal.WaitAsync(DispatchTopic.Inbox, Ct)));
        return signal;
    }

    private static async Task<Failure?> NotifyUntilCompletedAsync(IDispatchSignal notifier, DispatchTopic topic, ValueTask<Failure?> wait)
    {
        var completed = wait.AsTask();
        using var hang = new CancellationTokenSource(TestHost.HangGuard, TimeProvider.System);
        using var guard = CancellationTokenSource.CreateLinkedTokenSource(Ct, hang.Token);
        while (!completed.IsCompleted)
        {
            guard.Token.ThrowIfCancellationRequested();
            await notifier.NotifyAsync(topic, guard.Token);
            await Task.WhenAny(completed, Task.Delay(_gapBetweenNotifications, TimeProvider.System, guard.Token));
        }

        return await completed;
    }

    private static Task<Failure?> CompletedAsync(ValueTask<Failure?> wait) =>
        wait.AsTask().WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);

    private static async Task UntilAsync(Func<bool> condition)
    {
        using var hang = new CancellationTokenSource(TestHost.HangGuard, TimeProvider.System);
        using var guard = CancellationTokenSource.CreateLinkedTokenSource(Ct, hang.Token);
        while (!condition())
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20), TimeProvider.System, guard.Token);
        }
    }
}
