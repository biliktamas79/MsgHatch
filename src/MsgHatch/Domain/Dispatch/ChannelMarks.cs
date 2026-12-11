using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Outbox;
using MsgHatch.Domain.Time;

namespace MsgHatch.Domain.Dispatch;

/// <summary>
/// The stored state change after a check of the provider of a channel (D283, D437), for <c>CheckChannelAsync</c> and for the
/// provider check of a channel check: a check with no error ends a down state for errors, and wakes the outbox loop of the
/// channel when the store added the up row. A failed check marks an up channel down with the reason
/// <see cref="ChannelDownReason.Errors"/>.
/// </summary>
internal sealed class ChannelMarks(
    IOutboxDispatchStore outbox, IDispatchSignal signal, IOptionsMonitor<ChannelDownOptions> downOptions, TimeProvider time, ILogger logger)
{
    /// <summary>Marks the channel up or down from the result of a check, and gives true when the store changed the state.</summary>
    public ValueTask<FailureOr<bool>> MarkAsync(ChannelId channel, Failure? health, CancellationToken ct) =>
        health is null ? MarkUpAsync(channel, ct) : MarkDownAsync(channel, health, ct);

    private async ValueTask<FailureOr<bool>> MarkUpAsync(ChannelId channel, CancellationToken ct)
    {
        var up = await outbox.SetChannelUpAsync(channel, ChannelDownReason.Errors, time.GetUtcNowDateTime(), ct);
        if (up is { IsSuccess: true, Value: true } && await signal.NotifySafelyAsync(DispatchTopic.ForChannel(channel), ct) is { } error)
        {
            logger.ChannelUpNotifyFailed(channel.Name, error.Type.Code, error.Type.Name, error.Message, error.Exception);
        }

        return up;
    }

    private ValueTask<FailureOr<bool>> MarkDownAsync(ChannelId channel, Failure health, CancellationToken ct)
    {
        var nowUtc = time.GetUtcNowDateTime();
        var down = new ChannelDown
        {
            Channel = channel,
            Reason = ChannelDownReason.Errors,
            SinceUtc = nowUtc,
            NextCheckAtUtc = nowUtc + downOptions.Get(channel.Name).CheckInterval,
            ErrorCode = health.Type.Code,
            ErrorName = health.Type.Name,
            Note = null,
        };
        return outbox.SetChannelDownAsync(down, ct);
    }
}
