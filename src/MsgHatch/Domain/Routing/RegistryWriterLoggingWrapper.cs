using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Domain.Routing;

/// <summary>
/// The logging wrapper of the registry writer (section 4.15). It logs each change at the Information level with the
/// name of the entry and its revision (section 4.20), and never a display name or a description.
/// </summary>
internal sealed class RegistryWriterLoggingWrapper(
    IRegistryWriter inner, ILogger<RegistryWriterLoggingWrapper> logger, TimeProvider time) : DisposeForwarding(inner), IRegistryWriter
{
    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<RegistryEntries>> GetEntriesAsync(CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.GetEntriesAsync(ct);
        var elapsedMs = time.GetElapsedTime(started).TotalMilliseconds;
        if (result.IsFailure)
        {
            var level = FailureLogLevels.For(result.Failure);
            logger.WriterReadFailed(level, elapsedMs, result.Failure.Type.Code, result.Failure.Type.Name, result.Failure.Message);
        }
        else
        {
            logger.WriterReadSucceeded(result.Value.Channels.Count, result.Value.MessageTypes.Count, elapsedMs);
        }

        return result;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<ChannelEntry>> SaveChannelAsync(ChannelEntry entry, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.SaveChannelAsync(entry, ct);
        LogChange(nameof(SaveChannelAsync), entry.Channel.Name, result.IsFailure ? entry.Revision : result.Value.Revision, result.Failure, started);
        return result;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<MessageTypeEntry>> SaveMessageTypeAsync(MessageTypeEntry entry, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.SaveMessageTypeAsync(entry, ct);
        LogChange(nameof(SaveMessageTypeAsync), entry.Type.Name, result.IsFailure ? entry.Revision : result.Value.Revision, result.Failure, started);
        return result;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<Failure?> ResetChannelAsync(ChannelId channel, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var error = await inner.ResetChannelAsync(channel, ct);
        LogChange(nameof(ResetChannelAsync), channel.Name, revision: null, error, started);
        return error;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<Failure?> ResetMessageTypeAsync(MessageType type, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var error = await inner.ResetMessageTypeAsync(type, ct);
        LogChange(nameof(ResetMessageTypeAsync), type.Name, revision: null, error, started);
        return error;
    }

    private void LogChange(string operation, string entry, int? revision, Failure? error, long started)
    {
        var elapsedMs = time.GetElapsedTime(started).TotalMilliseconds;
        if (error is null)
        {
            logger.WriterChangeSucceeded(operation, entry, revision, elapsedMs);
        }
        else
        {
            var level = FailureLogLevels.For(error);
            logger.WriterChangeFailed(level, operation, entry, revision, elapsedMs, error.Type.Code, error.Type.Name, error.Message);
        }
    }
}
