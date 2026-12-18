using System.Text;
using MsgHatch.Channels.Email.Tests.Unit.TestTypes;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;
using NSubstitute;
using static MsgHatch.Channels.Email.Tests.Unit.TestTypes.TestAddresses;

namespace MsgHatch.Channels.Email.Tests.Unit;

/// <summary>The attachments of the email transport (D611): the open of each file, the check of its length, and the dispose.</summary>
public sealed partial class EmailTransportUnitTests
{
    private const string _termsKey = "2030-01-01/no-tenant/terms";
    private const string _priceKey = "2030-01-01/no-tenant/price";

    public static TheoryData<string, FailureType?> ClientResultRows => new()
    {
        { "the client succeeds", null },
        { "the client fails", FailureTypes.Unavailable },
    };

    [Fact]
    public async Task SendAsync_EmailWithNoAttachment_GivesAnEmptyListAndOpensNoFile_D611()
    {
        // Arrange
        var (id, email) = (Guid.NewGuid(), TestMessages.AnEmail());

        // Act
        await Transport.SendAsync(TestMessages.AnOutgoingEmail(email, id), redirectTo: null, Ct);

        // Assert
        await _client.Received(1).SendAsync(id, email, Arg.Is<IReadOnlyList<EmailAttachmentContent>>(attachments => attachments.Count == 0), Ct);
        await _driver.Attachments.DidNotReceiveWithAnyArgs().OpenReadAsync(default!, Ct);
    }

    [Fact]
    public async Task SendAsync_EmailWithTwoAttachments_GivesTheFilesOfTheStoreInTheirOrder_D611()
    {
        // Arrange
        var sent = new List<string>();
        AFileInTheStore(_termsKey, "terms");
        AFileInTheStore(_priceKey, "price");
        _client.SendAsync(default, default!, default!, Ct).ReturnsForAnyArgs(call =>
        {
            sent.AddRange(call.ArgAt<IReadOnlyList<EmailAttachmentContent>>(2).Select(static file => $"{file.FileName} {file.ContentType} {TextOf(file.Content)}"));
            return ValueTask.FromResult<FailureOr<PublishReceipt>>(new PublishReceipt("provider-1"));
        });

        // Act
        var result = await Transport.SendAsync(TestMessages.AnOutgoingEmail(AnEmailWith(_termsKey, _priceKey)), redirectTo: null, Ct);

        // Assert
        Assert.Equal(
            ("provider-1", "terms.pdf application/pdf terms; price.pdf application/pdf price"),
            (result.Value.ProviderMessageId, string.Join("; ", sent)));
    }

    [Theory]
    [MemberData(nameof(ClientResultRows))]
    public async Task SendAsync_EmailWithTwoAttachments_DisposesEachStreamAfterTheSend_D611(string row, FailureType? clientError)
    {
        // Arrange
        var terms = AFileInTheStore(_termsKey, "terms");
        var price = AFileInTheStore(_priceKey, "price");
        _client.SendAsync(default, default!, default!, Ct).ReturnsForAnyArgs(ValueTask.FromResult(clientError is null
            ? FailureOr<PublishReceipt>.ForValue(new PublishReceipt("provider-1"))
            : FailureOr<PublishReceipt>.ForFailure(new Failure(clientError))));

        // Act
        await Transport.SendAsync(TestMessages.AnOutgoingEmail(AnEmailWith(_termsKey, _priceKey)), redirectTo: null, Ct);

        // Assert
        Assert.Equal((row, true, true), (row, terms.IsDisposed, price.IsDisposed));
    }

    [Fact]
    public async Task SendAsync_SecondFileMissing_GivesNotFoundSendsNothingAndDisposesTheFirstStream_D611()
    {
        // Arrange
        var terms = AFileInTheStore(_termsKey, "terms");
        _driver.Attachments.OpenReadAsync(_priceKey, Ct).Returns(ValueTask.FromResult(FailureOr<Stream>.ForFailure(new Failure(FailureTypes.NotFound))));

        // Act
        var result = await Transport.SendAsync(TestMessages.AnOutgoingEmail(AnEmailWith(_termsKey, _priceKey)), redirectTo: null, Ct);

        // Assert
        Assert.Equal((FailureTypes.NotFound, true), (result.Failure?.Type, terms.IsDisposed));
        await _client.DidNotReceiveWithAnyArgs().SendAsync(default, default!, default!, Ct);
    }

    [Fact]
    public async Task SendAsync_FileOfAnotherLengthThanTheEnvelope_GivesValidationFailedAndSendsNothing_D611()
    {
        // Arrange
        var terms = AFileInTheStore(_termsKey, "term"); // the envelope has the length of "terms", 5 bytes, and the file has 4

        // Act
        var result = await Transport.SendAsync(TestMessages.AnOutgoingEmail(AnEmailWith(_termsKey)), redirectTo: null, Ct);

        // Assert
        Assert.Equal((FailureTypes.ValidationFailed, true), (result.Failure?.Type, terms.IsDisposed));
        await _client.DidNotReceiveWithAnyArgs().SendAsync(default, default!, default!, Ct);
    }

    [Fact]
    public async Task SendAsync_EmailWithAttachmentsAndNoAttachmentStore_GivesUnavailable_D611()
    {
        // Arrange
        using var driver = new EmailTransportTestDriver(withAttachmentStore: false);

        // Act
        var result = await driver.Transport.SendAsync(TestMessages.AnOutgoingEmail(AnEmailWith(_termsKey)), redirectTo: null, Ct);

        // Assert
        Assert.Equal(FailureTypes.Unavailable, result.Failure?.Type);
        await driver.Client.DidNotReceiveWithAnyArgs().SendAsync(default, default!, default!, Ct);
    }

    [Fact]
    public async Task SendAsync_RedirectOfAnEmailWithAttachments_KeepsTheAttachments_D611()
    {
        // Arrange
        AFileInTheStore(_termsKey, "terms");
        var email = AnEmailWith(_termsKey);

        // Act
        await Transport.SendAsync(TestMessages.AnOutgoingEmail(email), "tester@example.com", Ct);

        // Assert
        await _client.Received(1).SendAsync(
            Arg.Any<Guid>(),
            Arg.Is<EmailMessage>(sent => sent.To.Single() == An("tester@example.com") && sent.Attachments == email.Attachments),
            Arg.Is<IReadOnlyList<EmailAttachmentContent>>(attachments => attachments.Count == 1),
            Ct);
    }

    /// <summary>An email with one PDF attachment for each key, with the length of the UTF-8 bytes of the last part of the key.</summary>
    private static EmailMessage AnEmailWith(params string[] keys) => TestMessages.AnEmail() with
    {
        Attachments = [.. keys.Select(static key => new EmailAttachment
        {
            FileName = $"{key[(key.LastIndexOf('/') + 1)..]}.pdf",
            ContentType = "application/pdf",
            Length = key.Length - key.LastIndexOf('/') - 1,
            Key = key,
        })],
    };

    private static string TextOf(Stream stream)
    {
        using var reader = new StreamReader(stream, Encoding.UTF8, leaveOpen: true);
        return reader.ReadToEnd();
    }

    private TrackedStream AFileInTheStore(string key, string content)
    {
        var stream = new TrackedStream(Encoding.UTF8.GetBytes(content));
        _driver.Attachments.OpenReadAsync(key, Ct).Returns(ValueTask.FromResult(FailureOr<Stream>.ForValue(stream)));
        return stream;
    }
}
