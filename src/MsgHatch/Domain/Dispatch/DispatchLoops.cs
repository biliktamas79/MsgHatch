using System.Collections.Immutable;
using MsgHatch.Domain.Failures;

namespace MsgHatch.Domain.Dispatch;

/// <summary>
/// Each dispatch loop that the inbox processor and the outbox dispatcher of the process created (D436), for the health
/// checks. One instance in the service collection of <c>AddMsgHatch</c>.
/// </summary>
internal sealed class DispatchLoops
{
    private ImmutableArray<IDispatchLoopState> _loops = [];

    public ImmutableArray<IDispatchLoopState> All => _loops;

    public void Add(IDispatchLoopState loop) =>
        ImmutableInterlocked.Update(ref _loops, static (loops, loop) => loops.Add(loop), loop);
}

/// <summary>The state of one dispatch loop that the health checks read in memory (D436).</summary>
internal interface IDispatchLoopState
{
    DispatchTopic Topic { get; }

    /// <summary>True from the start of <c>RunAsync</c> to its end.</summary>
    bool IsRunning { get; }

    LastClaim LastClaim { get; }
}

/// <summary>The last claim of a dispatch loop (D434, D436).</summary>
/// <param name="AtUtc">The time of the last claim, or null before the first claim.</param>
/// <param name="Failure">The error type of the last claim, <see cref="FailureTypes.Exception"/> for an exception of a round, or null after a claim with no error.</param>
/// <param name="Down">The down state of the channel that the outbox loop of a channel keeps from its last claim, or null.</param>
internal readonly record struct LastClaim(DateTime? AtUtc, FailureType? Failure, ChannelDown? Down);
