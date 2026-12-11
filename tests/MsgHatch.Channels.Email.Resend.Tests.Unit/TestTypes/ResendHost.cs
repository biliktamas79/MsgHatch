using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MsgHatch.Channels.Email.Resend.DependencyInjection;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Tests.Unit.TestTypes;

namespace MsgHatch.Channels.Email.Resend.Tests.Unit.TestTypes;

/// <summary>
/// The host of a Resend client test: <c>UseResend</c> builds the client, and the host replaces the HTTP client factory, the
/// options, the logger, and the exception classifiers after the setup call (section 7 of the test guide).
/// </summary>
public static class ResendHost
{
    /// <summary>Builds a host with the replaced registrations.</summary>
    /// <param name="clients">The HTTP client factory of the client.</param>
    /// <param name="options">The options of the client.</param>
    /// <param name="logger">The logger of the client, or null for the fake logging of the test host.</param>
    /// <param name="classifiers">The exception classifiers of the client.</param>
    /// <returns>The host. Its email client is the one that the setup method builds.</returns>
    public static ServiceProvider Build(
        IHttpClientFactory clients, ResendOptions options, ILogger<ResendEmailClient>? logger = null,
        params IExceptionClassifier<ResendEmailClient>[] classifiers)
    {
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseResend();
        services.AddSingleton(clients);
        services.AddSingleton(Options.Create(options));
        if (logger is not null)
        {
            services.AddSingleton(logger);
        }

        foreach (var classifier in classifiers)
        {
            services.AddSingleton(classifier);
        }

        return services.Build();
    }

    /// <summary>Builds a host as <see cref="Build"/> does, and gives its email client. The test ends the host with the test.</summary>
    public static IEmailClient ClientOf(IHttpClientFactory clients, ResendOptions options, ILogger<ResendEmailClient>? logger = null) =>
        Build(clients, options, logger).GetRequiredService<IEmailClient>();
}
