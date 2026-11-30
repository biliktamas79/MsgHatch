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
/// client of <c>AdminUiExample</c> sends it. It keeps each closed second that it gets.
/// </summary>
public sealed class TrafficHubClient : IAsyncDisposable
{
    private readonly Channel<TrafficSecond> _seconds = Channel.CreateUnbounded<TrafficSecond>();

    private TrafficHubClient(HubConnection connection)
    {
        Connection = connection;
        connection.On<TrafficSecond>(TrafficNames.SecondMethod, second => _seconds.Writer.TryWrite(second));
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

    public Task<TrafficWatch> WatchAsync(string? tenant, string? company, CancellationToken ct) =>
        Connection.InvokeAsync<TrafficWatch>(TrafficNames.WatchMethod, tenant, company, ct);

    public Task<IReadOnlyList<TrafficScope>> GetScopesAsync(CancellationToken ct) =>
        Connection.InvokeAsync<IReadOnlyList<TrafficScope>>(TrafficNames.GetScopesMethod, ct);

    public Task<TrafficSimulatorState> GetSimulatorAsync(CancellationToken ct) =>
        Connection.InvokeAsync<TrafficSimulatorState>(TrafficNames.GetSimulatorMethod, ct);

    public Task<string?> SetEventsPerSecondAsync(double eventsPerSecond, CancellationToken ct) =>
        Connection.InvokeAsync<string?>(TrafficNames.SetEventsPerSecondMethod, eventsPerSecond, ct);

    /// <summary>Waits for the first closed second that matches, at most for the hang guard of the tests.</summary>
    public async Task<TrafficSecond> WaitForSecondAsync(Func<TrafficSecond, bool> matches, CancellationToken ct)
    {
        using var hang = new CancellationTokenSource(TestHost.HangGuard, TimeProvider.System);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, hang.Token);
        await foreach (var second in _seconds.Reader.ReadAllAsync(linked.Token))
        {
            if (matches(second))
            {
                return second;
            }
        }

        throw new InvalidOperationException("The hub closed the stream of seconds.");
    }

    public ValueTask DisposeAsync() => Connection.DisposeAsync();
}
