using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MsgHatch.Channels.Email.Smtp.DependencyInjection;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Tests.Unit.TestTypes;
using DomainTestHost = MsgHatch.Tests.Unit.TestTypes.TestHost;

namespace MsgHatch.Channels.Email.Smtp.Tests.Unit.TestTypes;

/// <summary>
/// The host of an SMTP client test: <c>UseSmtp</c> builds the client, and the host replaces the options, the logger, the
/// clock, the token source, and the exception classifiers after the setup call (section 7 of the test guide).
/// </summary>
internal static class SmtpHost
{
    /// <summary>Builds a host with the replaced registrations. The clock is the system clock when <paramref name="timeProvider"/> is null.</summary>
    public static ServiceProvider Build(
        SmtpOptions options, ILogger<SmtpEmailClient>? logger = null, IExceptionClassifier<SmtpEmailClient>[]? classifiers = null,
        TimeProvider? timeProvider = null, ISmtpAccessTokenSource? tokenSource = null)
    {
        var services = DomainTestHost.CreateServices();
        services.AddMsgHatch().UseSmtp();
        services.AddSingleton(Options.Create(options));
        services.AddSingleton(timeProvider ?? TimeProvider.System);
        if (logger is not null)
        {
            services.AddSingleton(logger);
        }

        if (tokenSource is not null)
        {
            services.AddSingleton(tokenSource);
        }

        foreach (var classifier in classifiers ?? [])
        {
            services.AddSingleton(classifier);
        }

        return services.Build();
    }

    /// <summary>Builds a host as <see cref="Build"/> does, and gives its SMTP client. The test ends the host with the test.</summary>
    public static SmtpEmailClient ClientOf(
        SmtpOptions options, ILogger<SmtpEmailClient>? logger = null, IExceptionClassifier<SmtpEmailClient>[]? classifiers = null,
        TimeProvider? timeProvider = null, ISmtpAccessTokenSource? tokenSource = null) =>
        Build(options, logger, classifiers, timeProvider, tokenSource).GetRequiredService<SmtpEmailClient>();
}
