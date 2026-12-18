using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;

namespace MsgHatch.Channels.Email.Tests.Unit.TestTypes;

/// <summary>How a test ends a service provider.</summary>
public enum ProviderDisposal
{
    /// <summary><c>DisposeAsync</c> of the provider.</summary>
    Async,

    /// <summary><c>Dispose</c> of the provider.</summary>
    Sync,
}

/// <summary>The dispose calls that a client got.</summary>
public sealed class DisposeCount
{
    private int _sync;
    private int _async;

    public int Sync => Volatile.Read(ref _sync);

    public int Async => Volatile.Read(ref _async);

    public void CountSync() => Interlocked.Increment(ref _sync);

    public void CountAsync() => Interlocked.Increment(ref _async);
}

/// <summary>An email client with both dispose interfaces, which counts each call.</summary>
public sealed class DisposableEmailClient(DisposeCount count) : IEmailClient, IDisposable, IAsyncDisposable
{
    public ValueTask<FailureOr<PublishReceipt>> SendAsync(Guid messageId, EmailMessage message, IReadOnlyList<EmailAttachmentContent> attachments, CancellationToken ct) =>
        ValueTask.FromResult<FailureOr<PublishReceipt>>(new PublishReceipt("disposable-1"));

    public ValueTask<Failure?> CheckHealthAsync(CancellationToken ct) => ValueTask.FromResult<Failure?>(null);

    public void Dispose() => count.CountSync();

    public ValueTask DisposeAsync()
    {
        count.CountAsync();
        return ValueTask.CompletedTask;
    }
}

/// <summary>An email client with only <see cref="IAsyncDisposable"/>.</summary>
public sealed class AsyncOnlyEmailClient(DisposeCount count) : IEmailClient, IAsyncDisposable
{
    public ValueTask<FailureOr<PublishReceipt>> SendAsync(Guid messageId, EmailMessage message, IReadOnlyList<EmailAttachmentContent> attachments, CancellationToken ct) =>
        ValueTask.FromResult<FailureOr<PublishReceipt>>(new PublishReceipt("async-only-1"));

    public ValueTask<Failure?> CheckHealthAsync(CancellationToken ct) => ValueTask.FromResult<Failure?>(null);

    public ValueTask DisposeAsync()
    {
        count.CountAsync();
        return ValueTask.CompletedTask;
    }
}
