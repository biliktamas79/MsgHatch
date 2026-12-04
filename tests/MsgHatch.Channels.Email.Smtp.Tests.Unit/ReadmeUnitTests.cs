using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MsgHatch.Channels.Email.Smtp.DependencyInjection;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Tests.Unit.TestTypes;
using MsgHatch.Tests.Shared;

namespace MsgHatch.Channels.Email.Smtp.Tests.Unit;

/// <summary>
/// The examples of the README of the package run as tests, and the README check compares them (D311). The password comes
/// from a second configuration key, as from a secret store.
/// </summary>
public sealed class ReadmeUnitTests
{
    [Fact]
    public void Readme_Snippets_EqualTheirSources() => ReadmeCheck.AssertSnippets();

    [Fact]
    public void Readme_OptionsTables_NameEachOption() => ReadmeCheck.AssertOptionsTables(typeof(SmtpOptions));

    [Fact]
    public async Task UseSmtp_SettingsOfTheReadmeAndASecretPassword_PassTheValidation()
    {
        // Arrange
        var services = TestHost.CreateServices(configuration: SettingsWithTheSecretPassword());
        services.AddMsgHatch().UseInMemoryStores();

        // Act
        #region readme:setup
        services.AddMsgHatch()
            .UseSmtp();
        #endregion
        await using var provider = services.Build();

        // Assert
        provider.GetRequiredService<IStartupValidator>().Validate();
        var options = provider.GetRequiredService<IOptions<SmtpOptions>>().Value;
        Assert.Equal(
            ("smtp.example.com", (int?)587, SmtpTls.StartTls, "shop@example.com", "noreply@example.com", "Example Shop"),
            (options.Host, options.Port, options.Tls, options.UserName, options.SenderEmail, options.SenderName));
    }

    [Fact]
    public async Task UseSmtp_SenderNameInCode_UsesTheValueOfTheCode()
    {
        // Arrange
        var services = TestHost.CreateServices(configuration: SettingsWithTheSecretPassword());
        services.AddMsgHatch().UseInMemoryStores();

        // Act
        #region readme:setup-code
        services.AddMsgHatch()
            .UseSmtp(o => o.SenderName = "Example Shop");
        #endregion
        await using var provider = services.Build();

        // Assert
        Assert.Equal("Example Shop", provider.GetRequiredService<IOptions<SmtpOptions>>().Value.SenderName);
    }

    [Fact]
    public async Task UseSmtp_OfficeExampleWithATokenSource_PassesTheValidationAndGivesTheTokenOfTheHost_D408()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddSingleton<IMailboxTokens, TestMailboxTokens>();
        services.AddMsgHatch().UseInMemoryStores();

        // Act
        #region readme:token-setup
        services.AddMsgHatch()
            .UseSmtp<OfficeTokenSource>(o =>
            {
                o.Host = "smtp.office365.com";
                o.UserName = "shop@example.com";
                o.SenderEmail = "shop@example.com";
            });
        #endregion
        await using var provider = services.Build();

        // Assert
        provider.GetRequiredService<IStartupValidator>().Validate();
        var accessToken = await provider.GetRequiredService<ISmtpAccessTokenSource>().GetAccessTokenAsync(TestContext.Current.CancellationToken);
        Assert.Equal(TestMailboxTokens.AccessToken, accessToken.Value);
    }

    [Fact]
    public async Task UseSmtp_AmazonSesExampleWithTheCredentialsOfASecretStore_PassesTheValidationWithStartTlsOnPort587()
    {
        // Arrange
        var services = TestHost.CreateServices(configuration: new Dictionary<string, string?>
        {
            ["MsgHatch:Smtp:UserName"] = "ses-smtp-user",
            ["MsgHatch:Smtp:Password"] = "secret",
        });
        services.AddMsgHatch().UseInMemoryStores();

        // Act
        #region readme:ses-setup
        services.AddMsgHatch()
            .UseSmtp(o =>
            {
                o.Host = "email-smtp.eu-west-1.amazonaws.com";
                o.SenderEmail = "noreply@example.com";
            });
        #endregion
        await using var provider = services.Build();

        // Assert
        provider.GetRequiredService<IStartupValidator>().Validate();
        var options = provider.GetRequiredService<IOptions<SmtpOptions>>().Value;
        Assert.Equal(("email-smtp.eu-west-1.amazonaws.com", (int?)587, SmtpTls.StartTls, "ses-smtp-user"), (options.Host, options.Port, options.Tls, options.UserName));
    }

    [Fact]
    public async Task UseSmtp_RelayExample_PassesTheValidationWithNoTlsOnPort25()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseInMemoryStores();

        // Act
        #region readme:relay-setup
        services.AddMsgHatch()
            .UseSmtp(o =>
            {
                o.Host = "127.0.0.1";
                o.Tls = SmtpTls.None;
                o.SenderEmail = "noreply@example.com";
            });
        #endregion
        await using var provider = services.Build();

        // Assert
        provider.GetRequiredService<IStartupValidator>().Validate();
        var options = provider.GetRequiredService<IOptions<SmtpOptions>>().Value;
        Assert.Equal(("127.0.0.1", (int?)25, SmtpTls.None, (string?)null), (options.Host, options.Port, options.Tls, options.UserName));
    }

    private static Dictionary<string, string?> SettingsWithTheSecretPassword()
    {
        var settings = ReadmeCheck.ReadSettings("options.json");
        settings["MsgHatch:Smtp:Password"] = "secret";
        return settings;
    }
}

/// <summary>A service of the host that gets the access token of the SMTP login, as the README example names it.</summary>
public interface IMailboxTokens
{
    Task<string> GetSmtpAccessTokenAsync(CancellationToken ct);
}

#region readme:token-source
public sealed class OfficeTokenSource(IMailboxTokens tokens) : ISmtpAccessTokenSource
{
    public async ValueTask<ErrorOr<string>> GetAccessTokenAsync(CancellationToken ct) =>
        await tokens.GetSmtpAccessTokenAsync(ct);
}
#endregion

/// <summary>The service of the host in the test, with no identity library.</summary>
internal sealed class TestMailboxTokens : IMailboxTokens
{
    public const string AccessToken = "token-of-office-365";

    public Task<string> GetSmtpAccessTokenAsync(CancellationToken ct) => Task.FromResult(AccessToken);
}
