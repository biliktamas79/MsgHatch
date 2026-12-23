using Bunit;
using Microsoft.JSInterop;
using MsgHatch.Domain.Failures;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace MsgHatch.AdminUI.Blazor.Tests.Unit;

/// <summary>The download of a file of a page through the connection of the page (D617).</summary>
public sealed class AdminDownloadsUnitTests : BunitContext
{
    private const string _fileHex = "255044462D312E37";

    private readonly BunitJSModuleInterop _module;

    public AdminDownloadsUnitTests()
    {
        _module = JSInterop.SetupModule(AdminDownloads.ModulePath);
    }

    private static CancellationToken Ct => Xunit.TestContext.Current.CancellationToken;

    [Fact]
    public async Task DownloadAsync_Content_GivesTheNameAndTheStreamToTheModuleAndDisposesTheContent()
    {
        // Arrange
        const string fileName = "számla 2030.pdf";
        _module.SetupVoid("download", static _ => true).SetVoidResult();
        var content = new MemoryStream(Convert.FromHexString(_fileHex));

        // Act
        var error = await AdminDownloads.DownloadAsync(JSInterop.JSRuntime, fileName, content, Ct);

        // Assert
        var invocation = _module.VerifyInvoke("download");
        Assert.Equal(
            (null, fileName, true, false),
            (error, invocation.Arguments[0], ReferenceEquals(content, Assert.IsType<DotNetStreamReference>(invocation.Arguments[1]).Stream), content.CanRead));
    }

    [Fact]
    public async Task DownloadAsync_ErrorOfTheBrowser_GivesExceptionAndDisposesTheContent()
    {
        // Arrange
        _module.SetupVoid("download", static _ => true).SetException(new JSException("The blob failed."));
        var content = new MemoryStream(Convert.FromHexString(_fileHex));

        // Act
        var error = await AdminDownloads.DownloadAsync(JSInterop.JSRuntime, "terms.pdf", content, Ct);

        // Assert
        Assert.Equal((FailureTypes.Exception, false), (error?.Type, content.CanRead));
    }

    public static TheoryData<string, Exception> EndOfThePageRows => new()
    {
        { "a cancelled import", new TaskCanceledException() },
        { "a lost connection of the browser", new JSDisconnectedException("The circuit has disconnected.") },
    };

    [Theory]
    [MemberData(nameof(EndOfThePageRows))]
    public async Task DownloadAsync_EndOfThePage_GivesOperationCancelledAndDisposesTheContent(string row, Exception exception)
    {
        // Arrange
        var js = Substitute.For<IJSRuntime>();
        js.InvokeAsync<IJSObjectReference>(Arg.Any<string>(), Arg.Any<CancellationToken>(), Arg.Any<object?[]?>()).ThrowsAsyncForAnyArgs(exception);
        var content = new MemoryStream(Convert.FromHexString(_fileHex));

        // Act
        var error = await AdminDownloads.DownloadAsync(js, "terms.pdf", content, Ct);

        // Assert
        Assert.Equal((row, FailureTypes.OperationCancelled, false), (row, error?.Type, content.CanRead));
    }
}
