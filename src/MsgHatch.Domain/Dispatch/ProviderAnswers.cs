using System.Collections.Concurrent;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Domain.Dispatch;

/// <summary>
/// The time of the last answer of the provider of each channel in this process (D437): each end of a call of the transport
/// of the channel. One instance in the service collection of <c>AddMsgHatch</c>. The channel checks read it, so an idle
/// channel gets a provider check.
/// </summary>
internal sealed class ProviderAnswers(TimeProvider time)
{
    private readonly ConcurrentDictionary<ChannelId, ProviderAnswer> _answers = new();

    /// <summary>The answer of one channel. A caller keeps it, so a write allocates nothing.</summary>
    public ProviderAnswer Of(ChannelId channel) => _answers.GetOrAdd(channel, static (_, time) => new ProviderAnswer(time), time);
}

/// <summary>The time of the last answer of the provider of one channel, as a timestamp of <see cref="TimeProvider"/>.</summary>
internal sealed class ProviderAnswer(TimeProvider time)
{
    private const long _never = long.MinValue;

    private long _timestamp = _never;

    public void Record() => Volatile.Write(ref _timestamp, time.GetTimestamp());

    /// <summary>True when the provider gave no answer in this process, or its last answer is older than <paramref name="age"/>.</summary>
    public bool IsOlderThan(TimeSpan age) => Volatile.Read(ref _timestamp) is var timestamp && (timestamp == _never || time.GetElapsedTime(timestamp) >= age);
}
