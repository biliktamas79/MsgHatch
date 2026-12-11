using System.Text.Json.Serialization;
using BenchmarkDotNet.Attributes;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Channels.Email;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Routing;
using MsgHatch.Subscriptions.DependencyInjection;

namespace MsgHatch.Subscriptions.Tests.Performance;

/// <summary>
/// The routing of one event with the company scope of Acme through the subscription router (section 4.11, D554), on a
/// store and a directory that give results that they made before the measurement. The email channel has no group
/// delivery, so the router reads the company, the users of the company, and the subscriptions. Logging is off, and the
/// router comes from one DI scope, so the result shows the router and the resolution.
/// </summary>
[MemoryDiagnoser]
public class SubscriptionRouterPerfTests
{
    private ServiceProvider _provider = null!;
    private AsyncServiceScope _scope;
    private IMessageRouter<PerfCompanyEvent> _router = null!;
    private ReceivedMessage<PerfCompanyEvent> _message = null!;

    [GlobalSetup]
    public void Setup()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        services.AddLogging();
        services.AddMsgHatch(static o => o.EnableLogging = false)
            .UseSubscriptions()
            .UseSubscriptionStore(static (_, _) => new PerfSubscriptionStore())
            .UseRecipientDirectory(static (_, _) => new PerfRecipientDirectory())
            .AddChannelType(EmailChannel.Descriptor, 1, PerfRouterJson.Default.EmailChannelSettings, new PerfEmailSettingsValidator())
            .AddMessage(PerfSubscriptions.Type.Name, 1, PerfRouterJson.Default.PerfCompanyEvent, static m => m
                .WithScope(static e => NotificationScope.ForCompany(e.Company))
                .AsChannel<PerfEmail>(
                    EmailChannel.Id, "PerfEmail", 1, PerfRouterJson.Default.PerfEmail,
                    static (_, _) => throw new NotSupportedException("The routing benchmark composes no message.")));
        _provider = services.BuildServiceProvider();
        _scope = _provider.CreateAsyncScope();
        _router = _scope.ServiceProvider.GetRequiredKeyedService<IMessageRouter<PerfCompanyEvent>>(TenantKey.None);
        _message = MessageOf(new PerfCompanyEvent(PerfSubscriptions.Acme));
        if (RouteAsync_CompanyScope() is not { IsFailure: false, Value.Count: 1 })
        {
            throw new InvalidOperationException("The first routing did not give one route.");
        }
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _scope.Dispose();
        _provider.Dispose();
    }

    [Benchmark]
    public FailureOr<IReadOnlyList<MessageRoute>> RouteAsync_CompanyScope() => _router.RouteAsync(_message, default).GetAwaiter().GetResult();

    private static ReceivedMessage<PerfCompanyEvent> MessageOf(PerfCompanyEvent domainEvent) =>
        new(
            SchemaVersion: 1,
            new DeliveryState
            {
                Id = Guid.Parse("4f2c8a31-6b0e-4d7a-9e15-2a8c3f6d1b70"),
                Status = DeliveryStatus.Pending,
                TryCount = 0,
                MaxTryCount = 8,
                CreatedAtUtc = DateTime.UnixEpoch,
                LastTryAtUtc = null,
                NextTryAtUtc = DateTime.UnixEpoch,
                LeaseUntilUtc = null,
                ExpiresAtUtc = null,
                LastError = null,
            },
            Tenant: null, PerfSubscriptions.Type, ContentVersion: 1, MessageFlags.None, TraceParent: null, domainEvent);
}

/// <summary>The event of the routing benchmark, for the users of one company.</summary>
/// <param name="Company">The company of the event.</param>
public sealed record PerfCompanyEvent(CompanyId Company);

/// <summary>The envelope of the routing benchmark, which no composer makes.</summary>
/// <param name="Text">The text.</param>
public sealed record PerfEmail(string Text);

/// <summary>Accepts each email settings value of the routing benchmark.</summary>
public sealed class PerfEmailSettingsValidator : IChannelSettingsValidator
{
    public ChannelId Channel => EmailChannel.Id;

    public Failure? Validate(ChannelSettings settings, ChannelFeatures features) => null;
}

[JsonSerializable(typeof(PerfCompanyEvent))]
[JsonSerializable(typeof(PerfEmail))]
[JsonSerializable(typeof(EmailChannelSettings))]
internal sealed partial class PerfRouterJson : JsonSerializerContext;
