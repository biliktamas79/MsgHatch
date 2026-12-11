using ExampleApp.Channels;
using ExampleApp.Traffic;
using System.Security.Claims;
using JasperFx.CodeGeneration;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using MsgHatch.AspNetCore;
using MsgHatch.Channels.Email;
using MsgHatch.Channels.SignalR;
using MsgHatch.Channels.Broker.DependencyInjection;
using MsgHatch.Channels.Broker.Wolverine.DependencyInjection;
using MsgHatch.Domain.Identity;
using MsgHatch.Channels.Email.DependencyInjection;
using MsgHatch.Channels.SignalR.DependencyInjection;
using MsgHatch.Subscriptions.AspNetCore;
using MsgHatch.Templates.AspNetCore;
using OpenTelemetry;
using Wolverine;

namespace ExampleApp;

/// <summary>
/// The web app of the example, in one process with both roles (D101, D102): the event consumer, the publishers of email,
/// SignalR, and the broker, the subscription endpoints, the delivery endpoints, the registry endpoints, the template
/// endpoints, the SignalR hub of the notifications, the traffic hub of the library (D349), the hub of the traffic
/// simulator, and the health endpoints (D430).
/// </summary>
public static class ExampleApplication
{
    /// <summary>The prefix of the subscription endpoints.</summary>
    public const string SubscriptionsPrefix = "/api/subscriptions";

    /// <summary>
    /// The policy and the role of the administrator routes of the subscriptions, which accept each company id and user id
    /// (HB-08). The <c>/me</c> routes need no role.
    /// </summary>
    public const string SubscriptionAdmin = "SubscriptionAdmin";

    /// <summary>The prefix of the three route groups of the delivery endpoints (section 4.19, D475).</summary>
    public const string DeliveryPrefix = "/api/delivery";

    /// <summary>The policy and the role of the overview and the actions of the delivery endpoints (D165).</summary>
    public const string DeliveryAdmin = "DeliveryAdmin";

    /// <summary>The policy and the role of the content routes of the delivery endpoints, which show events and envelopes (D109, D165).</summary>
    public const string DeliveryContent = "DeliveryContent";

    /// <summary>The prefix of the registry endpoints (section 4.20).</summary>
    public const string RegistryPrefix = "/api/registry";

    /// <summary>The policy and the role of the registry endpoints, which change the registry settings (D170).</summary>
    public const string RegistryAdmin = "RegistryAdmin";

    /// <summary>The prefix of the tenant endpoints (D394).</summary>
    public const string TenantsPrefix = "/api/tenants";

    /// <summary>The policy and the role of the tenant endpoints, which add, change, and delete the tenants of the tenant registry (D394).</summary>
    public const string TenantRegistryAdmin = "TenantRegistryAdmin";

    /// <summary>The prefix of the template endpoints (section 4.22).</summary>
    public const string TemplatesPrefix = "/api/templates";

    /// <summary>The policy and the role of the template endpoints, which change the email texts (D225).</summary>
    public const string TemplateAdmin = "TemplateAdmin";

    /// <summary>The route of the SignalR hub.</summary>
    public const string HubRoute = "/hubs/notifications";

    /// <summary>The route of the health endpoint with each check.</summary>
    public const string HealthRoute = "/health";

    /// <summary>The tag and the route suffix of the checks of a liveness probe: the dispatch loops of the process.</summary>
    public const string LiveTag = "live";

    /// <summary>The tag and the route suffix of the checks of a readiness probe: the stores, the backlog, and the channels.</summary>
    public const string ReadyTag = "ready";

