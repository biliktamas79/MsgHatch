using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Channels.Email.DependencyInjection;
using MsgHatch.Channels.Email.Tests.Unit.TestTypes;
using NSubstitute;
using MsgHatch.Templates.Tests.Unit.TestTypes;
using static MsgHatch.Channels.Email.Tests.Unit.TestTypes.TestAddresses;

namespace MsgHatch.Channels.Email.Tests.Unit;

/// <summary>
/// The standard logging wrapper tests for <see cref="IEmailClient"/>. An email client is not a tenant service, and its
/// calls have no tenant, so the wrapper logs the outgoing message id.
/// </summary>
public sealed class EmailClientLoggingWrapperUnitTests
{
    private const string _address = "client1@example.com";
    private const string _subject = "Order 1001 shipped";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task SendAsync_InnerReceipt_ReturnsTheReceiptUnchanged()
    {
        // Arrange
        var receipt = new PublishReceipt("ses-7");
        var (inner, id, email) = (AClient(receipt), Guid.NewGuid(), TestMessages.AnEmail());
        await using var provider = BuildWith(inner);

        // Act
        var result = await provider.GetRequiredService<IEmailClient>().SendAsync(id, email, [], Ct);

        // Assert
        Assert.Equal(receipt, result.Value);
        await inner.Received(1).SendAsync(id, email, Arg.Any<IReadOnlyList<EmailAttachmentContent>>(), Ct);
    }

    [Fact]
    public async Task SendAsync_InnerError_ReturnsTheSameError()
    {
        // Arrange
        var expected = new Failure(FailureTypes.Rejected);
        var (inner, id, email) = (AClient(expected), Guid.NewGuid(), TestMessages.AnEmail());
        await using var provider = BuildWith(inner);

        // Act
        var result = await provider.GetRequiredService<IEmailClient>().SendAsync(id, email, [], Ct);

        // Assert
        Assert.Same(expected, result.Failure);
        await inner.Received(1).SendAsync(id, email, Arg.Any<IReadOnlyList<EmailAttachmentContent>>(), Ct);
    }

    [Fact]
    public async Task SendAsync_TransientError_LogsAWarningWithItsEventId()
    {
        // Arrange
        var (inner, id, email) = (AClient(new Failure(FailureTypes.RateLimited)), Guid.NewGuid(), TestMessages.AnEmail());
        await using var provider = BuildWith(inner);

        // Act
        await provider.GetRequiredService<IEmailClient>().SendAsync(id, email, [], Ct);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal((LogLevel.Warning, 2005), (record.Level, record.Id.Id));
        await inner.Received(1).SendAsync(id, email, Arg.Any<IReadOnlyList<EmailAttachmentContent>>(), Ct);
    }

    [Fact]
    public async Task SendAsync_PermanentError_LogsAnErrorWithItsEventId()
    {
        // Arrange
        var (inner, id, email) = (AClient(new Failure(FailureTypes.Rejected)), Guid.NewGuid(), TestMessages.AnEmail());
        await using var provider = BuildWith(inner);

        // Act
        await provider.GetRequiredService<IEmailClient>().SendAsync(id, email, [], Ct);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal((LogLevel.Error, 2005), (record.Level, record.Id.Id));
        await inner.Received(1).SendAsync(id, email, Arg.Any<IReadOnlyList<EmailAttachmentContent>>(), Ct);
    }

    [Fact]
    public async Task SendAsync_CancelledError_LogsInformationWithItsEventId()
    {
        // Arrange
        var (inner, id, email) = (AClient(new Failure(FailureTypes.OperationCancelled)), Guid.NewGuid(), TestMessages.AnEmail());
        await using var provider = BuildWith(inner);

        // Act
        await provider.GetRequiredService<IEmailClient>().SendAsync(id, email, [], Ct);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal((LogLevel.Information, 2005), (record.Level, record.Id.Id));
        await inner.Received(1).SendAsync(id, email, Arg.Any<IReadOnlyList<EmailAttachmentContent>>(), Ct);
    }

