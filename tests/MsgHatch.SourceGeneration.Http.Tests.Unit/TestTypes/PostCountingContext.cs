namespace MsgHatch.SourceGeneration.Http.Tests.Unit.TestTypes;

/// <summary>
/// A synchronization context as a desktop app has one: it counts each continuation that an await posts to it, and runs the
/// continuation on the thread pool with itself as the current context.
/// </summary>
public sealed class PostCountingContext : SynchronizationContext
{
    private int _posts;

    public int Posts => Volatile.Read(ref _posts);

    /// <summary>Starts a call with this context as the current context of the caller, and gives the task of the call.</summary>
    public Task<T> Start<T>(Func<Task<T>> call)
    {
        var previous = Current;
        SetSynchronizationContext(this);
        try
        {
            return call();
        }
        finally
        {
            SetSynchronizationContext(previous);
        }
    }

    public override void Post(SendOrPostCallback d, object? state)
    {
        Interlocked.Increment(ref _posts);
        ThreadPool.QueueUserWorkItem(_ => RunInThisContext(d, state));
    }

    private void RunInThisContext(SendOrPostCallback d, object? state)
    {
        SetSynchronizationContext(this);
        try
        {
            d(state);
        }
        finally
        {
            SetSynchronizationContext(null);
        }
    }
}
