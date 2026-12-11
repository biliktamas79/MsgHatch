using Amazon.SimpleNotificationService;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MsgHatch.Channels.Broker.AmazonSns.DependencyInjection;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Tests.Unit.TestTypes;

namespace MsgHatch.Channels.Broker.AmazonSns.Tests.Unit.TestTypes;

/// <summary>
/// The host of an SNS client test: <c>UseAmazonSnsBroker</c> builds the client, and the host replaces the SNS client of the
/// AWS SDK, the options, the logger, and the exception classifiers after the setup call (section 7 of the test guide).
/// </summary>
public static class SnsHost
{
    /// <summary>Builds a host with the replaced registrations.</summary>
    /// <param name="sns">The SNS client of the AWS SDK.</param>
    /// <param name="options">The options of the client.</param>
    /// <param name="logger">The logger of the client, or null for the fake logging of the test host.</param>
    /// <param name="classifiers">The exception classifiers of the client.</param>
    /// <returns>The host. Its broker client is the one that the setup method builds.</returns>
    public static ServiceProvider Build(
        IAmazonSimpleNotificationService sns, AmazonSnsOptions options, ILogger<AmazonSnsBrokerClient>? logger = null,
        params IExceptionClassifier<AmazonSnsBrokerClient>[] classifiers)
    {
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseAmazonSnsBroker();
        services.AddSingleton(sns);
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

    /// <summary>Builds a host as <see cref="Build"/> does, and gives its broker client. The test ends the host with the test.</summary>
    public static IBrokerClient ClientOf(IAmazonSimpleNotificationService sns, AmazonSnsOptions options, ILogger<AmazonSnsBrokerClient>? logger = null) =>
        Build(sns, options, logger).GetRequiredService<IBrokerClient>();
}
