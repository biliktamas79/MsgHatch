using Amazon.Runtime;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Channels.Email.AmazonSes.DependencyInjection;
using MsgHatch.Channels.Email.AmazonSes.Tests.Integration.TestTypes;
using MsgHatch.Channels.Email.AmazonSes.Tests.Unit.TestTypes;
using MsgHatch.Channels.Email.Tests.Unit.TestTypes;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Templates.Tests.Unit.TestTypes;
using static MsgHatch.Channels.Email.Tests.Unit.TestTypes.TestAddresses;

[assembly: AssemblyFixture(typeof(NoAwsCredentials))]

namespace MsgHatch.Channels.Email.AmazonSes.Tests.Integration;

/// <summary>
/// The Amazon SES client against a real SES account, through <c>UseAmazonSes</c> (section 4.6). The account comes from
/// <see cref="SesAccount"/>, and each test is skipped while its settings are not complete. The tests also check the SES
/// address rules of the client: the UTF-8 text, the RFC 2047 sender name, and the refusal of an address outside ASCII.
/// </summary>
public sealed class AmazonSimpleEmailServiceClientIntegTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact(Skip = SesAccount.NotConfigured, SkipUnless = nameof(SesAccount.IsConfigured), SkipType = typeof(SesAccount))]
    public async Task SendAsync_EmailWithAnAttachment_ReturnsTheIdOfSes_D611()
    {
        // Arrange
        await using var provider = HostWith(senderName: "MsgHatch");
        var email = new EmailMessage
        {
            To = [An(SesAccount.Settings.Recipient!)],
            Subject = "MsgHatch test: Számla",
            HtmlBody = "<p>Számla</p>",
            TextBody = "Számla",
        };
        EmailAttachmentContent[] files = [new("számla 2030.txt", "text/plain", new MemoryStream("Ödön Űr"u8.ToArray()))];

        // Act
        var result = await provider.GetRequiredService<IEmailClient>().SendAsync(Guid.NewGuid(), email, files, Ct);

        // Assert
        Assert.Null(result.Failure);
        Assert.NotEmpty(result.Value.ProviderMessageId!);
    }


    [Fact(Skip = SesAccount.NotConfigured, SkipUnless = nameof(SesAccount.IsConfigured), SkipType = typeof(SesAccount))]
    public async Task SendAsync_EmailWithAccentedLetters_ReturnsTheMessageIdOfSes()
    {
        // Arrange
        await using var provider = HostWith(senderName: "MsgHatch");
        var email = new EmailMessage
        {
            To = [An(SesAccount.Settings.Recipient!)],
            Subject = "MsgHatch test: Árvíztűrő tükörfúrógép",
            HtmlBody = "<p>Ödön Űr</p>",
            TextBody = "Ödön Űr",
        };

        // Act
        var result = await provider.GetRequiredService<IEmailClient>().SendAsync(Guid.NewGuid(), email, [], Ct);

        // Assert
        Assert.Null(result.Failure);
        Assert.NotEmpty(result.Value.ProviderMessageId!);
    }

    [Fact(Skip = SesAccount.NotConfigured, SkipUnless = nameof(SesAccount.IsConfigured), SkipType = typeof(SesAccount))]
    public async Task SendAsync_SenderNameWithAccentedLetters_ReturnsTheMessageIdOfSes()
    {
        // Arrange
        await using var provider = HostWith(senderName: "Példa Kft. Árvíztűrő");
        var email = new EmailMessage
        {
            To = [An(SesAccount.Settings.Recipient!)],
            Subject = "MsgHatch test: sender name",
            HtmlBody = "<p>Sender name</p>",
        };

        // Act
        var result = await provider.GetRequiredService<IEmailClient>().SendAsync(Guid.NewGuid(), email, [], Ct);

        // Assert
        Assert.Null(result.Failure);
        Assert.NotEmpty(result.Value.ProviderMessageId!);
    }

    [Fact(Skip = SesAccount.NotConfigured, SkipUnless = nameof(SesAccount.IsConfigured), SkipType = typeof(SesAccount))]
    public async Task SendAsync_AddressListsAndADisplayNameWithAccents_ReturnsTheMessageIdOfSes_D355()
    {
        // Arrange
        await using var provider = HostWith();
        var email = new EmailMessage
        {
            To = [An(SesAccount.Settings.Recipient!), An($"Ödön Űr <{Labeled("to2")}>")],
            Subject = "MsgHatch test: address lists",
            HtmlBody = "<p>Address lists</p>",
            Cc = [An(Labeled("cc"))],
            Bcc = [An(Labeled("bcc"))],
            ReplyTo = [An($"Válasz Kft. <{Labeled("reply")}>")],
        };

        // Act
        var result = await provider.GetRequiredService<IEmailClient>().SendAsync(Guid.NewGuid(), email, [], Ct);

        // Assert
        Assert.Null(result.Failure);
        Assert.NotEmpty(result.Value.ProviderMessageId!);
    }

    [Fact(Skip = SesAccount.NotConfigured, SkipUnless = nameof(SesAccount.IsConfigured), SkipType = typeof(SesAccount))]
    public async Task SendAsync_SenderWithAnAccentedLocalPart_ReturnsRejected()
    {
        // Arrange
        await using var provider = HostWith();
        var email = new EmailMessage
        {
            To = [An(SesAccount.Settings.Recipient!)],
            Subject = "MsgHatch test: sender outside ASCII",
            HtmlBody = "<p>Refused</p>",
            From = An($"példa@{SesAccount.SenderDomain}"),
        };

        // Act
        var result = await provider.GetRequiredService<IEmailClient>().SendAsync(Guid.NewGuid(), email, [], Ct);

        // Assert
        Assert.Equal(FailureTypes.Rejected, result.Failure?.Type);
    }

    [Fact(Skip = SesAccount.NotConfigured, SkipUnless = nameof(SesAccount.IsConfigured), SkipType = typeof(SesAccount))]
    public async Task CheckHealthAsync_SesAccountThatCanSend_ReturnsNull()
    {
        // Arrange
        await using var provider = HostWith();

        // Act
        var error = await provider.GetRequiredService<IEmailClient>().CheckHealthAsync(Ct);

        // Assert
        Assert.Null(error);
    }

    [Fact(Skip = SesAccount.NotConfigured, SkipUnless = nameof(SesAccount.IsConfigured), SkipType = typeof(SesAccount))]
    public async Task SendAsync_ExampleKeyOfTheAwsDocs_ReturnsUnauthenticated_D446()
    {
        // Arrange
        await using var provider = HostWith(credentials: SesAccount.ExampleKeyOfTheAwsDocs);
        var email = new EmailMessage
        {
            To = [An(SesAccount.Settings.Recipient!)],
            Subject = "MsgHatch test: refused credentials",
            HtmlBody = "<p>Refused</p>",
        };

        // Act
        var result = await provider.GetRequiredService<IEmailClient>().SendAsync(Guid.NewGuid(), email, [], Ct);

        // Assert
        Assert.Equal(FailureTypes.Unauthenticated, result.Failure?.Type);
    }

    [Fact(Skip = SesAccount.NotConfigured, SkipUnless = nameof(SesAccount.IsConfigured), SkipType = typeof(SesAccount))]
    public async Task CheckHealthAsync_ExampleKeyOfTheAwsDocs_ReturnsUnauthenticated_D446()
    {
        // Arrange
        await using var provider = HostWith(credentials: SesAccount.ExampleKeyOfTheAwsDocs);

        // Act
        var error = await provider.GetRequiredService<IEmailClient>().CheckHealthAsync(Ct);

        // Assert
        Assert.Equal(FailureTypes.Unauthenticated, error?.Type);
    }

    /// <summary>The recipient with a label after <c>+</c>, which the mailbox simulator and most inboxes accept as the same mailbox.</summary>
    private static string Labeled(string label)
    {
        var recipient = SesAccount.Settings.Recipient!;
        var at = recipient.IndexOf('@', StringComparison.Ordinal);
        return $"{recipient[..at]}+{label}{recipient[at..]}";
    }

    private static ServiceProvider HostWith(string? senderName = null, AWSCredentials? credentials = null)
    {
        var services = TestHost.CreateServices();
        services.AddSingleton(_ => SesAccount.NewSesClient(credentials));
        services.AddMsgHatch().UseAmazonSes(o =>
        {
            o.SenderEmail = SesAccount.Settings.SenderEmail!;
            o.SenderName = senderName;
            o.Region = SesAccount.Settings.Region;
        });
        return services.Build();
    }
}
