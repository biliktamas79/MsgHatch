using ExampleApp.Recipients;
using ExampleApp.Startup;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Channels.Broker;
using MsgHatch.Channels.Email;
using MsgHatch.Channels.SignalR;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Outbox;
using MsgHatch.Domain.Pipeline;
using MsgHatch.Domain.Routing;
using MsgHatch.Subscriptions.Management;
using MsgHatch.Subscriptions.Resolution;
using static ExampleApp.Tests.Unit.TestTypes.ExampleHost;
using MsgHatch.Domain.Management;
using MsgHatch.Domain.Persistence;

namespace ExampleApp.Tests.Unit.TestTypes;

/// <summary>
/// Shared by the tests that run events through a container of the example: the seed of one tenant, the process of an
/// event, and the outgoing messages that the outbox stores, read with a claim of each channel.
/// </summary>
public static class ExampleProcess
{
    /// <summary>Writes the shared scenario into the directory and the subscription store of one tenant.</summary>
    public static async Task SeedScenarioAsync(this IServiceProvider provider, TenantKey key)
    {
        await using var scope = provider.CreateAsyncScope();
        await ExampleStartup.SeedAsync(DirectoryOf(scope.ServiceProvider, key), CommandsOf(scope.ServiceProvider, key), Ct);
    }

    /// <summary>
    /// Stores the tenants in the tenant registry of the example, as the startup does for the tenants of the traffic
    /// simulator, so the check of the tenant of an event knows them (D479).
    /// </summary>
    public static async Task SaveTenantsAsync(this IServiceProvider provider, params string[] tenants)
    {
        await using var scope = provider.CreateAsyncScope();
        var commands = scope.ServiceProvider.GetRequiredService<ITenantCommands>();
        foreach (var tenant in tenants)
        {
            Assert.Null((await commands.SaveTenantAsync(new TenantEntry
            {
                Tenant = new TenantId(tenant),
                DisplayName = tenant,
                Description = "A tenant of the test.",
                Revision = 0,
                LastModifiedAtUtc = default,
            }, Ct)).Failure);
        }
    }

    public static ExampleRecipientDirectory DirectoryOf(IServiceProvider provider, TenantKey key) =>
        ActivatorUtilities.CreateInstance<ExampleRecipientDirectory>(provider, key);

    public static ISubscriptionCommands CommandsOf(IServiceProvider provider, TenantKey key) =>
        provider.GetRequiredKeyedService<ISubscriptionCommands>(key);

    public static async Task<FailureOr<NotificationResult>> ProcessAsync<TEvent>(this IServiceProvider provider, TEvent domainEvent, TenantId? tenant = null)
    {
        await using var scope = provider.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<INotificationService>()
            .ProcessAsync(domainEvent, new MessageContext(Guid.NewGuid(), tenant), Ct);
    }

    public static async Task<FailureOr<Guid>> AcceptAsync<TEvent>(this IServiceProvider provider, TEvent domainEvent, TenantId? tenant = null)
    {
        await using var scope = provider.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<INotificationService>().AcceptAsync(domainEvent, new MessageContext(Guid.NewGuid(), tenant), Ct);
    }

    /// <summary>
    /// The outgoing messages of the email, SignalR, and broker channels as text, in the order of the text: an email as
    /// <c>{tenant} email {to} {html|text} {subject}</c>, and another message as <c>{tenant} {channel} {u|c}:{id}
    /// {language source} {message type}</c>.
    /// </summary>
    public static async Task<IReadOnlyList<string>> StoredAsync(this IServiceProvider provider, DateTime nowUtc)
    {
        var store = provider.GetRequiredService<IOutboxDispatchStore>();
        List<string> stored = [];
        foreach (var channel in new[] { EmailChannel.Id, SignalRChannel.Id, BrokerChannel.Id })
        {
            var claim = await store.ClaimDueAsync(channel, 1000, nowUtc, TimeSpan.FromMinutes(1), Ct);
            stored.AddRange(claim.Value.Messages.Select(Describe));
        }

        return [.. stored.Order(StringComparer.Ordinal)];
    }

    private static string Describe(OutgoingMessage message) => message.Content switch
    {
        EmailMessage email => $"{message.Tenant?.Value ?? "-"} email {string.Join(", ", email.To)} {(email.HtmlBody is null ? "text" : "html")} {email.Subject}",
        _ => $"{message.Tenant?.Value ?? "-"} {message.Channel.Name} {(message.Target.Kind == DeliveryTargetKind.User ? "u" : "c")}:{message.Target.Id} "
            + $"{((ResolutionTrace)message.Trace!).Language} {message.Type.Name}",
    };
}
