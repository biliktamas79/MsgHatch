using Amazon.SimpleEmailV2;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MsgHatch.Channels.Email.AmazonSes.DependencyInjection;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Tests.Unit.TestTypes;

namespace MsgHatch.Channels.Email.AmazonSes.Tests.Unit.TestTypes;

/// <summary>
/// The host of an SES client test: <c>UseAmazonSes</c> builds the client, and the host replaces the SES client of the AWS SDK,
/// the options, the logger, and the exception classifiers after the setup call (section 7 of the test guide).
/// </summary>
public static class SesHost
{
    /// <summary>Builds a host with the replaced registrations.</summary>
    /// <param name="ses">The SES client of the AWS SDK.</param>
    /// <param name="options">The options of the client.</param>
    /// <param name="logger">The logger of the client, or null for the fake logging of the test host.</param>
    /// <param name="classifiers">The exception classifiers of the client.</param>
    /// <returns>The host. Its email client is the one that the setup method builds.</returns>
    public static ServiceProvider Build(
        IAmazonSimpleEmailServiceV2 ses, AmazonSesOptions options, ILogger<AmazonSimpleEmailServiceClient>? logger = null,
        params IExceptionClassifier<AmazonSimpleEmailServiceClient>[] classifiers)
    {
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseAmazonSes();
        services.AddSingleton(ses);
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
    public static IEmailClient ClientOf(
        IAmazonSimpleEmailServiceV2 ses, AmazonSesOptions options, ILogger<AmazonSimpleEmailServiceClient>? logger = null) =>
        Build(ses, options, logger).GetRequiredService<IEmailClient>();
}
