using AdminUiExample.Components;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using MsgHatch.AdminUI.Blazor;
using MsgHatch.AdminUI.Blazor.DependencyInjection;
using MsgHatch.Api.Client;
using MsgHatch.Api.Client.DependencyInjection;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Subscriptions.AdminUI.Blazor;
using MsgHatch.Subscriptions.AdminUI.Blazor.DependencyInjection;
using MsgHatch.Subscriptions.Api.Client.DependencyInjection;
using MsgHatch.Templates.AdminUI.Blazor;
using MsgHatch.Templates.AdminUI.Blazor.DependencyInjection;
using MsgHatch.Templates.Api.Client.DependencyInjection;
using MsgHatch.Templates.Liquid.AdminUI.Blazor.DependencyInjection;

namespace AdminUiExample;

/// <summary>
/// The Interactive Server host of the admin UIs (D239). It has no message type and no store: it calls the subscription,
/// template, registry, and delivery APIs of <c>ExampleApp</c> through the HTTP clients, for all reads and writes (D235),
/// and watches the live traffic through the client of the traffic hub, with the token of its options (D349).
/// </summary>
public static class AdminUiApplication
{
    /// <summary>The assemblies of the admin pages, which the router of the host maps.</summary>
    public static readonly System.Reflection.Assembly[] AdminAssemblies =
        [typeof(SubscriptionAdminRoutes).Assembly, typeof(TemplateAdminRoutes).Assembly, typeof(RegistryAdminRoutes).Assembly];

    /// <summary>Registers the services of the example, and maps its pages.</summary>
    /// <param name="builder">The builder of the web app.</param>
    /// <returns>The web app, not started.</returns>
    public static WebApplication Build(WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Services.AddOptions<AdminUiExampleOptions>().BindConfiguration(AdminUiExampleOptions.SectionName).ValidateOnStart();
        builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<AdminUiExampleOptions>, AdminUiExampleOptionsValidator>());
        builder.Services.AddTransient<ApiTokenHandler>();
        builder.Services.AddMsgHatch(static o => o.Roles = MsgHatchRoles.None)
            .UseSubscriptionApiClient(configureHttp: static http => http.AddHttpMessageHandler<ApiTokenHandler>())
            .UseTemplateApiClient(configureHttp: static http => http.AddHttpMessageHandler<ApiTokenHandler>())
            .UseRegistryApiClient(configureHttp: static http => http.AddHttpMessageHandler<ApiTokenHandler>())
            .UseTenantApiClient(configureHttp: static http => http.AddHttpMessageHandler<ApiTokenHandler>())
            .UseDeliveryApiClient(configureHttp: static http => http.AddHttpMessageHandler<ApiTokenHandler>())
            .UseTrafficApiClient();
        builder.Services.AddOptions<TrafficApiClientOptions>().Configure<IOptions<AdminUiExampleOptions>>(static (traffic, example) =>
            traffic.AccessTokenProvider = () => Task.FromResult<string?>(example.Value.TrafficTokenOrApiToken));
        builder.Services.AddMsgHatchAdminUI().AddMsgHatchSubscriptionsAdminUI().AddMsgHatchTemplatesAdminUI().AddLiquidTemplateEditor();
        // The template editor sends the whole text two times with each key, and 4 MiB holds an ASCII text of about 1,000,000 characters (D585)
        builder.Services.AddRazorComponents().AddInteractiveServerComponents()
            .AddHubOptions(static options => options.MaximumReceiveMessageSize = 4 * 1024 * 1024);
        // ponytail: the example has no sign-in and listens only on localhost, so its policy admits each caller; a real host requires its admin role
        builder.Services.AddAuthorization(static options => options.AddPolicy(AdminUIPolicy.Name, static policy => policy.RequireAssertion(static _ => true)));
        builder.Services.AddCascadingAuthenticationState();

        var app = builder.Build();
        app.UseAuthorization();
        app.UseAntiforgery();
        app.MapStaticAssets();
        app.MapRazorComponents<App>().AddInteractiveServerRenderMode().AddAdditionalAssemblies(AdminAssemblies);
        return app;
    }
}
