using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Inbox;
using MsgHatch.Domain.Outbox;
using MsgHatch.Domain.Pipeline;
using MsgHatch.Domain.Routing;
using NSubstitute;

namespace MsgHatch.Tests.Unit.TestTypes;

/// <summary>
/// Shared by the pipeline tests: one router, composer, and outbox store substitute for each tenant key, which the
/// factory overloads of the setup methods give, and one inbox store substitute for each key that keeps what it gets. Each router gives <see cref="Routes"/>, each composer gives one
/// envelope for each route with the address of the route as its text, and each store keeps what it gets.
/// The test event has registrations on the test channel and the second test channel, but not on the third test channel.
/// </summary>
public sealed class PipelineDoubles
{
    private readonly Dictionary<TenantKey, IMessageRouter<TestEvent>> _routers = [];
    private readonly Dictionary<TenantKey, IEnvelopeComposer<TestEvent, TestEnvelope>> _composers = [];
    private readonly Dictionary<TenantKey, IEnvelopeComposer<TestEvent, OtherTestEnvelope>> _secondComposers = [];
    private readonly Dictionary<TenantKey, IOutboxStore> _stores = [];
    private readonly Dictionary<TenantKey, IInboxStore> _inboxes = [];

    public IReadOnlyList<MessageRoute> Routes { get; set; } = [];

    public List<OutgoingMessage> Stored { get; } = [];

    public List<ReceivedMessage> Accepted { get; } = [];

    /// <summary>The key of each router, composer, outbox store, and inbox store that a factory made, in the order of the calls.</summary>
    public List<TenantKey> CreatedKeys { get; } = [];

    public IMessageRouter<TestEvent> Router(TenantKey key) => GetOrAdd(_routers, key, NewRouter);

    public IEnvelopeComposer<TestEvent, TestEnvelope> Composer(TenantKey key) =>
        GetOrAdd(_composers, key, static () => EchoComposer<TestEvent, TestEnvelope>(static route => new TestEnvelope(TextOf(route))));

    public IEnvelopeComposer<TestEvent, OtherTestEnvelope> SecondComposer(TenantKey key) =>
        GetOrAdd(_secondComposers, key, static () => EchoComposer<TestEvent, OtherTestEnvelope>(static route => new OtherTestEnvelope(TextOf(route))));

    public IOutboxStore Store(TenantKey key) => GetOrAdd(_stores, key, NewStore);

    public IInboxStore Inbox(TenantKey key) => GetOrAdd(_inboxes, key, NewInbox);

    public ServiceProvider Build(
        TimeProvider time,
        bool enableLogging = true,
        Action<RetryOptions>? channelRetry = null,
        Action<RetryOptions>? withRetry = null,
        Action<MsgHatchBuilder>? more = null)
    {
        var services = TestHost.CreateServices(time);
        var builder = services.AddMsgHatch(o => o.EnableLogging = enableLogging)
            .AddTestChannel()
            .AddSecondTestChannel()
            .AddThirdTestChannel()
            .UseOutboxStore((_, key) => Store(key))
            .UseOutboxDispatchStore(static _ => Substitute.For<IOutboxDispatchStore>())
            .UseInboxStore((_, key) => Inbox(key))
            .AddMessage("TestEvent", 2, TestJsonContext.Default.TestEvent, m => m
                .WithRouter((_, key) => Router(key))
                .AsChannel(
                    TestChannel.Id, "TestEnvelope", 1, TestJsonContext.Default.TestEnvelope, (_, key) => Composer(key),
                    channelRetry, channel => channel.WithRetry(o => withRetry?.Invoke(o)))
                .AsChannel(
                    TestChannel.SecondId, "OtherEnvelope", 1, TestJsonContext.Default.OtherTestEnvelope,
                    (_, key) => SecondComposer(key)));
        more?.Invoke(builder);
        return services.Build();
    }

    public static string TextOf(MessageRoute route) => route.Address ?? route.Target.Id;

    private TValue GetOrAdd<TValue>(Dictionary<TenantKey, TValue> values, TenantKey key, Func<TValue> create)
    {
        if (!values.TryGetValue(key, out var value))
        {
            value = create();
            values.Add(key, value);
            CreatedKeys.Add(key);
        }

        return value;
    }

    public static IMessageRouter<TEvent> RouterGiving<TEvent>(Func<IReadOnlyList<MessageRoute>> routes)
    {
        var router = Substitute.For<IMessageRouter<TEvent>>();
        router.RouteAsync(default!, default)
            .ReturnsForAnyArgs(_ => ValueTask.FromResult(FailureOr<IReadOnlyList<MessageRoute>>.ForValue(routes())));
        return router;
    }

    private IMessageRouter<TestEvent> NewRouter() => RouterGiving<TestEvent>(() => Routes);

    public static IEnvelopeComposer<TEvent, TEnvelope> EchoComposer<TEvent, TEnvelope>(Func<MessageRoute, TEnvelope> envelopeOf)
    {
        var composer = Substitute.For<IEnvelopeComposer<TEvent, TEnvelope>>();
        composer.ComposeAsync(default!, default, default)
            .ReturnsForAnyArgs(call => ValueTask.FromResult(FailureOr<IReadOnlyList<FailureOr<TEnvelope>>>.ForValue(
                [.. call.ArgAt<ReadOnlyMemory<MessageRoute>>(1).ToArray().Select(route => FailureOr<TEnvelope>.ForValue(envelopeOf(route)))])));
        return composer;
    }

    private IInboxStore NewInbox()
    {
        var inbox = Substitute.For<IInboxStore>();
        inbox.AddAsync(default!, default)
            .ReturnsForAnyArgs(call =>
            {
                Accepted.Add(call.ArgAt<ReceivedMessage>(0));
                return ValueTask.FromResult<Failure?>(null);
            });
        return inbox;
    }

    private IOutboxStore NewStore()
    {
        var store = Substitute.For<IOutboxStore>();
        store.AddAsync(default!, default)
            .ReturnsForAnyArgs(call =>
            {
                Stored.AddRange(call.ArgAt<IReadOnlyList<OutgoingMessage>?>(0) ?? []);
                return ValueTask.FromResult<Failure?>(null);
            });
        return store;
    }
}
