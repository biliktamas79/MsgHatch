using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MsgHatch.Channels.Email.DependencyInjection;
using MsgHatch.Channels.Email.Tests.Unit.TestTypes;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Routing;
using MsgHatch.Templates.Management;
using MsgHatch.Templates.Tests.Unit.TestTypes;
using MsgHatch.Tests.Shared;
using NSubstitute;
using SetupParts = MsgHatch.Tests.Unit.TestTypes.SetupParts;
using OrderLoader = MsgHatch.Channels.Email.Tests.Unit.TestTypes.TestOrderLoader;
using TestHost = MsgHatch.Tests.Unit.TestTypes.TestHost;

namespace MsgHatch.Channels.Email.Tests.Unit;

/// <summary>The examples of the README of the package run as tests, and the README check compares them (D311).</summary>
public sealed class ReadmeUnitTests
{
    [Fact]
    public void Readme_Snippets_EqualTheirSources() => ReadmeCheck.AssertSnippets();

    [Fact]
    public void Readme_OptionsTables_NameEachOption() => ReadmeCheck.AssertOptionsTables(typeof(EmailSenderOptions), typeof(EmailAttachmentOptions));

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

    [Fact]
    public async Task AsEmail_AttachmentsOfTheReadme_PassTheStartupValidationAndDeclareThePart()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatchWithStores().UseTestTemplates().UseInMemoryAttachmentStore().AddTestEvent(static message =>
        {
            #region readme:attachments
            message.WithPayload<OrderEmail, OrderLoader>(static p => p.AsEmail(
                "OrderEmail",
                configure: static c => c.WithRetry(static r => r.Expiry = TimeSpan.FromDays(2)),
                attachments: static a => a
                    .WithAttachments(static order => [InvoiceOf(order)])
                    .WithRenderedAttachment("invite", "invite.ics", "text/calendar")
                    .WithStaticAttachments()));
            #endregion
        });
        await using var provider = services.Build();
        await using var scope = provider.CreateAsyncScope();

        // Act
        var exception = Record.Exception(provider.GetRequiredService<IStartupValidator>().Validate);
        var parts = await scope.ServiceProvider.GetRequiredService<ITemplateQueries>().GetTemplatePartsAsync(
            new MessageType("TestEvent"), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(((Exception?)null, true), (exception, parts.Value.Any(static part => part.Part.Name == "invite")));
    }

    [Fact]
    public async Task AsEmail_AttachmentOptionsOfTheReadme_BindTheLimits()
    {
        // Arrange
        var services = TestHost.CreateServices(configuration: ReadmeCheck.ReadSettings("attachment-options.json"));
        services.AddMsgHatchWithStores().UseTestTemplates().UseInMemoryAttachmentStore().AddTestEvent(static m => m.WithPayload<OrderEmail, OrderLoader>(
            static p => p.AsEmail("OrderEmail", attachments: static a => a.WithAttachments(static order => [InvoiceOf(order)]))));
        await using var provider = services.Build();

        // Act
        var options = provider.GetRequiredService<IOptions<EmailAttachmentOptions>>().Value;

        // Assert
        Assert.Equal((5, 5_242_880), (options.MaxCount, options.MaxTotalBytes));
    }

    /// <summary>The invoice of an order, as the code of a host gives it.</summary>
    private static EmailAttachmentSource InvoiceOf(OrderEmail order) =>
        new() { FileName = $"invoice-{order.Name}.pdf", ContentType = "application/pdf", Content = "%PDF-1.7"u8.ToArray() };

    private sealed class SmtpEmailClient : IEmailClient
    {
        public ValueTask<FailureOr<PublishReceipt>> SendAsync(Guid messageId, EmailMessage message, IReadOnlyList<EmailAttachmentContent> attachments, CancellationToken ct) =>
            ValueTask.FromResult(FailureOr<PublishReceipt>.ForValue(new PublishReceipt(messageId.ToString("N"))));

        public ValueTask<Failure?> CheckHealthAsync(CancellationToken ct) => ValueTask.FromResult<Failure?>(null);
    }
}