    [Fact]
    public async Task SendAsync_Success_LogsADebugRecordWithTheOutgoingMessageId()
    {
        // Arrange
        var (inner, id, email) = (AClient(new PublishReceipt("ses-1")), Guid.NewGuid(), TestMessages.AnEmail());
        await using var provider = BuildWith(inner);

        // Act
        await provider.GetRequiredService<IEmailClient>().SendAsync(id, email, [], Ct);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal((LogLevel.Debug, 2004, id.ToString()), (record.Level, record.Id.Id, record.GetStructuredStateValue("OutgoingMessageId")));
        await inner.Received(1).SendAsync(id, email, Arg.Any<IReadOnlyList<EmailAttachmentContent>>(), Ct);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SendAsync_EmailWithAnAddressAndASubject_NoLogRecordContainsThem(bool rejected)
    {
        // Arrange
        FailureOr<PublishReceipt> result = rejected ? new Failure(FailureTypes.Rejected) : new PublishReceipt("ses-1");
        var (inner, id) = (AClient(result), Guid.NewGuid());
        await using var provider = BuildWith(inner);
        var email = TestMessages.AnEmail(to: [An(_address)], subject: _subject, cc: [An(_address), An(_address)], bcc: [An(_address), An(_address)]);

        // Act
        await provider.GetRequiredService<IEmailClient>().SendAsync(id, email, [], Ct);

        // Assert
        Assert.NotEmpty(provider.LogRecords());
        Assert.DoesNotContain(provider.LogRecords(), static record => record.ContainsText(_address) || record.ContainsText(_subject));
        await inner.Received(1).SendAsync(id, email, Arg.Any<IReadOnlyList<EmailAttachmentContent>>(), Ct);
    }

    [Fact]
    public async Task CheckHealthAsync_InnerError_ReturnsTheSameError()
    {
        // Arrange
        var expected = new Failure(FailureTypes.Unavailable);
        var inner = AHealthCheck(expected);
        await using var provider = BuildWith(inner);

        // Act
        var error = await provider.GetRequiredService<IEmailClient>().CheckHealthAsync(Ct);

        // Assert
        Assert.Same(expected, error);
        await inner.Received(1).CheckHealthAsync(Ct);
    }

    [Fact]
    public async Task CheckHealthAsync_TransientError_LogsAWarningWithItsEventId()
    {
        // Arrange
        var inner = AHealthCheck(new Failure(FailureTypes.Unavailable));
        await using var provider = BuildWith(inner);

        // Act
        await provider.GetRequiredService<IEmailClient>().CheckHealthAsync(Ct);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal((LogLevel.Warning, 2007), (record.Level, record.Id.Id));
        await inner.Received(1).CheckHealthAsync(Ct);
    }

    [Fact]
    public async Task CheckHealthAsync_Success_LogsADebugRecordWithItsEventId()
    {
        // Arrange
        var inner = AHealthCheck(error: null);
        await using var provider = BuildWith(inner);

        // Act
        var error = await provider.GetRequiredService<IEmailClient>().CheckHealthAsync(Ct);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal((null, LogLevel.Debug, 2006), (error, record.Level, record.Id.Id));
        await inner.Received(1).CheckHealthAsync(Ct);
    }

    [Fact]
    public async Task UseEmailClient_EnableLoggingFalse_RegistersNoLoggingWrapper()
    {
        // Arrange
        var inner = AClient(new PublishReceipt("ses-1"));
        await using var provider = BuildWith(inner, enableLogging: false);

        // Act
        var client = provider.GetRequiredService<IEmailClient>();

        // Assert
        Assert.Same(inner, client);
    }

    private static IEmailClient AClient(FailureOr<PublishReceipt> result)
    {
        var client = Substitute.For<IEmailClient>();
        client.SendAsync(default, default!, default!, default).ReturnsForAnyArgs(ValueTask.FromResult(result));
        return client;
    }

    private static IEmailClient AHealthCheck(Failure? error)
    {
        var client = Substitute.For<IEmailClient>();
        client.CheckHealthAsync(default).ReturnsForAnyArgs(ValueTask.FromResult(error));
        return client;
    }

    private static ServiceProvider BuildWith(IEmailClient inner, bool enableLogging = true)
    {
        var services = TestHost.CreateServices();
        services.AddMsgHatch(o => o.EnableLogging = enableLogging).UseEmailClient(_ => inner);
        return services.Build();
    }

    [Fact]
    public async Task SendAsync_EmailWithTwoAttachments_LogsTheirCountAndBytesAndNoFileName_D611()
    {
        // Arrange
        const string fileName = "client1@example.com.pdf"; // a file name can hold personal data
        var (inner, id) = (AClient(new PublishReceipt("ses-7")), Guid.NewGuid());
        var email = TestMessages.AnEmail() with
        {
            Attachments =
            [
                new EmailAttachment { FileName = fileName, ContentType = "application/pdf", Length = 5, Key = "k1" },
                new EmailAttachment { FileName = "terms.pdf", ContentType = "application/pdf", Length = 7, Key = "k2" },
            ],
        };
        EmailAttachmentContent[] files = [new(fileName, "application/pdf", new MemoryStream()), new("terms.pdf", "application/pdf", new MemoryStream())];
        await using var provider = BuildWith(inner);

        // Act
        await provider.GetRequiredService<IEmailClient>().SendAsync(id, email, files, Ct);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal(
            ("2", "12", false),
            (record.GetStructuredStateValue("AttachmentCount"), record.GetStructuredStateValue("AttachmentBytes"), record.ContainsText(fileName)));
        await inner.Received(1).SendAsync(id, email, files, Ct);
    }
}
