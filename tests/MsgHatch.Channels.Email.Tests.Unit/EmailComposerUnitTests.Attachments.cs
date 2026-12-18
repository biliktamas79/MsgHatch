using System.Text;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Routing;
using MsgHatch.Templates;
using MsgHatch.Channels.Email.Tests.Unit.TestTypes;
using NSubstitute;
using static MsgHatch.Channels.Email.Tests.Unit.TestTypes.TestRoutes;

namespace MsgHatch.Channels.Email.Tests.Unit;

/// <summary>The attachments of the email composer (D606, D607, D610), with the attachment store substitute of <see cref="ComposerDoubles"/>.</summary>
public sealed partial class EmailComposerUnitTests
{
    private const string _invitePart = "invite";

    public static TheoryData<string, string[], FailureType?> LimitRows => new()
    {
        { "2 files, the count limit", ["a", "b"], null },
        { "3 files, above the count limit", ["a", "b", "c"], FailureTypes.ValidationFailed },
        { "6 bytes, the size limit", ["abc", "def"], null },
        { "7 bytes, above the size limit", ["abc", "defg"], FailureTypes.ValidationFailed },
    };

    public static TheoryData<string, string, FailureType?> FileNameRows => new()
    {
        { "an accented name", "Számla 2030.pdf", null },
        { "255 characters", new string('a', 255), null },
        { "white space only", "   ", null },
        { "empty", string.Empty, FailureTypes.ValidationFailed },
        { "256 characters", new string('a', 256), FailureTypes.ValidationFailed },
        { "a slash", "a/b.pdf", FailureTypes.ValidationFailed },
        { "a backslash", "a\\b.pdf", FailureTypes.ValidationFailed },
        { "a control character", "a\tb.pdf", FailureTypes.ValidationFailed },
    };

    public static TheoryData<string, string, FailureType?> ContentTypeRows => new()
    {
        { "type and subtype", "application/pdf", null },
        { "a parameter", "text/plain; charset=utf-8", null },
        { "no subtype", "application/", FailureTypes.ValidationFailed },
        { "no type", "/pdf", FailureTypes.ValidationFailed },
        { "no slash", "pdf", FailureTypes.ValidationFailed },
        { "empty", string.Empty, FailureTypes.ValidationFailed },
    };

    [Fact]
    public async Task ComposeAsync_FilesOfTheSelectorAndARenderedPart_GivesTheFilesWithTheKeysOfTheStore_D607()
    {
        // Arrange
        var terms = AFile("terms");
        _doubles.Attachments = a => a.WithAttachments(_ => [terms]).WithRenderedAttachment(_invitePart, "invite.ics", "text/calendar");

        // Act
        var result = await _doubles.ComposeAsync(AnEmailRoute("u1"));

        // Assert
        Assert.Equal(
            [
                new EmailAttachment { FileName = "terms.pdf", ContentType = "application/pdf", Length = 5, Key = "key-terms" },
                new EmailAttachment { FileName = "invite.ics", ContentType = "text/calendar", Length = 7, Key = "key-Text u1" },
            ],
            Assert.Single(result.Value).Value.Attachments!);
    }

    [Fact]
    public async Task ComposeAsync_RenderedPart_PreparesItAsAnOptionalTextPartInTheLanguageAndScopeOfTheHtmlBody_D607()
    {
        // Arrange
        _doubles.Attachments = a => a.WithRenderedAttachment(_invitePart, "invite.ics", "text/calendar");
        _doubles.LookupOf = static request => new(request.Type, "en", null, request.Part, request.Kind);

        // Act
        await _doubles.ComposeAsync(AnEmailRoute("u1", "hu-HU", templateScope: "acme"));

        // Assert
        Assert.Equal(
            new TemplateRequest(_type, "en", null, _invitePart, TemplatePartKind.PlainText, Optional: true),
            _doubles.Prepares[^1]);
    }

    [Fact]
    public async Task ComposeAsync_MissingTemplateOfARenderedPart_GivesNoAttachment_D607()
    {
        // Arrange
        _doubles.Attachments = a => a.WithRenderedAttachment(_invitePart, "invite.ics", "text/calendar");
        _doubles.PrepareResult = request => request.Part == _invitePart ? new Failure(FailureTypes.NotFound) : _doubles.TheTemplate(request);

        // Act
        var result = await _doubles.ComposeAsync(AnEmailRoute("u1"));

        // Assert
        Assert.Null(Assert.Single(result.Value).Value.Attachments);
        await _doubles.AttachmentStore.DidNotReceiveWithAnyArgs().SaveAsync(default, default, default, Ct);
    }

    [Fact]
    public async Task ComposeAsync_OneSharedListForThreeRoutes_SavesEachFileOneTime_D607()
    {
        // Arrange
        IReadOnlyList<EmailAttachmentSource> shared = [AFile("terms"), AFile("price")];
        _doubles.Attachments = a => a.WithAttachments(_ => shared);

        // Act
        var result = await _doubles.ComposeAsync(AnEmailRoute("u1"), AnEmailRoute("u2"), AnEmailRoute("u3", "hu"));

        // Assert
        Assert.Equal(
            ["key-terms,key-price", "key-terms,key-price", "key-terms,key-price"],
            result.Value.Select(static email => string.Join(',', email.Value.Attachments!.Select(static file => file.Key))));
        await _doubles.AttachmentStore.ReceivedWithAnyArgs(2).SaveAsync(default, default, default, Ct);
    }

