using Microsoft.AspNetCore.Http.Connections.Client;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Traffic;

namespace MsgHatch.Api.Client.DependencyInjection;

/// <summary>
/// The setup methods of the client of the traffic hub (D347). Each method selects the client in place of the in-process
/// default of <see cref="ITrafficQueries"/>, as a singleton tenant service with its logging wrapper, through
/// <see cref="MsgHatchBuilder.UseTrafficQueries"/>. So a second selection gives a setup error. The options bind from the
/// section <c>TrafficApiClient</c> under the root of <c>AddMsgHatch</c>, by default <c>MsgHatch:TrafficApiClient</c>, a
/// value from code wins, and an options error stops the start of the host.
/// </summary>
public static class TrafficApiClientExtensions
{
    /// <summary>Selects the client of the traffic hub for <see cref="ITrafficQueries"/>.</summary>
    /// <param name="builder">The builder of the setup.</param>
    /// <param name="configure">An optional change of the options in code, for example the access token provider.</param>
    /// <param name="configureConnection">
    /// An optional change of the other options of each connection, for example a header, a proxy, or the transports. It runs
    /// after the options of <see cref="TrafficApiClientOptions"/>, so it can replace them.
    /// </param>
    /// <returns>The builder.</returns>
    public static MsgHatchBuilder UseTrafficApiClient(
        this MsgHatchBuilder builder, Action<TrafficApiClientOptions>? configure = null, Action<HttpConnectionOptions>? configureConnection = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var options = builder.Services.AddOptions<TrafficApiClientOptions>().BindConfiguration(builder.SectionPathOf(TrafficApiClientOptions.SectionKey));
        if (configure is not null)
        {
            options.Configure(configure);
        }

        options.ValidateOnStart();
        builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<TrafficApiClientOptions>, TrafficApiClientOptionsValidator>());
        return builder.UseTrafficQueries(
            (services, _) => new HubTrafficQueries(
                services.GetRequiredService<IOptions<TrafficApiClientOptions>>().Value, configureConnection, services.GetRequiredService<TimeProvider>()),
            nameof(UseTrafficApiClient));
    }

    /// <summary>Selects the client of the traffic hub of a host at a base address for <see cref="ITrafficQueries"/>.</summary>
    /// <param name="builder">The builder of the setup.</param>
    /// <param name="baseAddress">The absolute URI of the host of the hub.</param>
    /// <param name="accessTokenProvider">An optional provider of the access token of each connection.</param>
    /// <returns>The builder.</returns>
    public static MsgHatchBuilder UseTrafficApiClient(this MsgHatchBuilder builder, Uri baseAddress, Func<Task<string?>>? accessTokenProvider = null)
    {
        ArgumentNullException.ThrowIfNull(baseAddress);
        return builder.UseTrafficApiClient(options =>
        {
            options.BaseAddress = baseAddress;
            options.AccessTokenProvider = accessTokenProvider;
        });
    }
}
