using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Channels.Email.Resend.DependencyInjection;
using MsgHatch.Channels.Email.Resend.Tests.Integration.TestTypes;
using MsgHatch.Channels.Email.Tests.Unit.TestTypes;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Templates.Tests.Unit.TestTypes;
using static MsgHatch.Channels.Email.Tests.Unit.TestTypes.TestAddresses;

namespace MsgHatch.Channels.Email.Resend.Tests.Integration;

/// <summary>
/// The Resend client against the real Resend API, through <c>UseResend</c> (section 4.6). The account comes from
/// <see cref="ResendAccount"/>, and each test is skipped while its API key is empty. Each accepted email counts toward the
/// quota of the account.
/// </summary>
public sealed class ResendEmailClientIntegTests
{
    private const string _apiKeyThatResendDoesNotKnow = "re_MsgHatchTestKeyThatResendDoesNotKnow";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact(Skip = ResendAccount.NotConfigured, SkipUnless = nameof(ResendAccount.IsConfigured), SkipType = typeof(ResendAccount))]
    public async Task SendAsync_EmailWithAnAttachment_ReturnsTheIdOfResend_D611()
    {
        // Arrange
        await using var provider = HostWith();
        var email = new EmailMessage
        {
            To = [An(ResendAccount.Settings.Recipient!)],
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


    [Fact(Skip = ResendAccount.NotConfigured, SkipUnless = nameof(ResendAccount.IsConfigured), SkipType = typeof(ResendAccount))]
    public async Task SendAsync_EmailWithAccentedLetters_ReturnsTheIdOfResend()
    {
        // Arrange
        await using var provider = HostWith();
        var email = new EmailMessage
        {
            To = [An(ResendAccount.Settings.Recipient!)],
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

    [Fact(Skip = ResendAccount.NotConfigured, SkipUnless = nameof(ResendAccount.IsConfigured), SkipType = typeof(ResendAccount))]
    public async Task SendAsync_SenderNameWithAccentedLetters_ReturnsTheIdOfResend()
    {
        // Arrange
        await using var provider = HostWith(senderName: "Példa Kft. Árvíztűrő");
        var email = new EmailMessage
        {
            To = [An(ResendAccount.Settings.Recipient!)],
            Subject = "MsgHatch test: sender name",
            HtmlBody = "<p>Sender name</p>",
        };

        // Act
        var result = await provider.GetRequiredService<IEmailClient>().SendAsync(Guid.NewGuid(), email, [], Ct);

        // Assert
        Assert.Null(result.Failure);
        Assert.NotEmpty(result.Value.ProviderMessageId!);
    }

    [Fact(Skip = ResendAccount.NotConfigured, SkipUnless = nameof(ResendAccount.IsConfigured), SkipType = typeof(ResendAccount))]
    public async Task SendAsync_SameMessageIdTwice_ReturnsTheIdOfTheFirstSendAgain()
    {
        // Arrange
        await using var provider = HostWith();
        var client = provider.GetRequiredService<IEmailClient>();
        var id = Guid.NewGuid();
        var email = new EmailMessage
        {
            To = [An(ResendAccount.Settings.Recipient!)],
            Subject = "MsgHatch test: idempotency",
            HtmlBody = "<p>Sent one time</p>",
        };
        var first = await client.SendAsync(id, email, [], Ct);

        // Act
        var second = await client.SendAsync(id, email, [], Ct);

        // Assert
        Assert.Null(first.Failure);
        Assert.Equal(first.Value.ProviderMessageId, second.Value.ProviderMessageId);
    }

    [Fact(Skip = ResendAccount.NotConfigured, SkipUnless = nameof(ResendAccount.IsConfigured), SkipType = typeof(ResendAccount))]
    public async Task SendAsync_AddressListsAndADisplayNameWithAccents_ReturnsTheIdOfResend_D355()
    {
        // Arrange
        await using var provider = HostWith();
        var email = new EmailMessage
        {
            To = [An(ResendAccount.Settings.Recipient!), An($"Ödön Űr <{Labeled("to2")}>")],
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

    [Fact(Skip = ResendAccount.NotConfigured, SkipUnless = nameof(ResendAccount.IsConfigured), SkipType = typeof(ResendAccount))]
    public async Task CheckHealthAsync_ApiKeyOfTheAccount_ReturnsNull()
    {
        // Arrange
        await using var provider = HostWith();

        // Act
        var error = await provider.GetRequiredService<IEmailClient>().CheckHealthAsync(Ct);

        // Assert
        Assert.Null(error);
    }

    [Fact(Skip = ResendAccount.NotConfigured, SkipUnless = nameof(ResendAccount.IsConfigured), SkipType = typeof(ResendAccount))]
    public async Task SendAsync_ApiKeyThatResendDoesNotKnow_ReturnsUnauthenticated_D448()
    {
        // Arrange
        await using var provider = HostWith(apiKey: _apiKeyThatResendDoesNotKnow);
        var email = new EmailMessage
        {
            To = [An(ResendAccount.Settings.Recipient!)],
            Subject = "MsgHatch test: refused API key",
            HtmlBody = "<p>Refused</p>",
        };

        // Act
        var result = await provider.GetRequiredService<IEmailClient>().SendAsync(Guid.NewGuid(), email, [], Ct);

        // Assert
        Assert.Equal(FailureTypes.Unauthenticated, result.Failure?.Type);
    }

    [Fact(Skip = ResendAccount.NotConfigured, SkipUnless = nameof(ResendAccount.IsConfigured), SkipType = typeof(ResendAccount))]
    public async Task CheckHealthAsync_ApiKeyThatResendDoesNotKnow_ReturnsUnauthenticated_D448()
    {
        // Arrange
        await using var provider = HostWith(apiKey: _apiKeyThatResendDoesNotKnow);

        // Act
        var error = await provider.GetRequiredService<IEmailClient>().CheckHealthAsync(Ct);

        // Assert
        Assert.Equal(FailureTypes.Unauthenticated, error?.Type);
    }

    /// <summary>The recipient with a label after <c>+</c>, which the Resend test address and most inboxes accept as the same mailbox.</summary>
    private static string Labeled(string label)
    {
        var recipient = ResendAccount.Settings.Recipient!;
        var at = recipient.IndexOf('@', StringComparison.Ordinal);
        return $"{recipient[..at]}+{label}{recipient[at..]}";
    }

    private static ServiceProvider HostWith(string? senderName = null, string? apiKey = null)
    {
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseResend(o =>
        {
            o.ApiKey = apiKey ?? ResendAccount.Settings.ApiKey!;
            o.SenderEmail = ResendAccount.Settings.SenderEmail!;
            o.SenderName = senderName;
        });
        return services.Build();
    }
}
