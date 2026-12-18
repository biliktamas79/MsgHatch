using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Templates.DependencyInjection;
using MsgHatch.Templates.Management;

namespace MsgHatch.Templates.Api.Client.DependencyInjection;

/// <summary>
/// The setup methods of the HTTP client of the template management API (D227, D231, section 4.23). Each method selects the
/// HTTP client in place of the in-process default, as a scoped tenant service with its logging wrapper, through
/// <see cref="TemplateExtensions.UseTemplateQueries"/> or <see cref="TemplateExtensions.UseTemplateCommands"/>. So a second
/// selection of one interface gives a setup error. The options bind from the section <c>TemplateApiClient</c> under the
/// root of <c>AddMsgHatch</c>, by default <c>MsgHatch:TemplateApiClient</c>, a value from code wins, and an options
/// error stops the start of the host. <c>UseTemplateApiClient</c> keeps the options of the default name for both clients.
/// A call of <c>UseTemplateQueriesApiClient</c> or <c>UseTemplateCommandsApiClient</c> keeps its own named options, so
/// the two calls can give two base addresses (D385). The host adds its own handlers, for example the authentication,
/// with <c>configureHttp</c>.
/// </summary>
public static class TemplateApiClientExtensions
{
    private const string _queriesClient = "MsgHatch.TemplateApi.Queries";
    private const string _commandsClient = "MsgHatch.TemplateApi.Commands";

    /// <summary>Selects the HTTP client for <see cref="ITemplateQueries"/> and <see cref="ITemplateCommands"/>.</summary>
    /// <param name="builder">The builder of the setup.</param>
    /// <param name="configure">An optional change of the options in code.</param>
    /// <param name="configureHttp">An optional change of each HTTP client, for example a handler that adds a token.</param>
    /// <returns>The builder.</returns>
    public static MsgHatchBuilder UseTemplateApiClient(
        this MsgHatchBuilder builder, Action<TemplateApiClientOptions>? configure = null, Action<IHttpClientBuilder>? configureHttp = null) =>
        SelectCommands(
            SelectQueries(builder, Options.DefaultName, configure, configureHttp, nameof(UseTemplateApiClient)),
            Options.DefaultName,
            configure,
            configureHttp,
            nameof(UseTemplateApiClient));

    /// <summary>Selects the HTTP client of the API at a base address for <see cref="ITemplateQueries"/> and <see cref="ITemplateCommands"/>.</summary>
    /// <param name="builder">The builder of the setup.</param>
    /// <param name="baseAddress">The absolute URI of the host of the API.</param>
    /// <param name="configureHttp">An optional change of each HTTP client, for example a handler that adds a token.</param>
    /// <returns>The builder.</returns>
    public static MsgHatchBuilder UseTemplateApiClient(this MsgHatchBuilder builder, Uri baseAddress, Action<IHttpClientBuilder>? configureHttp = null) =>
        builder.UseTemplateApiClient(BaseAddressOf(baseAddress), configureHttp);

    /// <summary>Selects the HTTP client for <see cref="ITemplateQueries"/> only, so that the host can write in process.</summary>
    /// <param name="builder">The builder of the setup.</param>
    /// <param name="configure">An optional change of the options in code.</param>
    /// <param name="configureHttp">An optional change of the HTTP client, for example a handler that adds a token.</param>
    /// <returns>The builder.</returns>
    public static MsgHatchBuilder UseTemplateQueriesApiClient(
        this MsgHatchBuilder builder, Action<TemplateApiClientOptions>? configure = null, Action<IHttpClientBuilder>? configureHttp = null) =>
        SelectQueries(builder, _queriesClient, configure, configureHttp, nameof(UseTemplateQueriesApiClient));

    /// <summary>Selects the HTTP client of the API at a base address for <see cref="ITemplateQueries"/> only.</summary>
    /// <param name="builder">The builder of the setup.</param>
    /// <param name="baseAddress">The absolute URI of the host of the API.</param>
    /// <param name="configureHttp">An optional change of the HTTP client, for example a handler that adds a token.</param>
    /// <returns>The builder.</returns>
    public static MsgHatchBuilder UseTemplateQueriesApiClient(this MsgHatchBuilder builder, Uri baseAddress, Action<IHttpClientBuilder>? configureHttp = null) =>
        builder.UseTemplateQueriesApiClient(BaseAddressOf(baseAddress), configureHttp);

