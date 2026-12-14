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
/// router comes from one DI scope, so the result shows the router and the resolution. The user scope names
/// <see cref="Users"/> users, and the directory gives the profile of each (D582).
/// </summary>
[MemoryDiagnoser]
public class SubscriptionRouterPerfTests
{
    private static readonly MessageType _userScopeType = new("B");

    private ServiceProvider _provider = null!;
    private AsyncServiceScope _scope;
    private IMessageRouter<PerfCompanyEvent> _router = null!;
    private ReceivedMessage<PerfCompanyEvent> _message = null!;
    private IMessageRouter<PerfUserEvent> _userRouter = null!;
    private ReceivedMessage<PerfUserEvent> _userMessage = null!;

    /// <summary>The count of the users of the user scope.</summary>
    [Params(100, 10_000)]
    public int Users { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        var scopeUsers = PerfSubscriptions.UsersOf(Users);
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        services.AddLogging();
        services.AddMsgHatch(static o => o.EnableLogging = false)
            .UseSubscriptions()
            .UseSubscriptionStore(static (_, _) => new PerfSubscriptionStore())
            .UseRecipientDirectory((_, _) => new PerfScopeDirectory(scopeUsers))
            .AddChannelType(EmailChannel.Descriptor, 1, PerfRouterJson.Default.EmailChannelSettings, new PerfEmailSettingsValidator())
            .AddMessage(PerfSubscriptions.Type.Name, 1, PerfRouterJson.Default.PerfCompanyEvent, static m => m
                .WithScope(static e => NotificationScope.ForCompany(e.Company))
                .AsChannel<PerfEmail>(
                    EmailChannel.Id, "PerfEmail", 1, PerfRouterJson.Default.PerfEmail,
                    static (_, _) => throw new NotSupportedException("The routing benchmark composes no message.")))
            .AddMessage(_userScopeType.Name, 1, PerfRouterJson.Default.PerfUserEvent, static m => m
                .WithScope(static e => NotificationScope.ForUsers(e.Users))
                .AsChannel<PerfEmail>(
                    EmailChannel.Id, "PerfEmail", 1, PerfRouterJson.Default.PerfEmail,
                    static (_, _) => throw new NotSupportedException("The routing benchmark composes no message.")));
        _provider = services.BuildServiceProvider();
        _scope = _provider.CreateAsyncScope();
        _router = _scope.ServiceProvider.GetRequiredKeyedService<IMessageRouter<PerfCompanyEvent>>(TenantKey.None);
        _message = MessageOf(PerfSubscriptions.Type, new PerfCompanyEvent(PerfSubscriptions.Acme));
        _userRouter = _scope.ServiceProvider.GetRequiredKeyedService<IMessageRouter<PerfUserEvent>>(TenantKey.None);
        _userMessage = MessageOf(_userScopeType, new PerfUserEvent([.. scopeUsers.Select(static user => user.Id)]));
        if (RouteAsync_CompanyScope() is not { IsFailure: false, Value.Count: 1 })
        {
            throw new InvalidOperationException("The first company routing did not give one route.");
        }

        if (RouteAsync_UserScope() is not { IsFailure: false, Value.Count: 1 })
        {
            throw new InvalidOperationException("The first user routing did not give one route: the company opt-out stops each user but user 1.");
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

    [Benchmark]
    public FailureOr<IReadOnlyList<MessageRoute>> RouteAsync_UserScope() => _userRouter.RouteAsync(_userMessage, default).GetAwaiter().GetResult();

    private static ReceivedMessage<TEvent> MessageOf<TEvent>(MessageType type, TEvent domainEvent) =>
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
            Tenant: null, type, ContentVersion: 1, MessageFlags.None, TraceParent: null, domainEvent);
}

/// <summary>The event of the routing benchmark, for the users of one company.</summary>
/// <param name="Company">The company of the event.</param>
public sealed record PerfCompanyEvent(CompanyId Company);

/// <summary>The event of the routing benchmark, for the named users.</summary>
/// <param name="Users">The ids of the users.</param>
public sealed record PerfUserEvent(UserId[] Users);

/// <summary>
/// The recipient directory of the routing benchmark. The users that the router asks for give the profiles that the
/// directory made before the measurement, and the users of a company give Acme with its user 1.
/// </summary>
public sealed class PerfScopeDirectory(UserProfile[] scopeUsers) : IRecipientDirectory
{
    private readonly ValueTask<FailureOr<IReadOnlyList<UserProfile>>> _scopeUsers =
        ValueTask.FromResult(FailureOr<IReadOnlyList<UserProfile>>.ForValue(scopeUsers));

    private readonly ValueTask<FailureOr<IReadOnlyList<UserProfile>>> _companyUsers =
        ValueTask.FromResult(FailureOr<IReadOnlyList<UserProfile>>.ForValue(PerfSubscriptions.UsersOf(1)));

    private readonly ValueTask<FailureOr<IReadOnlyList<CompanyProfile>>> _companies =
        ValueTask.FromResult(FailureOr<IReadOnlyList<CompanyProfile>>.ForValue(PerfSubscriptions.Companies));

    public ValueTask<FailureOr<IReadOnlyList<UserProfile>>> GetUsersAsync(IReadOnlyList<UserId> users, CancellationToken ct) => _scopeUsers;

    public ValueTask<FailureOr<IReadOnlyList<UserProfile>>> GetCompanyUsersAsync(CompanyId company, CancellationToken ct) => _companyUsers;

    public ValueTask<FailureOr<IReadOnlyList<CompanyProfile>>> GetCompaniesAsync(IReadOnlyList<CompanyId> companies, CancellationToken ct) => _companies;
}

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
[JsonSerializable(typeof(PerfUserEvent))]
[JsonSerializable(typeof(PerfEmail))]
[JsonSerializable(typeof(EmailChannelSettings))]
internal sealed partial class PerfRouterJson : JsonSerializerContext;
