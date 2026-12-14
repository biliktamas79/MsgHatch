using System.Collections.Concurrent;
using MailKit.Net.Smtp;
using MsgHatch.Domain.Failures;

namespace MsgHatch.Channels.Email.Smtp;

/// <summary>
/// The open connections of one <see cref="SmtpEmailClient"/> (D406). At most <paramref name="maxConnections"/> calls use a
/// connection at the same time. A call takes the idle connection that a call gave back last, or opens a new one. A
/// connection with no use for <paramref name="idleTimeout"/> closes with QUIT in the background at the take, and the call
/// does not wait for it (D579). A connection that MailKit disconnected does not go back. When the server closed an idle
/// connection, the call uses a new connection one time.
/// The dispose waits at most 2 seconds for the replies to QUIT (D466), so a server that does not answer holds no other
/// dispose of the host.
/// </summary>
/// <param name="maxConnections">The most calls that use a connection at the same time.</param>
/// <param name="idleTimeout">The time with no use after which a connection closes.</param>
/// <param name="timeProvider">The clock of the idle time.</param>
internal sealed class SmtpConnectionPool(int maxConnections, TimeSpan idleTimeout, TimeProvider timeProvider) : IDisposable, IAsyncDisposable
{
    private static readonly TimeSpan _quitLimit = TimeSpan.FromSeconds(2);

    private readonly SemaphoreSlim _slots = new(maxConnections, maxConnections);
    private readonly ConcurrentStack<(SmtpClient Connection, long GivenBackAt)> _idle = new();
    private int _disposed;

    public async Task<FailureOr<TResult>> UseAsync<TResult>(
        Func<CancellationToken, Task<FailureOr<SmtpClient>>> open, Func<SmtpClient, CancellationToken, Task<TResult>> use, CancellationToken ct)
    {
        await _slots.WaitAsync(ct);
        try
        {
            if (TakeIdle() is { } idle)
            {
                try
                {
                    return await UseAndGiveBackAsync(idle, use, ct);
                }
                catch (Exception exception) when (ServerClosedTheConnection(exception))
                {
                }
            }

            var opened = await open(ct);
            if (opened.IsFailure)
            {
                return opened.Failure!;
            }

            return await UseAndGiveBackAsync(opened.Value, use, ct);
        }
        finally
        {
            _slots.Release();
        }
    }

    /// <summary>
    /// Closes each idle connection with QUIT, one after the other, and waits at most 2 seconds for all replies (D466). A
    /// connection that a call uses closes with QUIT when the call gives it back.
    /// </summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            using var limit = QuitLimit();
            while (_idle.TryPop(out var idle))
            {
                Close(idle.Connection, limit.Token);
            }
        }
    }

    /// <summary>
    /// Closes each idle connection with QUIT at the same time, and waits at most 2 seconds for the replies (D466). A
    /// connection that a call uses closes with QUIT when the call gives it back.
    /// </summary>
    /// <returns>A task that completes when each idle connection is closed.</returns>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            await CloseIdleAsync();
        }
    }

    /// <summary>
    /// A server that ends an idle connection resets it, closes it with no reply, or replies 421 and closes it. MailKit gives
    /// these three exceptions, and disconnects.
    /// </summary>
    private static bool ServerClosedTheConnection(Exception exception) =>
        exception is IOException or SmtpProtocolException or SmtpCommandException { StatusCode: SmtpStatusCode.ServiceNotAvailable };

    private async Task<TResult> UseAndGiveBackAsync<TResult>(SmtpClient connection, Func<SmtpClient, CancellationToken, Task<TResult>> use, CancellationToken ct)
    {
        try
        {
            return await use(connection, ct);
        }
        finally
        {
            await GiveBackAsync(connection);
        }
    }

    private SmtpClient? TakeIdle()
    {
        while (_idle.TryPop(out var idle))
        {
            if (timeProvider.GetElapsedTime(idle.GivenBackAt) < idleTimeout)
            {
                return idle.Connection;
            }

            _ = CloseInTheBackgroundAsync(idle.Connection);
        }

        return null;
    }

    /// <summary>
    /// Closes an expired idle connection with QUIT with its own limit of 2 seconds (D579), so the send that took it from the
    /// pool does not wait for the reply. It catches each exception, and disposes the limit and the connection.
    /// </summary>
    private async Task CloseInTheBackgroundAsync(SmtpClient connection)
    {
        using var limit = QuitLimit();
        try
        {
            await CloseAsync(connection, limit.Token);
        }
        catch (Exception)
        {
            connection.Dispose();
        }
    }

    private async Task GiveBackAsync(SmtpClient connection)
    {
        if (!connection.IsConnected)
        {
            connection.Dispose();
            return;
        }

        _idle.Push((connection, timeProvider.GetTimestamp()));
        if (Volatile.Read(ref _disposed) == 1)
        {
            await CloseIdleAsync();
        }
    }

    private async Task CloseIdleAsync()
    {
        using var limit = QuitLimit();
        List<Task> closes = [];
        while (_idle.TryPop(out var idle))
        {
            closes.Add(CloseAsync(idle.Connection, limit.Token));
        }

        await Task.WhenAll(closes);
    }

    private CancellationTokenSource QuitLimit() => new(_quitLimit, timeProvider);

    private static void Close(SmtpClient connection, CancellationToken limit)
    {
        using (connection)
        {
            try
            {
                connection.Disconnect(quit: true, limit);
            }
            catch (Exception exception) when (IsAFailedQuit(exception))
            {
            }
        }
    }

    private static async Task CloseAsync(SmtpClient connection, CancellationToken limit)
    {
        using (connection)
        {
            try
            {
                await connection.DisconnectAsync(quit: true, limit);
            }
            catch (Exception exception) when (IsAFailedQuit(exception))
            {
            }
        }
    }

    private static bool IsAFailedQuit(Exception exception) =>
        exception is IOException or TimeoutException or OperationCanceledException or MailKit.ProtocolException or MailKit.CommandException;
}
