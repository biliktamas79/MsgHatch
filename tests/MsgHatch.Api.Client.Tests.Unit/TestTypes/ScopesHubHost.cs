using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Domain.Traffic;

namespace MsgHatch.Api.Client.Tests.Unit.TestTypes;

/// <summary>
/// A test server with a hub at the path of the traffic hub, whose method <c>GetScopes</c> gives a fixed answer, also one
/// that the contract does not allow: the JSON null, or a list with a null item (H-17).
/// </summary>
public sealed class ScopesHubHost : IAsyncDisposable
{
    private readonly WebApplication _app;

    private ScopesHubHost(WebApplication app) => _app = app;

    public static async Task<ScopesHubHost> StartAsync(TrafficScope?[]? scopes, CancellationToken ct)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddSignalR();
        builder.Services.AddSingleton(new ScopesAnswer(scopes));
        var app = builder.Build();
        app.MapHub<ScopesHub>("/hubs/traffic");
        await app.StartAsync(ct);
        return new ScopesHubHost(app);
    }

    public HttpMessageHandler CreateHandler() => _app.GetTestServer().CreateHandler();

    public ValueTask DisposeAsync() => _app.DisposeAsync();

    public sealed record ScopesAnswer(TrafficScope?[]? Scopes);

    public sealed class ScopesHub(ScopesAnswer answer) : Hub
    {
        public TrafficScope?[]? GetScopes() => answer.Scopes;
    }
}
