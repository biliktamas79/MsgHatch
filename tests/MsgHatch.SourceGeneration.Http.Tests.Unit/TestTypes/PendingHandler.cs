namespace MsgHatch.SourceGeneration.Http.Tests.Unit.TestTypes;

/// <summary>A primary HTTP handler that gives a response that the test completes later, so each await of the client suspends.</summary>
/// <param name="response">The response that the test completes.</param>
public sealed class PendingHandler(Task<HttpResponseMessage> response) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => response;
}
