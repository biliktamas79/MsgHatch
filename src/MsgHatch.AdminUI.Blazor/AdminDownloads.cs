using Microsoft.JSInterop;
using MsgHatch.Domain.Failures;

namespace MsgHatch.AdminUI.Blazor;

/// <summary>
/// Gives a file of a page to the browser as a download (D617). A page reads the bytes through the API on the server, and
/// streams them to the browser through the connection of the page, so no address with the token of the API reaches the
/// browser. The module <see cref="ModulePath"/> makes a blob of the stream, and clicks a link with the download name.
/// </summary>
public static class AdminDownloads
{
    /// <summary>The path of the JavaScript module of the download.</summary>
    public const string ModulePath = "./_content/MsgHatch.AdminUI.Blazor/adminDownload.js";

    /// <summary>Streams a file to the browser, which saves it with a name. The method disposes the content.</summary>
    /// <param name="js">The JavaScript runtime of the page.</param>
    /// <param name="fileName">The name of the saved file.</param>
    /// <param name="content">The bytes of the file.</param>
    /// <param name="ct">The cancellation token of the page.</param>
    /// <returns>Null, or the error of the browser.</returns>
    public static async Task<Failure?> DownloadAsync(IJSRuntime js, string fileName, Stream content, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(js);
        ArgumentNullException.ThrowIfNull(fileName);
        ArgumentNullException.ThrowIfNull(content);
        await using (content)
        {
            try
            {
                await using var module = await js.InvokeAsync<IJSObjectReference>("import", ct, ModulePath);
                await module.InvokeVoidAsync("download", ct, fileName, new DotNetStreamReference(content));
                return null;
            }
            catch (JSException exception)
            {
                return new Failure(FailureTypes.Exception, $"The browser did not save the file. {exception.Message}", exception);
            }
            catch (Exception exception) when (exception is OperationCanceledException or JSDisconnectedException)
            {
                return new Failure(FailureTypes.OperationCancelled);
            }
        }
    }
}
