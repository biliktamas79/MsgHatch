using System.Net.WebSockets;
using System.Threading.Channels;
using ExampleApp.Traffic;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.AspNetCore.TestHost;
using MsgHatch.Domain.Tests.Unit.TestTypes;

namespace ExampleApp.Tests.Unit.TestTypes;

/// <summary>
/// A SignalR client of the traffic hub on the test server, with the token in the header <c>Authorization</c>, as the .NET
/// client of <c>AdminUiExample</c> sends it. It keeps each window that it gets.
/// </summary>
public sealed class TrafficHubClient : IAsyncDisposable
{
    private readonly Channel<TrafficStats> _windows = Channel.CreateUnbounded<TrafficStats>();

    private TrafficHubClient(HubConnection connection)
    {
        Connection = connection;
        connection.On<TrafficStats>(TrafficNames.StatsMethod, stats => _windows.Writer.TryWrite(stats));
    }

    public HubConnection Connection { get; }

    public static async Task<TrafficHubClient> ConnectAsync(ExampleWebApp example, string token, CancellationToken ct)
    {
        var server = example.App.GetTestServer();
        var connection = new HubConnectionBuilder()
            .WithUrl(new Uri(server.BaseAddress, TrafficNames.HubRoute), options =>
            {
                options.Transports = HttpTransportType.WebSockets;
                options.SkipNegotiation = true;
                options.WebSocketFactory = (context, cancel) =>
                {
                    var client = server.CreateWebSocketClient();
                    client.ConfigureRequest = request => request.Headers.Authorization = $"Bearer {token}";
                    return new ValueTask<WebSocket>(client.ConnectAsync(context.Uri, cancel));
                };
            })
            .Build();
        var client = new TrafficHubClient(connection);
        await connection.StartAsync(ct);
        return client;
    }

    public Task<string?> WatchAsync(string? tenant, string? company, CancellationToken ct) =>
        Connection.InvokeAsync<string?>(TrafficNames.WatchMethod, tenant, company, ct);

    public Task<IReadOnlyList<TrafficScope>> GetScopesAsync(CancellationToken ct) =>
        Connection.InvokeAsync<IReadOnlyList<TrafficScope>>(TrafficNames.GetScopesMethod, ct);

    /// <summary>Waits for the first window that matches, at most for the hang guard of the tests.</summary>
    public async Task<TrafficStats> WaitForWindowAsync(Func<TrafficStats, bool> matches, CancellationToken ct)
    {
        using var hang = new CancellationTokenSource(TestHost.HangGuard, TimeProvider.System);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, hang.Token);
        await foreach (var window in _windows.Reader.ReadAllAsync(linked.Token))
        {
            if (matches(window))
            {
                return window;
            }
        }

        throw new InvalidOperationException("The hub closed the stream of windows.");
    }

    public ValueTask DisposeAsync() => Connection.DisposeAsync();
}
