using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace MsgHatch;

/// <summary>
/// The setup of a named HTTP client of a management API (D236, D385). The options of a client can have their own name, so
/// the queries client and the commands client of one package can each keep the options of their own setup call. An
/// options error stops the start of the host. The client packages compile this file. Each package binds its options
/// with its own options type, so that the source generator of the configuration binder writes the bind.
/// </summary>
internal static class ApiClientSetup
{
    /// <summary>Adds the validation of the options, and the HTTP client that reads the base address and the timeout of the options.</summary>
    /// <param name="options">The bound options, with the name that the client reads.</param>
    /// <param name="clientName">The name of the HTTP client.</param>
    /// <param name="configure">An optional change of the options in code.</param>
    /// <param name="configureHttp">An optional change of the HTTP client, for example a handler that adds a token.</param>
    /// <param name="httpOf">The base address and the timeout of the options.</param>
    public static void AddClient<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] TOptions,
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TValidator>(
        OptionsBuilder<TOptions> options,
        string clientName,
        Action<TOptions>? configure,
        Action<IHttpClientBuilder>? configureHttp,
        Func<TOptions, (Uri? BaseAddress, TimeSpan Timeout)> httpOf)
        where TOptions : class
        where TValidator : class, IValidateOptions<TOptions>
    {
        if (configure is not null)
        {
            options.Configure(configure);
        }

        options.ValidateOnStart();
        options.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<TOptions>, TValidator>());
        var optionsName = options.Name;
        var http = options.Services.AddHttpClient(clientName, (services, client) =>
        {
            var (baseAddress, timeout) = httpOf(OptionsOf<TOptions>(services, optionsName));
            client.BaseAddress = WithTrailingSlash(baseAddress!);
            client.Timeout = timeout;
        });
        configureHttp?.Invoke(http);
    }

    /// <summary>Gets the options of one name.</summary>
    public static TOptions OptionsOf<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] TOptions>(
        IServiceProvider services, string name)
        where TOptions : class =>
        services.GetRequiredService<IOptionsMonitor<TOptions>>().Get(name);

    /// <summary>Makes the HTTP client of one name.</summary>
    public static HttpClient ClientOf(IServiceProvider services, string clientName) =>
        services.GetRequiredService<IHttpClientFactory>().CreateClient(clientName);

    /// <summary>Adds a slash to the end of a base address, so that a relative route keeps the path of the base address.</summary>
    public static Uri WithTrailingSlash(Uri baseAddress) =>
        baseAddress.AbsoluteUri.EndsWith('/') ? baseAddress : new Uri(baseAddress.AbsoluteUri + "/");
}
