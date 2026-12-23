using Bunit;
using Microsoft.JSInterop;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Management;
using NSubstitute;

namespace MsgHatch.AdminUI.Blazor.Tests.Unit;

/// <summary>The download of the attachments of an outgoing message in its content panel (D617).</summary>
public sealed partial class OutgoingMessagePageUnitTests
{
    private const string _fileHex = "255044462D312E37";
    private const string _contentWithFiles =
        """{"envelope":{"subject":"Invoice","attachments":[{"fileName":"terms.pdf","contentType":"application/pdf","length":8,"key":"a"},{"fileName":"számla 2030.pdf","contentType":"application/pdf","length":8,"key":"b"}]}}""";

    [Fact]
    public void ClickShowContent_EnvelopeWithTwoFiles_ShowsADownloadButtonForEachFileByItsName()
    {
        // Arrange
        GivenMessage(Detail());
        DeliveryQueries.GetOutgoingContentAsync(_id, Arg.Any<CancellationToken>()).Returns(Ok(new MessageContent(_id, _contentWithFiles)));
        var cut = RenderPage();

        // Act
        cut.Find("[data-action=show-content]").Click();

        // Assert
        cut.WaitForAssertion(() => Assert.Equal(
            "Download terms.pdf | Download számla 2030.pdf",
            string.Join(" | ", cut.FindAll("[data-action=download-attachment]").Select(static button => button.TextContent))));
        DeliveryQueries.DidNotReceiveWithAnyArgs().GetOutgoingAttachmentAsync(default, default, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("an envelope with no attachments", """{"envelope":{"subject":"Invoice"}}""")]
    [InlineData("a text that is not JSON", "not { json")]
    [InlineData("attachments that are not a list", """{"envelope":{"attachments":"terms.pdf"}}""")]
    public void ClickShowContent_ContentWithNoListOfFiles_ShowsNoDownloadButton(string row, string content)
    {
        // Arrange
        GivenMessage(Detail());
        DeliveryQueries.GetOutgoingContentAsync(_id, Arg.Any<CancellationToken>()).Returns(Ok(new MessageContent(_id, content)));
        var cut = RenderPage();

        // Act
        cut.Find("[data-action=show-content]").Click();

        // Assert
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-content]")));
        Assert.Equal((row, 0), (row, cut.FindAll("[data-action=download-attachment]").Count));
    }

    [Fact]
    public void ClickDownloadAttachment_SecondFile_StreamsTheFileOfItsPositionWithItsNameToTheModuleOfTheDownload()
    {
        // Arrange
        var download = JSInterop.SetupModule(AdminDownloads.ModulePath);
        download.SetupVoid("download", static _ => true).SetVoidResult();
        GivenMessage(Detail());
        DeliveryQueries.GetOutgoingContentAsync(_id, Arg.Any<CancellationToken>()).Returns(Ok(new MessageContent(_id, _contentWithFiles)));
        DeliveryQueries.GetOutgoingAttachmentAsync(_id, 1, Arg.Any<CancellationToken>())
            .Returns(Ok(new OutgoingAttachment("számla 2030.pdf", "application/pdf", new MemoryStream(Convert.FromHexString(_fileHex)))));
        var cut = RenderPage();
        cut.Find("[data-action=show-content]").Click();

        // Act
        cut.FindAll("[data-action=download-attachment]")[1].Click();

        // Assert
        cut.WaitForAssertion(() => download.VerifyInvoke("download"));
        var invocation = download.VerifyInvoke("download");
        var stream = Assert.IsType<MemoryStream>(Assert.IsType<DotNetStreamReference>(invocation.Arguments[1]).Stream);
        Assert.Equal(("számla 2030.pdf", _fileHex), (invocation.Arguments[0], Convert.ToHexString(stream.ToArray())));
    }

    [Fact]
    public async Task ClickDownloadAttachment_PageThatClosesBeforeTheFileArrives_DisposesTheFile()
    {
        // Arrange
        JSInterop.SetupModule(AdminDownloads.ModulePath).SetupVoid("download", static _ => true).SetVoidResult();
        GivenMessage(Detail());
        DeliveryQueries.GetOutgoingContentAsync(_id, Arg.Any<CancellationToken>()).Returns(Ok(new MessageContent(_id, _contentWithFiles)));
        var file = new TaskCompletionSource<FailureOr<OutgoingAttachment>>();
        DeliveryQueries.GetOutgoingAttachmentAsync(_id, 0, Arg.Any<CancellationToken>()).Returns(new ValueTask<FailureOr<OutgoingAttachment>>(file.Task));
        var content = new MemoryStream(Convert.FromHexString(_fileHex));
        var cut = RenderPage();
        cut.Find("[data-action=show-content]").Click();
        var click = cut.Find("[data-action=download-attachment]").ClickAsync();
        await DisposeComponentsAsync();

        // Act
        file.SetResult(new OutgoingAttachment("terms.pdf", "application/pdf", content));
        await click.WaitAsync(TimeSpan.FromSeconds(10), TimeProvider.System, Xunit.TestContext.Current.CancellationToken);

        // Assert
        Assert.False(content.CanRead);
    }

    [Fact]
    public void ClickDownloadAttachment_FileThatThePurgeDeleted_ShowsTheErrorInThePanel()
    {
        // Arrange
        GivenMessage(Detail());
        DeliveryQueries.GetOutgoingContentAsync(_id, Arg.Any<CancellationToken>()).Returns(Ok(new MessageContent(_id, _contentWithFiles)));
        DeliveryQueries.GetOutgoingAttachmentAsync(_id, 0, Arg.Any<CancellationToken>()).Returns(ValueTask.FromResult(FailureOr<OutgoingAttachment>.ForFailure(new Failure(FailureTypes.NotFound, "No file."))));
        var cut = RenderPage();
        cut.Find("[data-action=show-content]").Click();

        // Act
        cut.Find("[data-action=download-attachment]").Click();

        // Assert
        cut.WaitForAssertion(() => Assert.Equal("No file.", cut.Find("[data-attachments] + .alert-danger").TextContent));
    }
}
