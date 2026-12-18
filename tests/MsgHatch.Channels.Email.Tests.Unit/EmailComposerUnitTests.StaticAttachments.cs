using MsgHatch.Channels.Email.Tests.Unit.TestTypes;
using MsgHatch.Domain.Attachments;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Templates;
using NSubstitute;
using static MsgHatch.Channels.Email.Tests.Unit.TestTypes.TestRoutes;

namespace MsgHatch.Channels.Email.Tests.Unit;

/// <summary>
/// The static attachments of the email composer (D614): the list part <c>attachments</c>, and the static files of the
/// template store substitute of <see cref="ComposerDoubles"/>.
/// </summary>
public sealed partial class EmailComposerUnitTests
{
    private const string _listPart = "attachments";

    [Fact]
    public async Task ComposeAsync_StaticList_GivesEachFileWithTheContentTypeOfItsExtensionAndTheKeyOfTheStore_D614()
    {
        // Arrange
        WithStaticList(static _ => "terms.pdf\nlogo.png\nnotes.xyz\nreport.docx", "en::terms.pdf", "en::logo.png", "en::notes.xyz", "en::report.docx");

        // Act
        var result = await _doubles.ComposeAsync(AnEmailRoute("u1"));

        // Assert
        Assert.Equal(
            [
                new EmailAttachment { FileName = "terms.pdf", ContentType = "application/pdf", Length = 13, Key = "key-static-en::terms.pdf" },
                new EmailAttachment { FileName = "logo.png", ContentType = "image/png", Length = 12, Key = "key-static-en::logo.png" },
                new EmailAttachment { FileName = "notes.xyz", ContentType = "application/octet-stream", Length = 13, Key = "key-static-en::notes.xyz" },
                new EmailAttachment
                {
                    FileName = "report.docx",
                    ContentType = "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
                    Length = 15,
                    Key = "key-static-en::report.docx",
                },
            ],
            Assert.Single(result.Value).Value.Attachments!);
    }

    [Fact]
    public async Task ComposeAsync_StaticList_PreparesTheOptionalTextPartAndFindsEachFileInTheLanguageAndScopeOfTheHtmlBody_D614()
    {
        // Arrange
        WithStaticList(static _ => "terms.pdf", "en::terms.pdf");
        _doubles.LookupOf = static request => new(request.Type, "en", null, request.Part, request.Kind);

        // Act
        await _doubles.ComposeAsync(AnEmailRoute("u1", "hu-HU", templateScope: "acme"));

        // Assert
        Assert.Contains(new TemplateRequest(_type, "en", null, _listPart, TemplatePartKind.PlainText, Optional: true), _doubles.Prepares);
        Assert.Equal(["en::terms.pdf"], _doubles.FileLookups);
    }

    [Fact]
    public async Task ComposeAsync_ListWithSpacesAnEmptyLineAndASecondLineOfOneName_GivesEachFileOneTime_D614()
    {
        // Arrange
        WithStaticList(static _ => "  terms.pdf  \r\n\r\n terms.pdf\nlogo.png\n", "en::terms.pdf", "en::logo.png");

        // Act
        var result = await _doubles.ComposeAsync(AnEmailRoute("u1"));

        // Assert
        Assert.Equal(["terms.pdf", "logo.png"], Assert.Single(result.Value).Value.Attachments!.Select(static file => file.FileName));
    }

    [Fact]
    public async Task ComposeAsync_ListOfEachRoute_GivesTheEmailOfEachRouteTheFilesOfItsList_D614()
    {
        // Arrange
        WithStaticList(static payload => payload.Name == "u1" ? "terms.pdf" : string.Empty, "en::terms.pdf");

        // Act
        var result = await _doubles.ComposeAsync(AnEmailRoute("u1"), AnEmailRoute("u2"));

        // Assert
        Assert.Equal(
            ("terms.pdf", (IReadOnlyList<EmailAttachment>?)null),
            (Assert.Single(result.Value[0].Value.Attachments!).FileName, result.Value[1].Value.Attachments));
    }

    [Fact]
    public async Task ComposeAsync_OneStaticFileForThreeRoutes_FindsAndSavesItOneTime_D614()
    {
        // Arrange
        WithStaticList(static _ => "terms.pdf", "en::terms.pdf");

        // Act
        await _doubles.ComposeAsync(AnEmailRoute("u1"), AnEmailRoute("u2"), AnEmailRoute("u3"));

        // Assert
        Assert.Equal(["en::terms.pdf"], _doubles.FileLookups);
        await _doubles.AttachmentStore.ReceivedWithAnyArgs(1).SaveStaticAsync(default!, default, Ct);
        await _doubles.AttachmentStore.DidNotReceiveWithAnyArgs().SaveAsync(default, default, default, Ct);
    }

    [Fact]
    public async Task ComposeAsync_FileOfTheSharedStoreForAMessageOfATenant_SavesItWithNoTenantAndTheCompanyAndLanguageOfItsLookup_D615()
    {
        // Arrange
        _doubles.Tenant = new TenantId("t1");
        WithStaticList(static _ => "terms.pdf", "hu-HU:acme:terms.pdf");

        // Act
        await _doubles.ComposeAsync(AnEmailRoute("u1", "hu-HU", templateScope: "acme"));

        // Assert
        Assert.Equal([new AttachmentSource(null, "acme", "hu-HU", "terms.pdf")], _doubles.StaticSources);
    }

