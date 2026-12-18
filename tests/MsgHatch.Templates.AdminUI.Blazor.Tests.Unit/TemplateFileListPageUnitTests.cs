using Bunit;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using MsgHatch.AdminUI.Blazor;
using MsgHatch.Domain.Failures;
using MsgHatch.Templates.AdminUI.Blazor.Tests.Unit.TestTypes;
using MsgHatch.Templates.Management;
using MsgHatch.Tests.Shared;
using NSubstitute;
using static MsgHatch.Templates.AdminUI.Blazor.Tests.Unit.TestTypes.TemplateTestData;

namespace MsgHatch.Templates.AdminUI.Blazor.Tests.Unit;

/// <summary>The page of the static files of the templates (D617): the list, the filters, the download, the delete, and the upload.</summary>
public sealed class TemplateFileListPageUnitTests : TemplatePageContext
{
    private const string _fileHex = "255044462D312E37";

    private static readonly TemplateQuery _allFiles = new() { Type = TemplateAttachments.Type };

    private readonly BunitJSInterop _download;

    public TemplateFileListPageUnitTests()
    {
        _download = JSInterop.SetupModule(AdminDownloads.ModulePath);
        _download.SetupVoid("download", static _ => true).SetVoidResult();
    }

    [Fact]
    public void Render_TwoFiles_ShowsARowForEachFileWithTheButtonsDownloadAndDelete()
    {
        // Arrange
        GivenFiles(new TemplateEntry(FileLookup(), 7) { VersionText = "2030-01-01 00:00:00 UTC" }, new TemplateEntry(FileLookup("hu-HU", "acme"), 3));

        // Act
        var cut = Render<TemplateFileListPage>();

        // Assert
        var rows = cut.FindAll("tr[data-row]");
        Assert.Equal(
            ("terms.pdf | en | All companies | 2030-01-01 00:00:00 UTC", "terms.pdf | hu-HU | acme | 3", "Download | Delete"),
            (string.Join(" | ", rows[0].Children.SkipLast(1).Select(static cell => cell.TextContent)),
                string.Join(" | ", rows[1].Children.SkipLast(1).Select(static cell => cell.TextContent)),
                string.Join(" | ", rows[0].Children[^1].Children.Select(static button => button.TextContent))));
        Queries.Received(1).GetTemplatesAsync(_allFiles, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Render_TextOfTheTypeAttachments_ShowsOnlyTheRowOfTheFile()
    {
        // Arrange
        var text = new TemplateLookup(TemplateAttachments.Type, "en", Scope: null, "subject", TemplatePartKind.PlainText); // a text template, no file
        GivenFiles(new TemplateEntry(text, 2), new TemplateEntry(FileLookup(), 7));

        // Act
        var cut = Render<TemplateFileListPage>();

        // Assert
        Assert.Equal("terms.pdf", Assert.Single(cut.FindAll("tr[data-row]")).Children[0].TextContent);
    }

    [Fact]
    public void Render_NoFile_ShowsTheEmptyState()
    {
        // Arrange
        GivenFiles();

        // Act
        var cut = Render<TemplateFileListPage>();

        // Assert
        Assert.Equal(("Template files", "There are no template files."), (cut.Find("[data-list-header] h1").TextContent, cut.Find("[data-state=empty]").TextContent));
    }

    [Fact]
    public void Render_Unavailable_ShowsTheTextOfUnavailable()
    {
        // Arrange
        Queries.GetTemplatesAsync(Arg.Any<TemplateQuery>(), Arg.Any<CancellationToken>()).Returns(Fail<IReadOnlyList<TemplateEntry>>(FailureTypes.Unavailable));

        // Act
        var cut = Render<TemplateFileListPage>();

        // Assert
        Assert.Equal(AdminErrors.UnavailableText, cut.Find(".alert-danger").TextContent);
    }

    [Fact]
    public void Change_CompanyFilter_ReadsTheFilesOfTheCompanyAfterAPauseOf500Ms()
    {
        // Arrange
        GivenFiles(new TemplateEntry(FileLookup(), 7));
        var cut = Render<TemplateFileListPage>();

        // Act
        cut.Find("#msghatch-file-company").Input("acme");
        Clock.Advance(TimeSpan.FromMilliseconds(499));
        var beforeThePause = Queries.ReceivedCalls().Count();
        Clock.Advance(TimeSpan.FromMilliseconds(1));

        // Assert
        cut.WaitForAssertion(() => Queries.Received(1).GetTemplatesAsync(_allFiles with { Scope = "acme" }, Arg.Any<CancellationToken>()));
        Assert.Equal(1, beforeThePause);
    }

    [Fact]
    public void Change_LanguageFilter_ShowsOnlyTheFilesOfThatLanguage()
    {
        // Arrange
        GivenFiles(new TemplateEntry(FileLookup(), 7), new TemplateEntry(FileLookup("hu-HU"), 3));
        var cut = Render<TemplateFileListPage>();

        // Act
        cut.Find("#msghatch-file-language-filter").Input("HU-hu");
        Clock.Advance(TimeSpan.FromMilliseconds(500));

        // Assert
        cut.WaitForAssertion(() => Assert.Equal(["hu-HU"], cut.FindAll("tr[data-row]").Select(static row => row.Children[1].TextContent)));
        Queries.Received(2).GetTemplatesAsync(_allFiles, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void ClickDownload_File_StreamsItsBytesWithItsNameToTheModuleOfTheDownload()
    {
        // Arrange
        GivenFiles(new TemplateEntry(FileLookup(), 7));
        Queries.GetTemplateFileAsync(FileLookup(), Arg.Any<CancellationToken>())
            .Returns(Ok(new TemplateFile(new TemplateKey("terms", 7), Convert.FromHexString(_fileHex))));
        var cut = Render<TemplateFileListPage>();

        // Act
        cut.Find("[data-action=download]").Click();

        // Assert
        cut.WaitForAssertion(() => _download.VerifyInvoke("download"));
        var invocation = _download.VerifyInvoke("download");
        var stream = Assert.IsType<DotNetStreamReference>(invocation.Arguments[1]).Stream;
        Assert.Equal(("terms.pdf", _fileHex), (invocation.Arguments[0], Convert.ToHexString(Assert.IsType<MemoryStream>(stream).ToArray())));
    }

    [Fact]
    public void ClickDownload_NotFound_ShowsTheErrorAboveTheListAndStartsNoDownload()
    {
        // Arrange
        GivenFiles(new TemplateEntry(FileLookup(), 7));
        Queries.GetTemplateFileAsync(FileLookup(), Arg.Any<CancellationToken>()).Returns(Fail<TemplateFile>(FailureTypes.NotFound, "No static file."));
        var cut = Render<TemplateFileListPage>();

        // Act
        cut.Find("[data-action=download]").Click();

        // Assert
        cut.WaitForAssertion(() => Assert.Equal("No static file.", cut.Find("[data-list-body] > .alert-danger").TextContent));
        _download.VerifyNotInvoke("download");
    }

    [Fact]
    public void ClickDownload_ErrorOfTheBrowser_ShowsTheErrorAboveTheList()
    {
        // Arrange
        GivenFiles(new TemplateEntry(FileLookup(), 7));
        Queries.GetTemplateFileAsync(FileLookup(), Arg.Any<CancellationToken>())
            .Returns(Ok(new TemplateFile(new TemplateKey("terms", 7), Convert.FromHexString(_fileHex))));
        _download.SetupVoid("download", static _ => true).SetException(new JSException("The blob failed."));
        var cut = Render<TemplateFileListPage>();

        // Act
        cut.Find("[data-action=download]").Click();

        // Assert
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-list-body] > .alert-danger")));
    }

    [Fact]
    public void ClickDelete_Row_ShowsTheQuestionWithTheDetailsOfThatRow()
    {
        // Arrange
        GivenFiles(new TemplateEntry(FileLookup("hu-HU", "acme"), 3));
        var cut = Render<TemplateFileListPage>();

        // Act
        cut.Find("[data-action=delete]").Click();

        // Assert
        Assert.Equal(
            ("Do you want to delete the file terms.pdf in hu-HU?", "Name terms.pdf | Language hu-HU | Company acme | Version 3", 1),
            (cut.Find(".modal-body p").TextContent,
                string.Join(" | ", cut.Find(".modal [data-metadata]").Children.Select(static item => item.TextContent)),
                cut.FindAll(".modal [data-delete-effect]").Count));
    }

    [Fact]
    public void ClickConfirmDelete_Row_DeletesTheFileAndLoadsTheListAgain()
    {
        // Arrange
        GivenFiles(new TemplateEntry(FileLookup(), 7));
        Commands.DeleteTemplateFileAsync(FileLookup(), Arg.Any<CancellationToken>()).Returns(ValueTask.FromResult<Failure?>(null));
        var cut = Render<TemplateFileListPage>();
        cut.Find("[data-action=delete]").Click();

        // Act
        cut.Find("[data-action=confirm-delete]").Click();

        // Assert
        cut.WaitForAssertion(() => Queries.Received(2).GetTemplatesAsync(_allFiles, Arg.Any<CancellationToken>()));
        Commands.Received(1).DeleteTemplateFileAsync(FileLookup(), Arg.Any<CancellationToken>());
        Assert.Empty(cut.FindAll(".modal"));
    }

    [Fact]
    public void ClickConfirmDelete_Rejected_ShowsTheTextOfRejectedAboveTheList()
    {
        // Arrange
        GivenFiles(new TemplateEntry(FileLookup(), 7));
        Commands.DeleteTemplateFileAsync(FileLookup(), Arg.Any<CancellationToken>()).Returns(ValueTask.FromResult<Failure?>(new Failure(FailureTypes.Rejected)));
        var cut = Render<TemplateFileListPage>();
        cut.Find("[data-action=delete]").Click();

        // Act
        cut.Find("[data-action=confirm-delete]").Click();

        // Assert
        cut.WaitForAssertion(() => Assert.Equal(AdminErrors.RejectedText, cut.Find("[data-list-body] > .alert-danger").TextContent));
        Queries.Received(1).GetTemplatesAsync(_allFiles, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void UploadFile_SelectedFile_SuggestsItsNameInSmallLetters()
    {
        // Arrange
        GivenFiles();
        var cut = Render<TemplateFileListPage>();
        cut.Find("[data-action=upload]").Click();

        // Act
        cut.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromBinary(Convert.FromHexString(_fileHex), "Terms-2030.PDF"));

        // Assert
        cut.WaitForAssertion(() => Assert.Equal("terms-2030.pdf", cut.Find("#msghatch-file-name").GetAttribute("value")));
    }

    [Fact]
    public void ClickUpload_NewFile_SavesItsBytesWithTheVersion0AndLoadsTheListAgain()
    {
        // Arrange
        GivenFiles();
        byte[]? saved = null;
        Commands.SaveTemplateFileAsync(FileLookup("hu-HU", "acme"), Arg.Do<ReadOnlyMemory<byte>>(content => saved = content.ToArray()), 0, Arg.Any<CancellationToken>())
            .Returns(Ok(new TemplateEntry(FileLookup("hu-HU", "acme"), 9)));
        var cut = AnUploadDialog("terms.pdf");
        cut.Find("#msghatch-file-language").Change("hu-HU");
        cut.Find("#msghatch-file-new-company").Change("acme");

        // Act
        cut.Find("[data-action=confirm-upload]").Click();

        // Assert
        cut.WaitForAssertion(() => Queries.Received(2).GetTemplatesAsync(_allFiles, Arg.Any<CancellationToken>()));
        Assert.Equal((_fileHex, 0), (Convert.ToHexString(saved!), cut.FindAll(".modal").Count));
    }

    [Fact]
    public void ClickUpload_StoredFile_SavesWithTheVersionOfTheStoredFile()
    {
        // Arrange
        GivenFiles(new TemplateEntry(FileLookup(), 7), new TemplateEntry(FileLookup("hu-HU"), 3));
        Commands.SaveTemplateFileAsync(default, default, default, Xunit.TestContext.Current.CancellationToken).ReturnsForAnyArgs(Ok(new TemplateEntry(FileLookup(), 8)));
        var cut = AnUploadDialog("terms.pdf");

        // Act
        cut.Find("[data-action=confirm-upload]").Click();

        // Assert
        cut.WaitForAssertion(() => Commands.Received(1).SaveTemplateFileAsync(FileLookup(), Arg.Any<ReadOnlyMemory<byte>>(), 7, Arg.Any<CancellationToken>()));
    }

    [Theory]
    [InlineData("a name with no extension", "terms", 8)]
    [InlineData("a name with two dots", "terms.v2.pdf", 8)]
    [InlineData("a file of more than 10 MiB", "terms.pdf", 10_485_761)]
    public void ClickUpload_FileThatBreaksARule_ShowsValidationFailedInTheDialogWithNoSave(string row, string name, int bytes)
    {
        // Arrange
        GivenFiles();
        var cut = AnUploadDialog("terms.pdf", new byte[bytes]); // the row breaks one rule of an upload
        cut.Find("#msghatch-file-name").Change(name);

        // Act
        cut.Find("[data-action=confirm-upload]").Click();

        // Assert
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".modal .alert-danger")));
        Assert.Equal((row, 1), (row, ApiCalls));
    }

    [Fact]
    public void ClickUpload_FileAboveTheMaxFileBytesOfTheOptions_ShowsTheErrorInTheDialogWithNoSave()
    {
        // Arrange
        Services.Configure<TemplateFileOptions>(static options => options.MaxFileBytes = 16);
        GivenFiles();
        var cut = AnUploadDialog("terms.pdf", new byte[17]); // one byte above the limit of the options

        // Act
        cut.Find("[data-action=confirm-upload]").Click();

        // Assert
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".modal .alert-danger")));
        Assert.Equal(1, ApiCalls);
    }

    [Fact]
    public void ClickUpload_FileAtTheMaxFileBytesOfTheOptions_SavesItsBytes()
    {
        // Arrange
        Services.Configure<TemplateFileOptions>(static options => options.MaxFileBytes = 16);
        GivenFiles();
        Commands.SaveTemplateFileAsync(default, default, default, Xunit.TestContext.Current.CancellationToken).ReturnsForAnyArgs(Ok(new TemplateEntry(FileLookup(), 1)));
        var cut = AnUploadDialog("terms.pdf", new byte[16]);

        // Act
        cut.Find("[data-action=confirm-upload]").Click();

        // Assert
        cut.WaitForAssertion(() => Commands.Received(1).SaveTemplateFileAsync(FileLookup(), Arg.Is<ReadOnlyMemory<byte>>(static content => content.Length == 16), 0, Arg.Any<CancellationToken>()));
    }

    [Fact]
    public void ClickUpload_Conflict_ShowsTheTextOfConflictInTheDialog()
    {
        // Arrange
        GivenFiles();
        Commands.SaveTemplateFileAsync(default, default, default, Xunit.TestContext.Current.CancellationToken).ReturnsForAnyArgs(Fail<TemplateEntry>(FailureTypes.Conflict));
        var cut = AnUploadDialog("terms.pdf");

        // Act
        cut.Find("[data-action=confirm-upload]").Click();

        // Assert
        cut.WaitForAssertion(() => Assert.Equal(AdminErrors.ConflictText, cut.Find(".modal .alert-danger").TextContent));
    }

    [Fact]
    public void ClickCancelUpload_SelectedFile_ClosesTheDialogWithNoSave()
    {
        // Arrange
        GivenFiles();
        var cut = AnUploadDialog("terms.pdf");

        // Act
        cut.Find("[data-action=cancel-upload]").Click();

        // Assert
        Assert.Equal((0, 0), (cut.FindAll(".modal").Count, Commands.ReceivedCalls().Count()));
    }

    [Fact]
    public void Render_Prerender_MakesNoApiCall_I9()
    {
        // Arrange
        Prerender();

        // Act
        Render<TemplateFileListPage>();

        // Assert
        Assert.Equal(0, ApiCalls);
    }

    [Fact]
    public async Task Dispose_DuringTheLoad_CancelsTheTokenOfTheLoad_D384()
    {
        // Arrange
        var load = CallUntilTheClose.Of(Queries.GetTemplatesAsync(Arg.Any<TemplateQuery>(), Arg.Any<CancellationToken>()));
        Render<TemplateFileListPage>();

        // Act
        await DisposeComponentsAsync();

        // Assert
        Assert.True(load.Token?.IsCancellationRequested);
    }

    private IRenderedComponent<TemplateFileListPage> AnUploadDialog(string fileName, byte[]? content = null)
    {
        var cut = Render<TemplateFileListPage>();
        cut.Find("[data-action=upload]").Click();
        cut.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromBinary(content ?? Convert.FromHexString(_fileHex), fileName));
        cut.WaitForAssertion(() => Assert.Null(cut.Find("[data-action=confirm-upload]").GetAttribute("disabled")));
        return cut;
    }

    private void GivenFiles(params TemplateEntry[] entries) =>
        Queries.GetTemplatesAsync(Arg.Any<TemplateQuery>(), Arg.Any<CancellationToken>()).Returns(Ok<IReadOnlyList<TemplateEntry>>(entries));

    private static TemplateLookup FileLookup(string language = "en", string? scope = null) =>
        new(TemplateAttachments.Type, language, scope, "terms.pdf", TemplatePartKind.File);
}
