using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;

namespace MsgHatch.Tests.Shared;

/// <summary>
/// A TCP forwarder on the loopback address between the clients of a test and a server, so that a test can drop the
/// connections of the clients as a lost network does, or stop the traffic as a silent network does. It counts the
/// connections, and the bytes that the clients send. The integration tests of the dispatch signals link this file.
/// </summary>
internal sealed class TcpForwarder : IDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly ConcurrentDictionary<TcpClient, byte> _sockets = new();
    private readonly TaskCompletionSource _disposed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly string _host;
    private readonly int _port;
    private int _connections;
    private long _bytesFromTheClients;
    private volatile bool _paused;

    public TcpForwarder(string host, int port)
    {
        (_host, _port) = (host, port);
        _listener.Start();
        _ = ForwardEachConnectionAsync();
    }

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    public int Connections => Volatile.Read(ref _connections);

    public long BytesFromTheClients => Interlocked.Read(ref _bytesFromTheClients);

    public void DropConnections()
    {
        foreach (var socket in _sockets.Keys)
        {
            socket.Dispose();
        }
    }

    /// <summary>
    /// Stops the traffic in both directions and keeps each socket open, as a network that drops each packet does. A new
    /// connection gets no connection to the server.
    /// </summary>
    public void Pause() => _paused = true;

    public void Dispose()
    {
        _listener.Dispose();
        _disposed.TrySetResult();
        DropConnections();
    }

    private async Task ForwardEachConnectionAsync()
    {
        try
        {
            while (true)
            {
                var client = await _listener.AcceptTcpClientAsync();
                Interlocked.Increment(ref _connections);
                _ = ForwardAsync(client);
            }
        }
        catch (Exception exception) when (exception is SocketException or ObjectDisposedException)
        {
        }
    }

    private async Task ForwardAsync(TcpClient client)
    {
        var server = new TcpClient();
        _sockets[client] = 0;
        _sockets[server] = 0;
        try
        {
            await WhilePausedAsync();
            await server.ConnectAsync(_host, _port);
            await Task.WhenAny(
                CopyAsync(client.GetStream(), server.GetStream(), count => Interlocked.Add(ref _bytesFromTheClients, count)),
                CopyAsync(server.GetStream(), client.GetStream(), static _ => { }));
        }
        catch (Exception exception) when (exception is IOException or SocketException or ObjectDisposedException)
        {
        }
        finally
        {
            _sockets.TryRemove(client, out _);
            _sockets.TryRemove(server, out _);
            client.Dispose();
            server.Dispose();
        }
    }

    private async Task CopyAsync(NetworkStream from, NetworkStream to, Action<int> counted)
    {
        var buffer = new byte[8192];
        int count;
        while ((count = await from.ReadAsync(buffer)) > 0)
        {
            counted(count);
            await WhilePausedAsync();
            await to.WriteAsync(buffer.AsMemory(0, count));
        }
    }

    private Task WhilePausedAsync() => _paused ? _disposed.Task : Task.CompletedTask;
}
