using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MsgHatch.Channels.Email.DependencyInjection;
using MsgHatch.Channels.Email.Tests.Unit.TestTypes;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Routing;
using MsgHatch.Templates.Tests.Unit.TestTypes;
using MsgHatch.Tests.Shared;
using NSubstitute;
using SetupParts = MsgHatch.Domain.Tests.Unit.TestTypes.SetupParts;
using OrderLoader = MsgHatch.Channels.Email.Tests.Unit.TestTypes.TestOrderLoader;
using TestHost = MsgHatch.Domain.Tests.Unit.TestTypes.TestHost;

namespace MsgHatch.Channels.Email.Tests.Unit;

/// <summary>The examples of the README of the package run as tests, and the README check compares them (D311).</summary>
public sealed class ReadmeUnitTests
{
    [Fact]
    public void Readme_Snippets_EqualTheirSources() => ReadmeCheck.AssertSnippets();

    [Fact]
    public void Readme_OptionsTables_NameEachOption() => ReadmeCheck.AssertOptionsTables(typeof(EmailSenderOptions));

    [Fact]
    public async Task UseEmailClient_ClientOfTheHost_ResolvesTheEmailClient()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch(static o => o.EnableLogging = false).UseInMemoryStores();

        // Act
        #region readme:setup
        services.AddMsgHatch()
            .UseEmailClient<SmtpEmailClient>();
        #endregion
        await using var provider = services.Build();

        // Assert
        Assert.IsType<SmtpEmailClient>(provider.GetRequiredService<IEmailClient>());
    }

    [Fact]
    public void EmailChannelSettings_AddressListsOfTheReadme_PassTheValidator()
    {
        // Arrange
        #region readme:settings
        var settings = new EmailChannelSettings(
            Language: "hu",
            To: [new EmailAddress("odon@example.com", "Ödön Űr"), new EmailAddress("orders@example.com")],
            Bcc: [new EmailAddress("archive@example.com")],
            ReplyTo: [new EmailAddress("support@example.com", "Support")]);
        #endregion

        // Act
        var error = SetupParts.SettingsValidatorOf(static builder => builder.UseEmailClient(static _ => Substitute.For<IEmailClient>())).Validate(settings, ChannelFeatures.Languages | ChannelFeatures.RichText);

        // Assert
        Assert.Null(error);
    }

    [Fact]
    public async Task AsEmail_SenderSectionsOfTheReadme_GiveTheSenderOfTheRegistration()
    {
        // Arrange
        var services = TestHost.CreateServices(configuration: ReadmeCheck.ReadSettings("sender-options.json"));
        services.AddMsgHatchWithStores().UseTestTemplates()
            .AddTestEvent(static m => m.WithPayload<OrderEmail, OrderLoader>(static p => p.AsEmail("OrderEmail")));
        await using var provider = services.Build();

        // Act
        var options = provider.GetRequiredService<IOptionsMonitor<EmailSenderOptions>>().Get("Email:OrderEmail");

        // Assert
        Assert.Equal(("Orders <orders@example.com>", "Support <support@example.com>"), (options.From, options.ReplyTo));
    }

    [Fact]
    public async Task AsEmail_SenderActionOfTheReadme_WinsOverTheSections()
    {
        // Arrange
        var services = TestHost.CreateServices(configuration: ReadmeCheck.ReadSettings("sender-options.json"));
        services.AddMsgHatchWithStores().UseTestTemplates().AddTestEvent(static message =>
        {
            #region readme:sender
            message.WithPayload<OrderEmail, OrderLoader>(static p => p
                .AsEmail("OrderEmail", sender: static o => o.From = "Order Desk <desk@example.com>"));
            #endregion
        });
        await using var provider = services.Build();

        // Act
        var options = provider.GetRequiredService<IOptionsMonitor<EmailSenderOptions>>().Get("Email:OrderEmail");

        // Assert
        Assert.Equal(("Order Desk <desk@example.com>", "Support <support@example.com>"), (options.From, options.ReplyTo));
    }

    private sealed class SmtpEmailClient : IEmailClient
    {
        public ValueTask<ErrorOr<PublishReceipt>> SendAsync(Guid messageId, EmailMessage message, CancellationToken ct) =>
            ValueTask.FromResult(ErrorOr<PublishReceipt>.ForValue(new PublishReceipt(messageId.ToString("N"))));

        public ValueTask<Error?> CheckHealthAsync(CancellationToken ct) => ValueTask.FromResult<Error?>(null);
    }
}
