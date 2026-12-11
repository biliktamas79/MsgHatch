using System.Net.WebSockets;
using ExampleApp.Traffic;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.AspNetCore.TestHost;
using MsgHatch.Api.Contracts;
using MsgHatch.Tests.Unit.TestTypes;
using MsgHatch.Domain.Traffic;

namespace ExampleApp.Tests.Unit.TestTypes;

/// <summary>
/// A SignalR client of the traffic hub or of the hub of the simulator on the test server, with the token in the header
/// <c>Authorization</c>, as the .NET client of <c>AdminUiExample</c> sends it.
/// </summary>
public sealed class TrafficHubClient : IAsyncDisposable
{
    /// <summary>The route of the traffic hub of the library, which <c>ExampleApp</c> maps with its default.</summary>
    public const string TrafficHubRoute = "/hubs/traffic";

    private TrafficHubClient(HubConnection connection)
    {
        Connection = connection;
    }

    public HubConnection Connection { get; }

    public static async Task<TrafficHubClient> ConnectAsync(ExampleWebApp example, string token, CancellationToken ct, string route = TrafficHubRoute)
    {
        var server = example.App.GetTestServer();
        var connection = new HubConnectionBuilder()
            .WithUrl(new Uri(server.BaseAddress, route), options =>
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

    /// <summary>
    /// Watches a scope, and gives the first second that matches, mapped from the body record of the hub (D550), or the error
    /// type of the hub, at most for the hang guard of the tests.
    /// </summary>
    public async Task<(TrafficSecond? Second, string? FailureType)> FirstSecondAsync(
        string? tenant, string? company, Func<TrafficSecond, bool> matches, CancellationToken ct)
    {
        using var hang = new CancellationTokenSource(TestHost.HangGuard, TimeProvider.System);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, hang.Token);
        try
        {
            await foreach (var body in Connection.StreamAsync<TrafficSecondResponse>("Watch", tenant, company, linked.Token))
            {
                var second = body.ToSecond().Value;
                if (matches(second))
                {
                    return (second, null);
                }
            }
        }
        catch (HubException exception)
        {
            return (null, exception.Message[(exception.Message.LastIndexOf("HubException: ", StringComparison.Ordinal) + "HubException: ".Length)..]);
        }

        throw new InvalidOperationException("The hub ended the stream with no second.");
    }

    /// <summary>Gives the scopes of the hub, mapped from its body records to the domain type (D550).</summary>
    public async Task<IReadOnlyList<TrafficScope>> GetScopesAsync(CancellationToken ct) =>
        [.. (await Connection.InvokeAsync<IReadOnlyList<TrafficScopeResponse>>("GetScopes", ct)).Select(static scope => scope.ToScope().Value)];

    /// <summary>
    /// Reads the scopes until they match, at most for the hang guard of the tests. Only the traffic adds a scope, and a
    /// closed second arrives about two seconds after its counts.
    /// </summary>
    public async Task<IReadOnlyList<TrafficScope>> ScopesWhenAsync(Func<IReadOnlyList<TrafficScope>, bool> matches, CancellationToken ct)
    {
        using var hang = new CancellationTokenSource(TestHost.HangGuard, TimeProvider.System);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, hang.Token);
        var scopes = await GetScopesAsync(linked.Token);
        while (!matches(scopes))
        {
            await Task.Delay(TimeSpan.FromMilliseconds(100), TimeProvider.System, linked.Token);
            scopes = await GetScopesAsync(linked.Token);
        }

        return scopes;
    }

    public Task<TrafficSimulatorState> GetSimulatorAsync(CancellationToken ct) =>
        Connection.InvokeAsync<TrafficSimulatorState>(TrafficSimulatorNames.GetSimulatorMethod, ct);

    public Task<string?> SetEventsPerSecondAsync(double eventsPerSecond, CancellationToken ct) =>
        Connection.InvokeAsync<string?>(TrafficSimulatorNames.SetEventsPerSecondMethod, eventsPerSecond, ct);

    public ValueTask DisposeAsync() => Connection.DisposeAsync();
}
