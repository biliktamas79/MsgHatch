using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MsgHatch.Channels.Email.Smtp.DependencyInjection;
using MsgHatch.Domain.DependencyInjection;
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

    private static Dictionary<string, string?> SettingsWithTheSecretPassword()
    {
        var settings = ReadmeCheck.ReadSettings("options.json");
        settings["MsgHatch:Smtp:Password"] = "secret";
        return settings;
    }
}
