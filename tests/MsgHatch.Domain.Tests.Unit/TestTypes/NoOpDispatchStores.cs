using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Inbox;
using MsgHatch.Domain.Management;
using MsgHatch.Domain.Outbox;

namespace MsgHatch.Domain.Tests.Unit.TestTypes;

/// <summary>
/// Dispatch stores that give a complete and a try the result <c>Error</c>, by default no error, and allocate nothing, so a
/// test can count the bytes of the traffic wrappers alone. A substitute records each call, and so allocates.
/// </summary>
public sealed class NoOpInboxDispatchStore : IInboxDispatchStore
{
    public Error? Error { get; set; }

    public ValueTask<ErrorOr<ClaimResult<ReceivedMessage>>> ClaimDueAsync(int maxCount, DateTime nowUtc, TimeSpan lease, CancellationToken ct) => default;

    public ValueTask<Error?> CompleteAsync(ReceivedMessage message, DateTime triedAtUtc, CancellationToken ct) => new(Error);

    public ValueTask<Error?> FailAsync(ReceivedMessage message, string error, DateTime triedAtUtc, DateTime? nextTryAtUtc, CancellationToken ct) => default;

    public ValueTask<ErrorOr<int>> ReleaseAsync(IReadOnlyList<ReceivedMessage> messages, DateTime nowUtc, CancellationToken ct) => default;

    public ValueTask<ErrorOr<int>> DeleteTestDataAsync(CancellationToken ct) => default;

    public ValueTask<ErrorOr<int>> PurgeAsync(DateTime finishedBeforeUtc, int maxCount, CancellationToken ct) => default;

    public ValueTask<Error?> CheckHealthAsync(CancellationToken ct) => default;
}

/// <inheritdoc cref="NoOpInboxDispatchStore"/>
public sealed class NoOpOutboxDispatchStore : IOutboxDispatchStore
{
    public Error? Error { get; set; }

    public ValueTask<ErrorOr<ClaimResult<OutgoingMessage>>> ClaimDueAsync(ChannelId channel, int maxCount, DateTime nowUtc, TimeSpan lease, CancellationToken ct) => default;

    public ValueTask<Error?> RecordTryAsync(OutgoingMessage message, PublishTry publishTry, DateTime? nextTryAtUtc, CancellationToken ct) => new(Error);

    public ValueTask<ErrorOr<int>> ReleaseAsync(IReadOnlyList<OutgoingMessage> messages, DateTime nowUtc, CancellationToken ct) => default;

    public ValueTask<ErrorOr<int>> DeleteTestDataAsync(CancellationToken ct) => default;

    public ValueTask<ErrorOr<IReadOnlyList<MessageCount>>> CountAsync(TrafficQuery query, CancellationToken ct) => default;

    public ValueTask<ErrorOr<int>> PurgeAsync(DateTime finishedBeforeUtc, int maxCount, CancellationToken ct) => default;

    public ValueTask<ErrorOr<IReadOnlyList<ChannelDown>>> GetDownChannelsAsync(CancellationToken ct) => default;

    public ValueTask<ErrorOr<bool>> SetChannelDownAsync(ChannelDown down, CancellationToken ct) => default;

    public ValueTask<ErrorOr<bool>> SetChannelUpAsync(ChannelId channel, ChannelDownReason? reason, DateTime upAtUtc, CancellationToken ct) => default;

    public ValueTask<ErrorOr<IReadOnlyList<ChannelState>>> GetChannelStatesAsync(DateTime fromUtc, CancellationToken ct) => default;

    public ValueTask<ErrorOr<bool>> TryStartChannelCheckAsync(ChannelId channel, DateTime nowUtc, DateTime nextCheckAtUtc, CancellationToken ct) => default;

    public ValueTask<Error?> CheckHealthAsync(CancellationToken ct) => default;
}
