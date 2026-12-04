using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Persistence;
using MsgHatch.Subscriptions.DependencyInjection;
using MsgHatch.Subscriptions.Management;
using MsgHatch.Subscriptions.Verification;

namespace MsgHatch.Subscriptions.Api.Client.DependencyInjection;

/// <summary>
/// The setup methods of the HTTP client of the subscription management API (D227, D231, section 4.23). Each method selects
/// the HTTP client in place of the in-process default, as a scoped tenant service with its logging wrapper, through
/// <see cref="SubscriptionExtensions.UseSubscriptionQueries"/>, <see cref="SubscriptionExtensions.UseRoutingVerifier"/>, or
/// <see cref="SubscriptionExtensions.UseSubscriptionCommands"/>. So a second selection of one interface gives a setup error.
/// The options bind from the section <c>SubscriptionApiClient</c> under the root of <c>AddMsgHatch</c>, by default
/// <c>MsgHatch:SubscriptionApiClient</c>, a value from code wins, and an options error stops the start of the host.
/// <c>UseSubscriptionApiClient</c> keeps the options of the default name for both clients. A call of
/// <c>UseSubscriptionQueriesApiClient</c> or <c>UseSubscriptionCommandsApiClient</c> keeps its own named options, so the
/// two calls can give two base addresses (D385). The host adds its own handlers, for example the authentication, with
/// <c>configureHttp</c>. The client calls the routes with no <c>/me</c> (D154), and does not retry a create.
/// </summary>
public static class SubscriptionApiClientExtensions
{
    private const string _queriesClient = "MsgHatch.SubscriptionApi.Queries";
    private const string _commandsClient = "MsgHatch.SubscriptionApi.Commands";

    /// <summary>Selects the HTTP client for <see cref="ISubscriptionQueries"/>, <see cref="IRoutingVerifier"/>, and <see cref="ISubscriptionCommands"/>.</summary>
    /// <param name="builder">The builder of the setup.</param>
    /// <param name="configure">An optional change of the options in code.</param>
    /// <param name="configureHttp">An optional change of each HTTP client, for example a handler that adds a token.</param>
    /// <returns>The builder.</returns>
    public static MsgHatchBuilder UseSubscriptionApiClient(
        this MsgHatchBuilder builder, Action<SubscriptionApiClientOptions>? configure = null, Action<IHttpClientBuilder>? configureHttp = null) =>
        SelectCommands(
            SelectQueries(builder, Options.DefaultName, configure, configureHttp, nameof(UseSubscriptionApiClient)),
            Options.DefaultName,
            configure,
            configureHttp,
            nameof(UseSubscriptionApiClient));

    /// <summary>Selects the HTTP client of the API at a base address for the queries, the verifier, and the commands.</summary>
    /// <param name="builder">The builder of the setup.</param>
    /// <param name="baseAddress">The absolute URI of the host of the API.</param>
    /// <param name="configureHttp">An optional change of each HTTP client, for example a handler that adds a token.</param>
    /// <returns>The builder.</returns>
    public static MsgHatchBuilder UseSubscriptionApiClient(this MsgHatchBuilder builder, Uri baseAddress, Action<IHttpClientBuilder>? configureHttp = null) =>
        builder.UseSubscriptionApiClient(BaseAddressOf(baseAddress), configureHttp);

    /// <summary>
    /// Selects the HTTP client for <see cref="ISubscriptionQueries"/> and <see cref="IRoutingVerifier"/> only, so that the
    /// host can write in process. A verification changes no stored subscription, so it goes with the queries (D232).
    /// </summary>
    /// <param name="builder">The builder of the setup.</param>
    /// <param name="configure">An optional change of the options in code.</param>
    /// <param name="configureHttp">An optional change of the HTTP client, for example a handler that adds a token.</param>
    /// <returns>The builder.</returns>
    public static MsgHatchBuilder UseSubscriptionQueriesApiClient(
        this MsgHatchBuilder builder, Action<SubscriptionApiClientOptions>? configure = null, Action<IHttpClientBuilder>? configureHttp = null) =>
        SelectQueries(builder, _queriesClient, configure, configureHttp, nameof(UseSubscriptionQueriesApiClient));

