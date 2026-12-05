using System.Globalization;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Outbox;
using MsgHatch.Domain.Time;

namespace MsgHatch.Domain.Health;

/// <summary>
/// The check of one channel (D430, D431, D434): the stored state of the channel, up, down for errors, or paused. A claim
/// of the outbox loop of the channel in this process that is newer than <c>TrafficWindow</c> gives the down state of that
/// claim with no store call. Else the check gives the state of <see cref="KeptRefresh{T}"/>, which reads the down channels
/// of the store. A store error keeps the last state, and does not change its status (D431). The result holds no note of a
/// pause (D433).
/// </summary>
internal sealed class ChannelHealthCheck(
    ChannelId channel, IOutboxDispatchStore store, DispatchLoops loops, ChannelCheckOptions options, TimeProvider time) : IHealthCheck
{
    private readonly DispatchTopic _topic = DispatchTopic.ForChannel(channel);

    private readonly KeptRefresh<ChannelDown?> _state = new(
        ct => ReadStateAsync(store, channel, ct), options.CacheDuration, waitForEachRefresh: false, time);

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        if (RecentClaim() is { } claim)
        {
            return StateResult(claim.Down).ToResult();
        }

        var kept = await _state.GetAsync().WaitAsync(cancellationToken);
        if (kept.ReadAtUtc is not { } readAtUtc)
        {
            return HealthCheckResult.Degraded(
                $"The state of the channel {channel.Name} is unknown. The outbox store failed with {kept.StoreError!.Name}.",
                data: new Dictionary<string, object> { ["state"] = "Unknown", ["storeError"] = kept.StoreError.Name });
        }

        var result = StateResult(kept.Value);
        return (kept.StoreError is { } storeError ? result.WithStoreError(storeError, readAtUtc) : result).ToResult();
    }

    private static async ValueTask<ErrorOr<ChannelDown?>> ReadStateAsync(IOutboxDispatchStore store, ChannelId channel, CancellationToken ct)
    {
        var downChannels = await store.GetDownChannelsAsync(ct);
        return downChannels.IsError ? downChannels.Error : ErrorOr<ChannelDown?>.ForValue(downChannels.Value.FirstOrDefault(down => down.Channel == channel));
    }

    /// <summary>The last claim of the outbox loop of the channel, when it had no error and is newer than <c>TrafficWindow</c>.</summary>
    private LastClaim? RecentClaim()
    {
        var nowUtc = time.GetUtcNowDateTime();
        foreach (var loop in loops.All)
        {
            if (loop.Topic == _topic && loop.LastClaim is { Error: null, AtUtc: { } atUtc } claim && nowUtc - atUtc < options.TrafficWindow)
            {
                return claim;
            }
        }

        return null;
    }

    private StateResultParts StateResult(ChannelDown? down) => down switch
    {
        null => new(HealthStatus.Healthy, $"The channel {channel.Name} is up.", new() { ["state"] = "Up" }),
        { Reason: ChannelDownReason.Operator } => new(
            HealthStatus.Degraded, $"The channel {channel.Name} is paused since {Iso(down.SinceUtc)}.",
            new() { ["state"] = "Operator", ["sinceUtc"] = Iso(down.SinceUtc) }),
        _ => ErrorsResult(down),
    };

    private StateResultParts ErrorsResult(ChannelDown down)
    {
        var data = new Dictionary<string, object> { ["state"] = "Errors", ["sinceUtc"] = Iso(down.SinceUtc) };
        var error = "";
        if (down.ErrorName is { } errorName)
        {
            data["error"] = errorName;
            error = $" ({errorName})";
        }

        return new(options.DownStatus, $"The channel {channel.Name} is down for errors{error} since {Iso(down.SinceUtc)}.", data);
    }

    private static string Iso(DateTime utc) => utc.ToString("O", CultureInfo.InvariantCulture);

    private sealed record StateResultParts(HealthStatus Status, string Description, Dictionary<string, object> Data)
    {
        public StateResultParts WithStoreError(ErrorType storeError, DateTime readAtUtc)
        {
            Data["storeError"] = storeError.Name;
            Data["stateReadUtc"] = Iso(readAtUtc);
            return this with { Description = $"{Description} The outbox store failed with {storeError.Name}, so this state is from {Iso(readAtUtc)}." };
        }

        public HealthCheckResult ToResult() => new(Status, Description, data: Data);
    }
}
