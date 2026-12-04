using Microsoft.Extensions.Configuration;

namespace MsgHatch.Channels.Email.Smtp.Tests.Integration.TestTypes;

/// <summary>
/// The Mailpit of the plain SMTP integration tests, from the section <c>MailpitIntegration</c> of <c>appsettings.json</c>
/// and of <c>appsettings.Local.json</c>, which git ignores (D410).
/// </summary>
public static class MailpitIntegration
{
    public static MailpitIntegrationSettings Settings { get; } = Load();

    /// <summary>Whether a Mailpit is set. With no Mailpit, the plain tests start Mailpit with Testcontainers.</summary>
    public static bool IsConfigured => Settings.SmtpPort is not null && !string.IsNullOrWhiteSpace(Settings.ApiAddress);

    private static MailpitIntegrationSettings Load() =>
        new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json")
            .AddJsonFile("appsettings.Local.json", optional: true)
            .Build()
            .GetSection(MailpitIntegrationSettings.SectionName)
            .Get<MailpitIntegrationSettings>() ?? new MailpitIntegrationSettings();
}

/// <summary>The settings of the Mailpit of the integration tests. <c>appsettings.json</c> describes each value.</summary>
public sealed class MailpitIntegrationSettings
{
    public const string SectionName = "MailpitIntegration";

    public int? SmtpPort { get; set; }

    public string? ApiAddress { get; set; }
}
