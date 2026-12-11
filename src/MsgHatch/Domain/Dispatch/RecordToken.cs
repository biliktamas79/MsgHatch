namespace MsgHatch.Domain.Dispatch;

/// <summary>
/// The token of the record of a finished send or pipeline of one loop run (D383). The stop token does not cancel it at
/// once: <see cref="GraceTime"/> after the stop, it cancels, so a store that does not answer cannot hold the stop of the
/// host. The time limit starts only when the stop token cancels, so a record allocates no timer.
/// </summary>
internal sealed class RecordToken : IDisposable
{
    /// <summary>The time from the stop to the cancel of the token. The default shutdown time of a .NET host is 30 seconds.</summary>
    public static readonly TimeSpan GraceTime = TimeSpan.FromSeconds(5);

    private readonly CancellationTokenSource _source = new();
    private readonly TimeProvider _time;
    private readonly CancellationTokenRegistration _stopped;
    private CancellationTokenSource? _graceTime;
    private CancellationTokenRegistration _graceTimeEnded;

    /// <summary>Makes the token of one loop run.</summary>
    /// <param name="time">The clock of the time limit.</param>
    /// <param name="stop">The stop token of the run.</param>
    public RecordToken(TimeProvider time, CancellationToken stop)
    {
        _time = time;
        _stopped = stop.UnsafeRegister(static state => ((RecordToken)state!).StartGraceTime(), this);
    }

    public CancellationToken Token => _source.Token;

    /// <summary>
    /// Ends the time limit. The order matters: a disposed registration waits for its running callback, so no callback
    /// cancels a disposed source.
    /// </summary>
    public void Dispose()
    {
        _stopped.Dispose();
        _graceTimeEnded.Dispose();
        _graceTime?.Dispose();
        _source.Dispose();
    }

    private void StartGraceTime()
    {
        _graceTime = new CancellationTokenSource(GraceTime, _time);
        _graceTimeEnded = _graceTime.Token.UnsafeRegister(static state => ((CancellationTokenSource)state!).Cancel(), _source);
    }
}