    /// <summary>Selects the HTTP client for <see cref="ITemplateCommands"/> only, so that the host can read in process.</summary>
    /// <param name="builder">The builder of the setup.</param>
    /// <param name="configure">An optional change of the options in code.</param>
    /// <param name="configureHttp">An optional change of the HTTP client, for example a handler that adds a token.</param>
    /// <returns>The builder.</returns>
    public static MsgHatchBuilder UseTemplateCommandsApiClient(
        this MsgHatchBuilder builder, Action<TemplateApiClientOptions>? configure = null, Action<IHttpClientBuilder>? configureHttp = null) =>
        SelectCommands(builder, _commandsClient, configure, configureHttp, nameof(UseTemplateCommandsApiClient));

    /// <summary>Selects the HTTP client of the API at a base address for <see cref="ITemplateCommands"/> only.</summary>
    /// <param name="builder">The builder of the setup.</param>
    /// <param name="baseAddress">The absolute URI of the host of the API.</param>
    /// <param name="configureHttp">An optional change of the HTTP client, for example a handler that adds a token.</param>
    /// <returns>The builder.</returns>
    public static MsgHatchBuilder UseTemplateCommandsApiClient(this MsgHatchBuilder builder, Uri baseAddress, Action<IHttpClientBuilder>? configureHttp = null) =>
        builder.UseTemplateCommandsApiClient(BaseAddressOf(baseAddress), configureHttp);

    private static MsgHatchBuilder SelectQueries(
        MsgHatchBuilder builder, string optionsName, Action<TemplateApiClientOptions>? configure, Action<IHttpClientBuilder>? configureHttp, string setupMethod)
    {
        AddHttpClient(builder, _queriesClient, optionsName, configure, configureHttp);
        return builder.UseTemplateQueries((services, key) =>
        {
            var (api, files) = ApisOf(services, _queriesClient, optionsName);
            return new HttpTemplateQueries(api, files, key);
        }, setupMethod);
    }

    private static MsgHatchBuilder SelectCommands(
        MsgHatchBuilder builder, string optionsName, Action<TemplateApiClientOptions>? configure, Action<IHttpClientBuilder>? configureHttp, string setupMethod)
    {
        AddHttpClient(builder, _commandsClient, optionsName, configure, configureHttp);
        return builder.UseTemplateCommands((services, key) =>
        {
            var (api, files) = ApisOf(services, _commandsClient, optionsName);
            return new HttpTemplateCommands(api, files, key, services.GetRequiredService<IOptions<TemplateFileOptions>>().Value.MaxFileBytes);
        }, setupMethod);
    }

    private static void AddHttpClient(
        MsgHatchBuilder builder, string clientName, string optionsName, Action<TemplateApiClientOptions>? configure, Action<IHttpClientBuilder>? configureHttp)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ApiClientSetup.AddClient<TemplateApiClientOptions, TemplateApiClientOptionsValidator>(
            builder.Services.AddOptions<TemplateApiClientOptions>(optionsName).BindConfiguration(builder.SectionPathOf(TemplateApiClientOptions.SectionKey)),
            clientName,
            configure,
            configureHttp,
            static options => (options.BaseAddress, options.Timeout));
    }

    private static (TemplateApi Api, TemplateFileApi Files) ApisOf(IServiceProvider services, string clientName, string optionsName)
    {
        var client = ApiClientSetup.ClientOf(services, clientName);
        var prefix = ApiClientSetup.OptionsOf<TemplateApiClientOptions>(services, optionsName).Prefix;
        return (new TemplateApi(client, prefix), new TemplateFileApi(client, prefix));
    }

    private static Action<TemplateApiClientOptions> BaseAddressOf(Uri baseAddress)
    {
        ArgumentNullException.ThrowIfNull(baseAddress);
        return options => options.BaseAddress = baseAddress;
    }
}
