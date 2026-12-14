namespace MsgHatch;

/// <summary>
/// The dispose of a wrapper between the container and an object of a host (D580, D597). The container disposes only the
/// object that a factory returns, so a wrapper gives each dispose to the object that it wraps, and an object of a host gets
/// the disposes that it gets with no wrapper. An inner object with no dispose gets nothing. <c>MsgHatch</c>,
/// <c>MsgHatch.Subscriptions</c>, <c>MsgHatch.Templates</c>, <c>MsgHatch.Channels.Email</c>, and
/// <c>MsgHatch.Channels.Broker</c> compile this file.
/// </summary>
/// <param name="inner">The wrapped object.</param>
internal abstract class DisposeForwarding(object inner) : IDisposable, IAsyncDisposable
{
    /// <summary>
    /// Disposes the inner object when it has <see cref="IDisposable"/>. An inner object with only
    /// <see cref="IAsyncDisposable"/> throws, as the container does for it with no wrapper.
    /// </summary>
    public void Dispose()
    {
        switch (inner)
        {
            case IDisposable disposable:
                disposable.Dispose();
                break;
            case IAsyncDisposable:
                throw new InvalidOperationException(
                    $"The type {inner.GetType().Name} implements only IAsyncDisposable, so the service provider must be disposed with DisposeAsync.");
        }
    }

    /// <summary>Disposes the inner object with <see cref="IAsyncDisposable"/>, or else with <see cref="IDisposable"/>.</summary>
    /// <returns>A task that completes when the inner object is disposed.</returns>
    public ValueTask DisposeAsync()
    {
        switch (inner)
        {
            case IAsyncDisposable asyncDisposable:
                return asyncDisposable.DisposeAsync();
            case IDisposable disposable:
                disposable.Dispose();
                break;
        }

        return ValueTask.CompletedTask;
    }
}
