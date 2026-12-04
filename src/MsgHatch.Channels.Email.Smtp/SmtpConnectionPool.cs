using System.Collections.Concurrent;
using MailKit.Net.Smtp;
using MsgHatch.Domain.Failures;

namespace MsgHatch.Channels.Email.Smtp;

/// <summary>
/// The open connections of one <see cref="SmtpEmailClient"/> (D406). At most <paramref name="maxConnections"/> calls use a
/// connection at the same time. A call takes the idle connection that a call gave back last, or opens a new one. A
/// connection with no use for <paramref name="idleTimeout"/> closes with QUIT at the take. A connection that MailKit
/// disconnected does not go back.
/// </summary>
/// <param name="maxConnections">The most calls that use a connection at the same time.</param>
/// <param name="idleTimeout">The time with no use after which a connection closes.</param>
/// <param name="timeProvider">The clock of the idle time.</param>
internal sealed class SmtpConnectionPool(int maxConnections, TimeSpan idleTimeout, TimeProvider timeProvider) : IDisposable, IAsyncDisposable
{
    private readonly SemaphoreSlim _slots = new(maxConnections, maxConnections);
    private readonly ConcurrentStack<(SmtpClient Connection, long GivenBackAt)> _idle = new();
    private int _disposed;

    public async Task<ErrorOr<TResult>> UseAsync<TResult>(
        Func<CancellationToken, Task<ErrorOr<SmtpClient>>> open, Func<SmtpClient, CancellationToken, Task<TResult>> use, CancellationToken ct)
    {
        await _slots.WaitAsync(ct);
        try
        {
            var connection = await TakeIdleAsync();
            if (connection is null)
            {
                var opened = await open(ct);
                if (opened.IsError)
                {
                    return opened.Error!;
                }

                connection = opened.Value;
            }

            try
            {
                return await use(connection, ct);
            }
            finally
            {
                await GiveBackAsync(connection);
            }
        }
        finally
        {
            _slots.Release();
        }
    }

    /// <summary>Closes each idle connection with no QUIT. A connection that a call uses closes with QUIT when the call gives it back.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            while (_idle.TryPop(out var idle))
            {
                idle.Connection.Dispose();
            }
        }
    }

    /// <summary>Closes each idle connection with QUIT. A connection that a call uses closes with QUIT when the call gives it back.</summary>
    /// <returns>A task that completes when each idle connection is closed.</returns>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            await CloseIdleAsync();
        }
    }

    private async Task<SmtpClient?> TakeIdleAsync()
    {
        while (_idle.TryPop(out var idle))
        {
            if (timeProvider.GetElapsedTime(idle.GivenBackAt) < idleTimeout)
            {
                return idle.Connection;
            }

            await CloseAsync(idle.Connection);
        }

        return null;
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
        while (_idle.TryPop(out var idle))
        {
            await CloseAsync(idle.Connection);
        }
    }

    private static async Task CloseAsync(SmtpClient connection)
    {
        using (connection)
        {
            await QuitAndIgnoreAFailureAsync(connection);
        }
    }

    private static async Task QuitAndIgnoreAFailureAsync(SmtpClient connection)
    {
        try
        {
            await connection.DisconnectAsync(quit: true, CancellationToken.None);
        }
        catch (Exception exception) when (exception is IOException or TimeoutException or MailKit.ProtocolException or MailKit.CommandException)
        {
        }
    }
}
