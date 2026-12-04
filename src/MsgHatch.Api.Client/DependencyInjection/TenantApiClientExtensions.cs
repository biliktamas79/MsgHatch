using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Management;

namespace MsgHatch.Api.Client.DependencyInjection;

/// <summary>
/// The setup methods of the HTTP client of the tenant API (D394, section 4.23). Each method selects the HTTP client
/// in place of the in-process defaults of <see cref="ITenantQueries"/> and <see cref="ITenantCommands"/>, as scoped
/// tenant services with their logging wrappers, through <see cref="MsgHatchBuilder.UseTenantQueries"/> and
/// <see cref="MsgHatchBuilder.UseTenantCommands"/>. So a second selection gives a setup error. The options bind
/// from the section <c>TenantApiClient</c> under the root of <c>AddMsgHatch</c>, by default
/// <c>MsgHatch:TenantApiClient</c>, a value from code wins, and an options error stops the start of the host. The
/// host adds its own handlers, for example the authentication, with <c>configureHttp</c>.
/// </summary>
public static class TenantApiClientExtensions
{
    private const string _client = "MsgHatch.TenantApi";

    /// <summary>Selects the HTTP client for <see cref="ITenantQueries"/> and <see cref="ITenantCommands"/>.</summary>
    /// <param name="builder">The builder of the setup.</param>
    /// <param name="configure">An optional change of the options in code.</param>
    /// <param name="configureHttp">An optional change of the HTTP client, for example a handler that adds a token.</param>
    /// <returns>The builder.</returns>
    public static MsgHatchBuilder UseTenantApiClient(
        this MsgHatchBuilder builder, Action<TenantApiClientOptions>? configure = null, Action<IHttpClientBuilder>? configureHttp = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ApiClientSetup.AddClient<TenantApiClientOptions, TenantApiClientOptionsValidator>(
            builder.Services.AddOptions<TenantApiClientOptions>().BindConfiguration(builder.SectionPathOf(TenantApiClientOptions.SectionKey)),
            _client,
            configure,
            configureHttp,
            static options => (options.BaseAddress, options.Timeout));
        return builder
            .UseTenantQueries(static (services, _) => new HttpTenantQueries(ApiOf(services)), nameof(UseTenantApiClient))
            .UseTenantCommands(static (services, key) => new HttpTenantCommands(ApiOf(services), key), nameof(UseTenantApiClient));
    }

    /// <summary>Selects the HTTP client of the API at a base address for <see cref="ITenantQueries"/> and <see cref="ITenantCommands"/>.</summary>
    /// <param name="builder">The builder of the setup.</param>
    /// <param name="baseAddress">The absolute URI of the host of the API.</param>
    /// <param name="configureHttp">An optional change of the HTTP client, for example a handler that adds a token.</param>
    /// <returns>The builder.</returns>
    public static MsgHatchBuilder UseTenantApiClient(this MsgHatchBuilder builder, Uri baseAddress, Action<IHttpClientBuilder>? configureHttp = null)
    {
        ArgumentNullException.ThrowIfNull(baseAddress);
        return builder.UseTenantApiClient(options => options.BaseAddress = baseAddress, configureHttp);
    }

    private static TenantApi ApiOf(IServiceProvider services) =>
        new(ApiClientSetup.ClientOf(services, _client), ApiClientSetup.OptionsOf<TenantApiClientOptions>(services, Options.DefaultName).Prefix);
}