    [Fact]
    public async Task ComposeAsync_FileOfAReceivedMessageOfATenant_SavesItWithTheDayAndTheTenantOfTheMessage_D605()
    {
        // Arrange
        var tenant = new TenantId("acme");
        _doubles.Tenant = tenant;
        _doubles.Attachments = a => a.WithAttachments(_ => [AFile("terms")]);

        // Act
        await _doubles.ComposeAsync(AnEmailRoute("u1"));

        // Assert
        await _doubles.AttachmentStore.Received(1).SaveAsync(
            TestMessages.CreatedAtUtc, tenant, Arg.Is<ReadOnlyMemory<byte>>(content => content.Length == 5), Arg.Any<CancellationToken>());
    }

    [Theory]
    [MemberData(nameof(LimitRows))]
    public async Task ComposeAsync_FilesAtAndAboveALimit_FailsOnlyTheRouteAboveTheLimit_D610(string row, string[] contents, FailureType? expected)
    {
        // Arrange
        _doubles.Configuration["MsgHatch:EmailAttachments:MaxCount"] = "2";
        _doubles.Configuration["MsgHatch:EmailAttachments:MaxTotalBytes"] = "6";
        _doubles.Attachments = a => a.WithAttachments(payload => payload.Name == "u1" ? [.. contents.Select(AFile)] : [AFile("a")]);

        // Act
        var result = await _doubles.ComposeAsync(AnEmailRoute("u1"), AnEmailRoute("u2"));

        // Assert
        Assert.Equal((row, expected, true), (row, result.Value[0].Failure?.Type, result.Value[1].IsSuccess));
    }

    [Theory]
    [MemberData(nameof(FileNameRows))]
    public async Task ComposeAsync_FileName_FailsTheRouteOnlyForANameThatBreaksTheRule_D610(string row, string fileName, FailureType? expected)
    {
        // Arrange
        _doubles.Attachments = a => a.WithAttachments(_ => [AFile("terms") with { FileName = fileName }]);

        // Act
        var result = await _doubles.ComposeAsync(AnEmailRoute("u1"));

        // Assert
        Assert.Equal((row, expected), (row, Assert.Single(result.Value).Failure?.Type));
    }

    [Fact]
    public async Task ComposeAsync_FileNameWithASlash_GivesAnErrorWithNoFileName_D610()
    {
        // Arrange
        const string fileName = "client1@example.com/invoice.pdf"; // the name has a slash, and holds personal data
        _doubles.Attachments = a => a.WithAttachments(_ => [AFile("terms") with { FileName = fileName }]);

        // Act
        var result = await _doubles.ComposeAsync(AnEmailRoute("u1"));

        // Assert
        Assert.DoesNotContain("client1@example.com", Assert.Single(result.Value).Failure!.Message, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(ContentTypeRows))]
    public async Task ComposeAsync_ContentType_FailsTheRouteOnlyForAContentTypeThatBreaksTheRule_D610(string row, string contentType, FailureType? expected)
    {
        // Arrange
        _doubles.Attachments = a => a.WithAttachments(_ => [AFile("terms") with { ContentType = contentType }]);

        // Act
        var result = await _doubles.ComposeAsync(AnEmailRoute("u1"));

        // Assert
        Assert.Equal((row, expected), (row, Assert.Single(result.Value).Failure?.Type));
    }

    [Fact]
    public async Task ComposeAsync_NullFileInTheList_FailsTheRouteWithValidationFailed()
    {
        // Arrange
        _doubles.Attachments = a => a.WithAttachments(_ => [AFile("terms"), null!]); // a selector of the host gives a null file

        // Act
        var result = await _doubles.ComposeAsync(AnEmailRoute("u1"));

        // Assert
        Assert.Equal(FailureTypes.ValidationFailed, Assert.Single(result.Value).Failure?.Type);
    }

    [Fact]
    public async Task ComposeAsync_SelectorGivesNull_GivesNoAttachment()
    {
        // Arrange
        _doubles.Attachments = a => a.WithAttachments(_ => null);

        // Act
        var result = await _doubles.ComposeAsync(AnEmailRoute("u1"));

        // Assert
        Assert.Null(Assert.Single(result.Value).Value.Attachments);
    }

    [Fact]
    public async Task ComposeAsync_SaveFails_FailsTheRouteWithTheErrorOfTheStore()
    {
        // Arrange
        _doubles.Attachments = a => a.WithAttachments(_ => [AFile("terms")]);
        _doubles.AttachmentStore.SaveAsync(default, default, default, Ct)
            .ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<string>.ForFailure(new Failure(FailureTypes.Unavailable))));

        // Act
        var result = await _doubles.ComposeAsync(AnEmailRoute("u1"));

        // Assert
        Assert.Equal(FailureTypes.Unavailable, Assert.Single(result.Value).Failure?.Type);
    }

    [Fact]
    public async Task ComposeAsync_RegistrationWithNoAttachments_GivesNoAttachmentAndSavesNothing()
    {
        // Act
        var result = await _doubles.ComposeAsync(AnEmailRoute("u1"));

        // Assert
        Assert.Null(Assert.Single(result.Value).Value.Attachments);
        await _doubles.AttachmentStore.DidNotReceiveWithAnyArgs().SaveAsync(default, default, default, Ct);
    }

    /// <summary>A PDF file of the name <c>{content}.pdf</c> with the UTF-8 bytes of the content.</summary>
    private static EmailAttachmentSource AFile(string content) =>
        new() { FileName = $"{content}.pdf", ContentType = "application/pdf", Content = Encoding.UTF8.GetBytes(content) };
}