    /// <summary>Selects the HTTP client of the API at a base address for the queries and the verifier only.</summary>
    /// <param name="builder">The builder of the setup.</param>
    /// <param name="baseAddress">The absolute URI of the host of the API.</param>
    /// <param name="configureHttp">An optional change of the HTTP client, for example a handler that adds a token.</param>
    /// <returns>The builder.</returns>
    public static MsgHatchBuilder UseSubscriptionQueriesApiClient(this MsgHatchBuilder builder, Uri baseAddress, Action<IHttpClientBuilder>? configureHttp = null) =>
        builder.UseSubscriptionQueriesApiClient(BaseAddressOf(baseAddress), configureHttp);

    /// <summary>Selects the HTTP client for <see cref="ISubscriptionCommands"/> only, so that the host can read in process.</summary>
    /// <param name="builder">The builder of the setup.</param>
    /// <param name="configure">An optional change of the options in code.</param>
    /// <param name="configureHttp">An optional change of the HTTP client, for example a handler that adds a token.</param>
    /// <returns>The builder.</returns>
    public static MsgHatchBuilder UseSubscriptionCommandsApiClient(
        this MsgHatchBuilder builder, Action<SubscriptionApiClientOptions>? configure = null, Action<IHttpClientBuilder>? configureHttp = null) =>
        SelectCommands(builder, _commandsClient, configure, configureHttp, nameof(UseSubscriptionCommandsApiClient));

    /// <summary>Selects the HTTP client of the API at a base address for <see cref="ISubscriptionCommands"/> only.</summary>
    /// <param name="builder">The builder of the setup.</param>
    /// <param name="baseAddress">The absolute URI of the host of the API.</param>
    /// <param name="configureHttp">An optional change of the HTTP client, for example a handler that adds a token.</param>
    /// <returns>The builder.</returns>
    public static MsgHatchBuilder UseSubscriptionCommandsApiClient(this MsgHatchBuilder builder, Uri baseAddress, Action<IHttpClientBuilder>? configureHttp = null) =>
        builder.UseSubscriptionCommandsApiClient(BaseAddressOf(baseAddress), configureHttp);

    private static MsgHatchBuilder SelectQueries(
        MsgHatchBuilder builder, string optionsName, Action<SubscriptionApiClientOptions>? configure, Action<IHttpClientBuilder>? configureHttp, string setupMethod)
    {
        AddHttpClient(builder, _queriesClient, optionsName, configure, configureHttp);
        return builder
            .UseSubscriptionQueries((services, key) => new HttpSubscriptionQueries(ApiOf(services, _queriesClient, optionsName), key, RegistryOf(services)), setupMethod)
            .UseRoutingVerifier((services, key) => new HttpRoutingVerifier(ApiOf(services, _queriesClient, optionsName), key, RegistryOf(services)), setupMethod);
    }

    private static MsgHatchBuilder SelectCommands(
        MsgHatchBuilder builder, string optionsName, Action<SubscriptionApiClientOptions>? configure, Action<IHttpClientBuilder>? configureHttp, string setupMethod)
    {
        AddHttpClient(builder, _commandsClient, optionsName, configure, configureHttp);
        return builder.UseSubscriptionCommands(
            (services, key) => new HttpSubscriptionCommands(ApiOf(services, _commandsClient, optionsName), key, RegistryOf(services)), setupMethod);
    }

    private static void AddHttpClient(
        MsgHatchBuilder builder, string clientName, string optionsName, Action<SubscriptionApiClientOptions>? configure, Action<IHttpClientBuilder>? configureHttp)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ApiClientSetup.AddClient<SubscriptionApiClientOptions, SubscriptionApiClientOptionsValidator>(
            builder.Services.AddOptions<SubscriptionApiClientOptions>(optionsName).BindConfiguration(builder.SectionPathOf(SubscriptionApiClientOptions.SectionKey)),
            clientName,
            configure,
            configureHttp,
            static options => (options.BaseAddress, options.Timeout));
    }

    private static SubscriptionApi ApiOf(IServiceProvider services, string clientName, string optionsName) =>
        new(ApiClientSetup.ClientOf(services, clientName), ApiClientSetup.OptionsOf<SubscriptionApiClientOptions>(services, optionsName).Prefix);

    private static IContentTypeRegistry RegistryOf(IServiceProvider services) => services.GetRequiredService<IContentTypeRegistry>();

    private static Action<SubscriptionApiClientOptions> BaseAddressOf(Uri baseAddress)
    {
        ArgumentNullException.ThrowIfNull(baseAddress);
        return options => options.BaseAddress = baseAddress;
    }
}