    /// <summary>Registers the services of the example, and maps its endpoints.</summary>
    /// <param name="builder">The builder of the web app.</param>
    /// <returns>The web app, not started.</returns>
    public static WebApplication Build(WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Services.AddExampleMsgHatch()
            .WithDispatchHealthCheck(static o => o.Tags.Add(LiveTag))
            .WithInboxStoreHealthCheck(static o => o.Tags.Add(ReadyTag))
            .WithOutboxStoreHealthCheck(static o => o.Tags.Add(ReadyTag))
            .WithOutboxBacklogHealthCheck(static o => o.Tags.Add(ReadyTag))
            .UseEmailClient<LogEmailClient>()
            .WithEmailHealthCheck(static o => o.Tags.Add(ReadyTag))
            .UseSignalR<NotificationHub>()
            .WithSignalRHealthCheck(static o => o.Tags.Add(ReadyTag))
            .UseWolverineBroker()
            .WithBrokerHealthCheck(static o => o.Tags.Add(ReadyTag))
            .UseTrafficMonitoring()
            .ConfigureInboxDispatch(static o => o.EnablePolling = false)
            .ConfigureOutboxDispatch(static o => o.EnablePolling = false);
        builder.Services.AddTrafficSimulator();
        builder.Services.Configure<TrafficHubOptions>(static o => o.CanWatch = TrafficAccess.CanWatch);
        builder.Services.AddWolverine(ConfigureWolverine);
        builder.Services.AddHostedService<MsgHatchWorker>();
        builder.Services.AddExampleTelemetry().UseOtlpExporter();
        builder.Services.AddAuthentication().AddJwtBearer();
        builder.Services.AddAuthorization(static options =>
        {
            options.AddPolicy(DeliveryAdmin, static policy => policy.RequireRole(DeliveryAdmin));
            options.AddPolicy(DeliveryContent, static policy => policy.RequireRole(DeliveryContent));
            options.AddPolicy(RegistryAdmin, static policy => policy.RequireRole(RegistryAdmin));
            options.AddPolicy(TemplateAdmin, static policy => policy.RequireRole(TemplateAdmin));
            options.AddPolicy(TenantRegistryAdmin, static policy => policy.RequireRole(TenantRegistryAdmin));
            options.AddPolicy(SubscriptionAdmin, static policy => policy.RequireRole(SubscriptionAdmin));
        });

        var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapHub<NotificationHub>(HubRoute);
        app.MapMsgHatchTraffic().RequireAuthorization();
        app.MapHub<TrafficSimulatorHub>(TrafficSimulatorNames.HubRoute);
        app.MapMsgHatchSubscriptions(SubscriptionsPrefix).RequireAuthorization(SubscriptionAdmin);
        app.MapMsgHatchMySubscriptions(MeOptions, SubscriptionsPrefix).RequireAuthorization();
        app.MapMsgHatchDelivery(DeliveryPrefix).RequireAuthorization(DeliveryAdmin);
        app.MapMsgHatchDeliveryContent(DeliveryPrefix).RequireAuthorization(DeliveryContent);
        app.MapMsgHatchDeliveryGlobal(DeliveryPrefix).RequireAuthorization(DeliveryAdmin);
        app.MapMsgHatchRegistry(RegistryPrefix).RequireAuthorization(RegistryAdmin);
        app.MapMsgHatchTemplates(TemplatesPrefix).RequireAuthorization(TemplateAdmin);
        app.MapMsgHatchTenants(TenantsPrefix).RequireAuthorization(TenantRegistryAdmin);
        app.MapHealthChecks(HealthRoute).AllowAnonymous();
        app.MapHealthChecks($"{HealthRoute}/{LiveTag}", ProbeOf(LiveTag)).AllowAnonymous();
        app.MapHealthChecks($"{HealthRoute}/{ReadyTag}", ProbeOf(ReadyTag)).AllowAnonymous();
        return app;
    }

    /// <summary>The options of a probe endpoint: only the checks with the tag of the probe.</summary>
    private static HealthCheckOptions ProbeOf(string tag) => new() { Predicate = registration => registration.Tags.Contains(tag) };

    /// <summary>
    /// The <c>/me</c> routes: the user and the tenant of the token, and the channels Email and SignalR, so an end user cannot
    /// name the broker (D385). The host has a tenant source, so it must set the tenant (D476).
    /// </summary>
    private static void MeOptions(MySubscriptionEndpointOptions options)
    {
        options.CurrentUser = CurrentUser;
        options.CurrentTenant = CurrentTenant;
        options.Channels.Add(EmailChannel.Id);
        options.Channels.Add(SignalRChannel.Id);
    }

    /// <summary>Gives the user id of a caller from the claim that <c>dotnet user-jwts create --name</c> sets (D158).</summary>
    /// <param name="caller">The signed-in caller.</param>
    /// <returns>The user id, or null when the caller has no valid one.</returns>
    public static UserId? CurrentUser(ClaimsPrincipal caller)
    {
        ArgumentNullException.ThrowIfNull(caller);
        var user = UserId.Create(caller.FindFirstValue(ClaimTypes.NameIdentifier));
        return user.IsFailure ? null : user.Value;
    }

    /// <summary>
    /// Gives the tenant of a caller from the claim <see cref="TrafficAccess.TenantClaim"/>, which the traffic rules also read.
    /// A token with no such claim, or with a tenant id that is not valid, gives null, so the <c>/me</c> routes use the data
    /// of no tenant.
    /// </summary>
    /// <param name="caller">The signed-in caller.</param>
    /// <returns>The tenant, or null.</returns>
    public static TenantId? CurrentTenant(ClaimsPrincipal caller)
    {
        ArgumentNullException.ThrowIfNull(caller);
        var tenant = TenantId.Create(caller.FindFirstValue(TrafficAccess.TenantClaim));
        return tenant.IsFailure ? null : tenant.Value;
    }

    private static void ConfigureWolverine(WolverineOptions options)
    {
        // Wolverine routes each message type with a local handler to a local queue by convention, so the Notice of the broker needs no route.
        options.Discovery.DisableConventionalDiscovery().IncludeType<BrokerMessageLogger>();
        options.CodeGeneration.TypeLoadMode = TypeLoadMode.Dynamic;
        options.Durability.UseSyncRetryBlock = true;
    }
}
