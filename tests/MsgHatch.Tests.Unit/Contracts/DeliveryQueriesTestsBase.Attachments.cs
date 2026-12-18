using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;
using MsgHatch.Domain.Outbox;
using MsgHatch.Tests.Unit.TestTypes;
using NSubstitute;

namespace MsgHatch.Tests.Unit.Contracts;

/// <summary>The download of one attachment file of an outgoing message (D617).</summary>
public abstract partial class DeliveryQueriesTestsBase<T>
{
    private const string _fileHex = "255044462D312E37";

    private static readonly TestAttachment _terms = new("terms.pdf", "application/pdf", 8, "static/shared/en.terms.pdf/1");
    private static readonly TestAttachment _invoice = new("számla 2030.pdf", "application/pdf", 8, "2030-01-01/no-tenant/0a1b");

    [Fact]
    public async Task GetOutgoingAttachmentAsync_StoredFileAtAPosition_GivesItsNameItsContentTypeAndItsBytes_D617()
    {
        // Arrange
        await using var host = await StartAsync(services => _services.AddTo(services, withAttachments: true));
        var message = GivenAStoredMessage(_terms, _invoice);
        _services.Attachments.OpenReadAsync(_invoice.Key, Arg.Any<CancellationToken>())
            .Returns(ValueTask.FromResult(FailureOr<Stream>.ForValue(new MemoryStream(Convert.FromHexString(_fileHex)))));

        // Act
        var attachment = await host.Service(TenantKey.None).GetOutgoingAttachmentAsync(message.Delivery.Id, 1, Ct);

        // Assert
        using var content = new MemoryStream();
        await attachment.Value.Content.CopyToAsync(content, Ct);
        await attachment.Value.Content.DisposeAsync();
        Assert.Equal(("számla 2030.pdf", "application/pdf", _fileHex), (attachment.Value.FileName, attachment.Value.ContentType, Convert.ToHexString(content.ToArray())));
    }

    [Fact]
    public async Task GetOutgoingAttachmentAsync_PositionAfterTheLastFile_GivesNotFound()
    {
        // Arrange
        await using var host = await StartAsync(services => _services.AddTo(services, withAttachments: true));
        var message = GivenAStoredMessage(_terms, _invoice);

        // Act
        var attachment = await host.Service(TenantKey.None).GetOutgoingAttachmentAsync(message.Delivery.Id, 2, Ct);

        // Assert
        Assert.Equal((FailureTypes.NotFound, 0), (attachment.Failure?.Type, _services.Attachments.ReceivedCalls().Count()));
    }

    [Fact]
    public async Task GetOutgoingAttachmentAsync_MessageWithNoFile_GivesNotFound()
    {
        // Arrange
        await using var host = await StartAsync(services => _services.AddTo(services, withAttachments: true));
        var message = GivenAStoredMessage();

        // Act
        var attachment = await host.Service(TenantKey.None).GetOutgoingAttachmentAsync(message.Delivery.Id, 0, Ct);

        // Assert
        Assert.Equal(FailureTypes.NotFound, attachment.Failure?.Type);
    }

    [Fact]
    public async Task GetOutgoingAttachmentAsync_MessageWithNoAttachmentEnvelope_GivesNotFound()
    {
        // Arrange
        await using var host = await StartAsync(services => _services.AddTo(services, withAttachments: true));
        var message = TestMessages.AnOutgoingMessage(new TestEnvelope("client1@example.com"));
        _services.Outbox.GetAsync(message.Delivery.Id, Arg.Any<CancellationToken>())
            .Returns(ValueTask.FromResult(FailureOr<OutgoingMessageHistory?>.ForValue(new OutgoingMessageHistory(message, []))));

        // Act
        var attachment = await host.Service(TenantKey.None).GetOutgoingAttachmentAsync(message.Delivery.Id, 0, Ct);

        // Assert
        Assert.Equal(FailureTypes.NotFound, attachment.Failure?.Type);
    }

    [Fact]
    public async Task GetOutgoingAttachmentAsync_UnknownMessage_GivesNotFound()
    {
        // Arrange
        await using var host = await StartAsync(services => _services.AddTo(services, withAttachments: true));
        _services.Outbox.GetAsync(default, Ct).ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<OutgoingMessageHistory?>.ForValue(null)));

        // Act
        var attachment = await host.Service(TenantKey.None).GetOutgoingAttachmentAsync(Guid.NewGuid(), 0, Ct);

        // Assert
        Assert.Equal(FailureTypes.NotFound, attachment.Failure?.Type);
    }

    [Fact]
    public async Task GetOutgoingAttachmentAsync_FileThatThePurgeDeleted_GivesNotFound()
    {
        // Arrange
        await using var host = await StartAsync(services => _services.AddTo(services, withAttachments: true));
        var message = GivenAStoredMessage(_terms);
        _services.Attachments.OpenReadAsync(_terms.Key, Arg.Any<CancellationToken>())
            .Returns(ValueTask.FromResult<FailureOr<Stream>>(new Failure(FailureTypes.NotFound, "No file.")));

        // Act
        var attachment = await host.Service(TenantKey.None).GetOutgoingAttachmentAsync(message.Delivery.Id, 0, Ct);

        // Assert
        Assert.Equal(FailureTypes.NotFound, attachment.Failure?.Type);
    }

    [Fact]
    public async Task GetOutgoingAttachmentAsync_HostWithNoAttachmentStore_GivesUnavailable()
    {
        // Arrange
        await using var host = await StartHostAsync();
        var message = GivenAStoredMessage(_terms);

        // Act
        var attachment = await host.Service(TenantKey.None).GetOutgoingAttachmentAsync(message.Delivery.Id, 0, Ct);

        // Assert
        Assert.Equal(FailureTypes.Unavailable, attachment.Failure?.Type);
    }

    [Fact]
    public async Task GetOutgoingAttachmentAsync_NegativePosition_GivesValidationFailedWithNoStoreCall()
    {
        // Arrange
        await using var host = await StartAsync(services => _services.AddTo(services, withAttachments: true));

        // Act
        var attachment = await host.Service(TenantKey.None).GetOutgoingAttachmentAsync(Guid.NewGuid(), -1, Ct); // a position is 0 or more

        // Assert
        Assert.Equal((FailureTypes.ValidationFailed, 0, 0), (attachment.Failure?.Type, _services.Outbox.ReceivedCalls().Count(), _services.Attachments.ReceivedCalls().Count()));
    }

    [Fact]
    public async Task GetOutgoingAttachmentAsync_StoreError_GivesTheErrorOfTheStore()
    {
        // Arrange
        await using var host = await StartAsync(services => _services.AddTo(services, withAttachments: true));
        _services.Outbox.GetAsync(default, Ct).ReturnsForAnyArgs(ValueTask.FromResult<FailureOr<OutgoingMessageHistory?>>(_storeError));

        // Act
        var attachment = await host.Service(TenantKey.None).GetOutgoingAttachmentAsync(Guid.NewGuid(), 0, Ct);

        // Assert
        Assert.Equal(FailureTypes.Unavailable, attachment.Failure?.Type);
    }

    private OutgoingMessage<TestAttachmentEnvelope> GivenAStoredMessage(params TestAttachment[] files)
    {
        var message = TestMessages.AnOutgoingMessageWithFiles(files);
        _services.Outbox.GetAsync(message.Delivery.Id, Arg.Any<CancellationToken>())
            .Returns(ValueTask.FromResult(FailureOr<OutgoingMessageHistory?>.ForValue(new OutgoingMessageHistory(message, []))));
        return message;
    }
}