    [Fact]
    public async Task ComposeAsync_FileOfTheTemplateStoreOfTheTenant_SavesItWithTheTenantOfTheMessage_D615()
    {
        // Arrange
        var tenant = new TenantId("t1");
        _doubles.Tenant = tenant;
        WithStaticList(static _ => "terms.pdf");
        _doubles.TenantStaticFiles.Add("en::terms.pdf");

        // Act
        await _doubles.ComposeAsync(AnEmailRoute("u1"));

        // Assert
        Assert.Equal([new AttachmentSource(tenant, null, "en", "terms.pdf")], _doubles.StaticSources);
    }

    [Fact]
    public async Task ComposeAsync_SaveOfAStaticVersionFails_FailsTheRouteWithTheErrorOfTheStore_D615()
    {
        // Arrange
        WithStaticList(static _ => "terms.pdf", "en::terms.pdf");
        _doubles.AttachmentStore.SaveStaticAsync(default!, default, Ct)
            .ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<string>.ForFailure(new Failure(FailureTypes.Unavailable, "The root folder is missing."))));

        // Act
        var result = await _doubles.ComposeAsync(AnEmailRoute("u1"));

        // Assert
        Assert.Equal(FailureTypes.Unavailable, Assert.Single(result.Value).Failure?.Type);
    }

    [Fact]
    public async Task ComposeAsync_MissingStaticFile_FailsOnlyItsRouteWithTemplateInvalidAndNoName_D614()
    {
        // Arrange
        WithStaticList(static payload => payload.Name == "u1" ? "secret-name.pdf" : "terms.pdf", "en::terms.pdf"); // no file secret-name.pdf

        // Act
        var result = await _doubles.ComposeAsync(AnEmailRoute("u1"), AnEmailRoute("u2"));

        // Assert
        Assert.Equal((FailureTypes.TemplateInvalid, true), (result.Value[0].Failure?.Type, result.Value[1].IsSuccess));
        Assert.DoesNotContain("secret-name", result.Value[0].Failure!.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ComposeAsync_NameThatBreaksTheRule_FailsTheRouteWithTemplateInvalidAndNoName_D614()
    {
        // Arrange
        WithStaticList(static _ => "Secret-Name.pdf", "en::Secret-Name.pdf"); // a capital letter

        // Act
        var result = await _doubles.ComposeAsync(AnEmailRoute("u1"));

        // Assert
        var failure = Assert.Single(result.Value).Failure;
        Assert.Equal(FailureTypes.TemplateInvalid, failure?.Type);
        Assert.DoesNotContain("Secret-Name", failure!.Message, StringComparison.Ordinal);
        Assert.Empty(_doubles.FileLookups);
    }

    [Fact]
    public async Task ComposeAsync_StoreErrorOfAStaticFile_FailsTheRouteWithTheErrorOfTheStore_D614()
    {
        // Arrange
        WithStaticList(static _ => "terms.pdf", "en::terms.pdf");
        _doubles.FileError = new Failure(FailureTypes.Unavailable, "The store is down.");

        // Act
        var result = await _doubles.ComposeAsync(AnEmailRoute("u1"));

        // Assert
        Assert.Equal(FailureTypes.Unavailable, Assert.Single(result.Value).Failure?.Type);
    }

    [Fact]
    public async Task ComposeAsync_MissingTemplateOfTheList_GivesNoAttachmentAndFindsNoFile_D614()
    {
        // Arrange
        WithStaticList(static _ => "terms.pdf", "en::terms.pdf");
        _doubles.PrepareResult = request => request.Part == _listPart ? new Failure(FailureTypes.NotFound) : _doubles.TheTemplate(request);

        // Act
        var result = await _doubles.ComposeAsync(AnEmailRoute("u1"));

        // Assert
        Assert.Null(Assert.Single(result.Value).Value.Attachments);
        Assert.Empty(_doubles.FileLookups);
    }

    [Fact]
    public async Task ComposeAsync_StaticFilesAboveTheCountLimit_FailsTheRoute_D610()
    {
        // Arrange
        _doubles.Configuration["MsgHatch:EmailAttachments:MaxCount"] = "1";
        WithStaticList(static _ => "terms.pdf\nlogo.png", "en::terms.pdf", "en::logo.png"); // 2 files

        // Act
        var result = await _doubles.ComposeAsync(AnEmailRoute("u1"));

        // Assert
        Assert.Equal(FailureTypes.ValidationFailed, Assert.Single(result.Value).Failure?.Type);
    }

    /// <summary>Declares the static attachments, renders the list part for each payload, and puts the static files into the template store.</summary>
    private void WithStaticList(Func<TestPayload, string> list, params string[] files)
    {
        var render = _doubles.RenderResult;
        _doubles.Attachments = static a => a.WithStaticAttachments();
        _doubles.RenderResult = (request, payload) => request.Part == _listPart ? list(payload) : render(request, payload);
        _doubles.StaticFiles.UnionWith(files);
    }
}
