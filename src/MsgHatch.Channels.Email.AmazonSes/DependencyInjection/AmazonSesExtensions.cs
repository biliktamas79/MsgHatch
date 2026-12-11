using Amazon;
using Amazon.Runtime;
using Amazon.SimpleEmailV2;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MsgHatch.Channels.Email.DependencyInjection;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;

namespace MsgHatch.Channels.Email.AmazonSes.DependencyInjection;

/// <summary>The setup method of the Amazon SES package (section 4.7, D60).</summary>
public static class AmazonSesExtensions
{
    /// <summary>
    /// Selects Amazon SES for the email channel: the options, <see cref="AmazonSimpleEmailServiceClient"/> as the
    /// <see cref="IEmailClient"/> with its logging wrapper, the email transport, and an
    /// <see cref="IAmazonSimpleEmailServiceV2"/> client for <see cref="AmazonSesOptions.Region"/>, if the host has not
    /// registered one. The options bind from the section <c>AmazonSes</c> under the root of <c>AddMsgHatch</c>, by default
    /// <c>MsgHatch:AmazonSes</c>, and a value from code wins. The AWS SDK finds the credentials.
    /// </summary>
    /// <param name="builder">The builder of the setup.</param>
    /// <param name="configure">An optional change of the options in code.</param>
    /// <returns>The builder.</returns>
    public static MsgHatchBuilder UseAmazonSes(this MsgHatchBuilder builder, Action<AmazonSesOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var section = builder.SectionPathOf(AmazonSesOptions.SectionKey);
        var options = builder.Services.AddOptions<AmazonSesOptions>().BindConfiguration(section);
        if (configure is not null)
        {
            options.Configure(configure);
        }

        options.ValidateOnStart();
        builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<AmazonSesOptions>, AmazonSesOptionsValidator>());
        builder.Services.TryAddSingleton<IAmazonSimpleEmailServiceV2>(
            services => SesClientOf(services.GetRequiredService<IOptions<AmazonSesOptions>>().Value.Region, section));
        return builder.UseEmailClient(static services => new AmazonSimpleEmailServiceClient(
            services.GetRequiredService<IAmazonSimpleEmailServiceV2>(),
            services.GetRequiredService<IOptions<AmazonSesOptions>>(),
            services.GetService<ILogger<AmazonSimpleEmailServiceClient>>(),
            services.GetServices<IExceptionClassifier<AmazonSimpleEmailServiceClient>>()));
    }

    /// <summary>Selects Amazon SES for the email channel, with the sender address from code.</summary>
    /// <param name="builder">The builder of the setup.</param>
    /// <param name="senderEmail">The sender address, the one required option of the package.</param>
    /// <returns>The builder.</returns>
    public static MsgHatchBuilder UseAmazonSes(this MsgHatchBuilder builder, string senderEmail) =>
        builder.UseAmazonSes(o => o.SenderEmail = senderEmail);

    private static AmazonSimpleEmailServiceV2Client SesClientOf(string? region, string section) =>
        region is null
            ? SesClientOfTheRegionOfTheAwsSdk(section)
            : new AmazonSimpleEmailServiceV2Client(new AmazonSimpleEmailServiceV2Config { RegionEndpoint = RegionEndpoint.GetBySystemName(region), MaxErrorRetry = 0 });

    private static AmazonSimpleEmailServiceV2Client SesClientOfTheRegionOfTheAwsSdk(string section)
    {
        try
        {
            return new AmazonSimpleEmailServiceV2Client(new AmazonSimpleEmailServiceV2Config { MaxErrorRetry = 0 });
        }
        catch (AmazonClientException)
        {
            throw new OptionsValidationException(
                nameof(AmazonSesOptions), typeof(AmazonSesOptions),
                [$"{nameof(AmazonSesOptions.Region)}: {section}:{nameof(AmazonSesOptions.Region)} must have a value when the AWS SDK configuration has no region. Neither has one. Set {section}:{nameof(AmazonSesOptions.Region)}, or a region of the AWS SDK, for example the environment variable AWS_REGION."]);
        }
    }
}
