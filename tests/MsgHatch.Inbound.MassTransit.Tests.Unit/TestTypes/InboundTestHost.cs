using MassTransit;
using MassTransit.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Pipeline;
using NSubstitute;
using MessageContext = MsgHatch.Domain.Delivery.MessageContext;

namespace MsgHatch.Inbound.MassTransit.Tests.Unit.TestTypes;

/// <summary>The host of the adapter tests: the two order message types, a MassTransit bus on its in-memory transport, and a substitute of <see cref="INotificationService"/>.</summary>
public static class InboundTestHost
{
    public const string Queue = "orders";

    public static readonly NotificationResult Stored = new(1, 0, []);

    public static MsgHatchBuilder AddOrderMessages(this MsgHatchBuilder builder) =>
        builder.AddMessage("OrderPlaced", 1, InboundJsonContext.Default.OrderPlaced, static _ => { })
            .AddMessage("OrderShipped", 1, InboundJsonContext.Default.OrderShipped, static _ => { });

    /// <summary>Adds the test harness of MassTransit with one receive endpoint on the queue <see cref="Queue"/>.</summary>
    public static IServiceCollection AddTestBus(this IServiceCollection services, Action<IBusRegistrationContext, IReceiveEndpointConfigurator> endpoint)
    {
        var errors = new ErrorQueueWatch();
        services.AddSingleton(errors);
        return services.AddMassTransitTestHarness(x =>
        {
            x.SetTestTimeouts(testInactivityTimeout: TimeSpan.FromSeconds(1));
            x.UsingInMemory((context, bus) =>
            {
                bus.ReceiveEndpoint(Queue, e => endpoint(context, e));
                bus.ReceiveEndpoint($"{Queue}_error", e =>
                {
                    e.ConfigureConsumeTopology = false;
                    e.Handler<OrderPlaced>(c => Recorded(errors, c));
                    e.Handler<OrderShipped>(c => Recorded(errors, c));
                });
            });
        });
    }

    /// <summary>Waits for the first message that MassTransit moves to the error queue of <see cref="Queue"/>, and gives its message id.</summary>
    public static async Task<Guid?> MessageIdInTheErrorQueue(this IServiceProvider provider, CancellationToken ct) =>
        (await provider.GetRequiredService<ErrorQueueWatch>().FirstAsync(ct)).MessageId;

    private static Task Recorded(ErrorQueueWatch errors, ConsumeContext context)
    {
        errors.Add(context);
        return Task.CompletedTask;
    }

    /// <summary>Publishes the event with its message id, and with the header when the value is not null.</summary>
    public static Task PublishWithHeader<T>(this ITestHarness harness, T message, Guid? messageId, string header, string? value, CancellationToken ct)
        where T : class =>
        harness.Bus.Publish(message, c =>
        {
            c.MessageId = messageId;
            if (value is not null)
            {
                c.Headers.Set(header, value);
            }
        }, ct);

    /// <summary>Replaces <see cref="INotificationService"/> after the setup with one substitute for all DI scopes.</summary>
    public static void ReplaceNotifications(this IServiceCollection services, INotificationService notifications) =>
        services.Replace(ServiceDescriptor.Scoped(_ => notifications));

    /// <summary>Replaces <see cref="INotificationService"/> after the setup with one substitute for each DI scope.</summary>
    public static List<INotificationService> ReplaceNotifications(this IServiceCollection services, Action<INotificationService> configure)
    {
        List<INotificationService> created = [];
        services.Replace(ServiceDescriptor.Scoped(_ =>
        {
            var notifications = Substitute.For<INotificationService>();
            configure(notifications);
            lock (created)
            {
                created.Add(notifications);
            }

            return notifications;
        }));
        return created;
    }

    public static void Processes<TEvent>(this INotificationService notifications, ErrorOr<NotificationResult> result) =>
        notifications.ProcessAsync(Arg.Any<TEvent>(), Arg.Any<MessageContext>(), Arg.Any<CancellationToken>()).Returns(result);

    public static ITestHarness Harness(this IServiceProvider provider) => provider.GetRequiredService<ITestHarness>();

    public static MassTransitInboundOptions InboundOptions(this IServiceProvider provider) =>
        provider.GetRequiredService<IOptions<MassTransitInboundOptions>>().Value;
}
