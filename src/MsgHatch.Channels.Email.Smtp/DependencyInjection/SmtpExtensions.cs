using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MsgHatch.Channels.Email.DependencyInjection;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;

namespace MsgHatch.Channels.Email.Smtp.DependencyInjection;

/// <summary>The setup methods of the SMTP package (section 4.7, D60, D61).</summary>
public static class SmtpExtensions
{
    /// <summary>
    /// Selects SMTP for the email channel: the options, <see cref="SmtpEmailClient"/> as the <see cref="IEmailClient"/>
    /// with its logging wrapper, and the email transport. The options bind from the section <c>Smtp</c> under the root of
    /// <c>AddMsgHatch</c>, by default <c>MsgHatch:Smtp</c>, and a value from code wins. An empty <see cref="SmtpOptions.Port"/>
    /// becomes 587 for <see cref="SmtpTls.StartTls"/>, 465 for <see cref="SmtpTls.Implicit"/>, and 25 for <see cref="SmtpTls.None"/>.
    /// The client is a singleton of its own, so that DI disposes it.
    /// </summary>
    /// <param name="builder">The builder of the setup.</param>
    /// <param name="configure">An optional change of the options in code.</param>
    /// <returns>The builder.</returns>
    public static MsgHatchBuilder UseSmtp(this MsgHatchBuilder builder, Action<SmtpOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var options = builder.Services.AddOptions<SmtpOptions>().BindConfiguration(builder.SectionPathOf(SmtpOptions.SectionKey));
        if (configure is not null)
        {
            options.Configure(configure);
        }

        options.PostConfigure(static o => o.Port ??= DefaultPortOf(o.Tls));
        options.ValidateOnStart();
        builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<SmtpOptions>, SmtpOptionsValidator>());
        builder.Services.TryAddSingleton(static services => new SmtpEmailClient(
            services.GetRequiredService<IOptions<SmtpOptions>>(),
            services.GetService<ILogger<SmtpEmailClient>>(),
            services.GetServices<IExceptionClassifier<SmtpEmailClient>>(),
            services.GetService<TimeProvider>(),
            services.GetService<ISmtpAccessTokenSource>()));
        return builder.UseEmailClient(static services => services.GetRequiredService<SmtpEmailClient>());
    }

    /// <summary>
    /// Selects SMTP for the email channel, as <see cref="UseSmtp(MsgHatchBuilder, Action{SmtpOptions}?)"/> does, with a login
    /// with XOAUTH2 and the access token of <typeparamref name="TTokenSource"/> (D408). The token source is a singleton of DI.
    /// The client asks it for a token for each new connection. <see cref="SmtpOptions.UserName"/> must have a value, and
    /// <see cref="SmtpOptions.Password"/> must be empty, else the startup fails.
    /// </summary>
    /// <typeparam name="TTokenSource">The token source of the host.</typeparam>
    /// <param name="builder">The builder of the setup.</param>
    /// <param name="configure">An optional change of the options in code.</param>
    /// <returns>The builder.</returns>
    public static MsgHatchBuilder UseSmtp<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TTokenSource>(
        this MsgHatchBuilder builder, Action<SmtpOptions>? configure = null)
        where TTokenSource : class, ISmtpAccessTokenSource
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Services.TryAddSingleton<ISmtpAccessTokenSource, TTokenSource>();
        builder.Services.AddOptions<SmtpOptions>().PostConfigure(static o => o.HasTokenSource = true);
        return builder.UseSmtp(configure);
    }

    private static int DefaultPortOf(SmtpTls tls) => tls switch
    {
        SmtpTls.Implicit => 465,
        SmtpTls.None => 25,
        _ => 587,
    };
}
