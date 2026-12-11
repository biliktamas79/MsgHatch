using System.Collections.Concurrent;
using System.Threading.Channels;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Outbox;
using NSubstitute;

namespace MsgHatch.Tests.Unit.TestTypes;

/// <summary>
/// Shared by the outbox dispatcher tests: an outbox dispatch store substitute whose claims give the queued results of
/// each channel, and then empty results. Each claim and each recorded try is observable, so that a test awaits the
/// call and never sleeps.
/// </summary>
public sealed class OutboxDispatchDoubles
{
    private readonly Channel<ClaimCall> _claims = Channel.CreateUnbounded<ClaimCall>();
    private readonly Channel<RecordCall> _records = Channel.CreateUnbounded<RecordCall>();
    private readonly Channel<ReleaseCall> _releases = Channel.CreateUnbounded<ReleaseCall>();
    private readonly ConcurrentDictionary<ChannelId, ConcurrentQueue<FailureOr<ClaimResult<OutgoingMessage>>>> _results = new();
    private readonly TaskCompletionSource _releaseStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Func<int, ValueTask<FailureOr<int>>> _releaseResult = static count => ValueTask.FromResult(FailureOr<int>.ForValue(count));

    public OutboxDispatchDoubles()
    {
        Store.ClaimDueAsync(default, default, default, default, default).ReturnsForAnyArgs(call =>
        {
            var claim = new ClaimCall(call.ArgAt<ChannelId>(0), call.ArgAt<int>(1), call.ArgAt<DateTime>(2), call.ArgAt<TimeSpan>(3));
            _claims.Writer.TryWrite(claim);
            return ValueTask.FromResult(NextResultOf(claim.Channel));
        });
        Store.RecordTryAsync(default!, default!, default, default).ReturnsForAnyArgs(call =>
        {
            _records.Writer.TryWrite(new RecordCall(call.ArgAt<OutgoingMessage>(0), call.ArgAt<PublishTry>(1), call.ArgAt<DateTime?>(2)));
            return ValueTask.FromResult<Failure?>(null);
        });
        Store.ReleaseAsync(default!, default, default).ReturnsForAnyArgs(call =>
        {
            var messages = call.ArgAt<IReadOnlyList<OutgoingMessage>?>(0) ?? [];
            _releases.Writer.TryWrite(new ReleaseCall([.. messages], call.ArgAt<DateTime>(1), call.ArgAt<CancellationToken>(2).IsCancellationRequested));
            _releaseStarted.TrySetResult();
            return _releaseResult(messages.Count);
        });
        Store.GetDownChannelsAsync(default).ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<IReadOnlyList<ChannelDown>>.ForValue([])));
        Store.SetChannelDownAsync(default!, default).ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<bool>.ForValue(true)));
        Store.SetChannelUpAsync(default, default, default, default).ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<bool>.ForValue(true)));
        Store.TryStartChannelCheckAsync(default, default, default, default).ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<bool>.ForValue(false)));
    }

    public WaitRecordingTimeProvider Time { get; } = new();

    public IOutboxDispatchStore Store { get; } = Substitute.For<IOutboxDispatchStore>();

    public DateTime Now => Time.UtcNow;

    public void ClaimsGive(ChannelId channel, params FailureOr<ClaimResult<OutgoingMessage>>[] results)
    {
        var queue = _results.GetOrAdd(channel, static _ => new ConcurrentQueue<FailureOr<ClaimResult<OutgoingMessage>>>());
        foreach (var result in results)
        {
            queue.Enqueue(result);
        }
    }

    public Task<ClaimCall> NextClaimAsync() => _claims.Reader.ReadAsync().AsTask().WaitAsync(TestHost.HangGuard, TimeProvider.System);

    public Task<RecordCall> NextRecordAsync() => _records.Reader.ReadAsync().AsTask().WaitAsync(TestHost.HangGuard, TimeProvider.System);

    public bool HasMoreClaims => _claims.Reader.TryPeek(out _);

    public bool HasMoreRecords => _records.Reader.TryPeek(out _);

    public Task<ReleaseCall> NextReleaseAsync() => _releases.Reader.ReadAsync().AsTask().WaitAsync(TestHost.HangGuard, TimeProvider.System);

    public bool HasMoreReleases => _releases.Reader.TryPeek(out _);

    /// <summary>Completes at the first call of <see cref="IOutboxDispatchStore.ReleaseAsync"/>.</summary>
    public Task ReleaseStarted => _releaseStarted.Task;

    /// <summary>Each release gives <paramref name="result"/> in place of the count of its messages.</summary>
    public void ReleaseGives(FailureOr<int> result) => _releaseResult = _ => ValueTask.FromResult(result);

    public void ReleaseThrows(Exception exception) => _releaseResult = _ => ValueTask.FromException<FailureOr<int>>(exception);

    public ServiceProvider Build(Action<OutboxOptions>? dispatch = null, Action<MsgHatchBuilder>? more = null, params ITransport[] transports)
    {
        var services = TestHost.CreateServices(Time);
        var builder = services.AddMsgHatch(static o => o.EnableLogging = false)
            .AddTestChannel()
            .AddSecondTestChannel()
            .AddThirdTestChannel()
            .UseOutboxStore(static (_, _) => Substitute.For<IOutboxStore>())
            .UseOutboxDispatchStore(_ => Store)
            .ConfigureOutboxDispatch(o => dispatch?.Invoke(o));
        foreach (var transport in transports)
        {
            builder.UseTransport(_ => transport);
        }

        more?.Invoke(builder);
        return services.Build();
    }

    public static OutgoingMessage<TestEnvelope> AMessage(
        ChannelId? channel = null,
        int tryCount = 0,
        int maxTryCount = 8,
        DateTime? expiresAtUtc = null,
        DateTime? leaseUntilUtc = null,
        Guid? id = null,
        MessageFlags flags = MessageFlags.None,
        TenantId? tenant = null) =>
        TestMessages.AnOutgoingMessage(
            channel: channel ?? TestChannel.Id, flags: flags, tenant: tenant,
            delivery: TestMessages.ADeliveryState(id) with
            {
                TryCount = tryCount,
                MaxTryCount = maxTryCount,
                ExpiresAtUtc = expiresAtUtc,
                LeaseUntilUtc = leaseUntilUtc,
            });

    public static FailureOr<ClaimResult<OutgoingMessage>> Claim(params OutgoingMessage[] messages) =>
        new ClaimResult<OutgoingMessage>(messages, NextDueAtUtc: null);

    public static FailureOr<ClaimResult<OutgoingMessage>> ClaimDown(ChannelDown down) =>
        new ClaimResult<OutgoingMessage>([], NextDueAtUtc: null, down);

    public static FailureOr<ClaimResult<OutgoingMessage>> ClaimWithNextDue(DateTime nextDueAtUtc, params OutgoingMessage[] messages) =>
        new ClaimResult<OutgoingMessage>(messages, nextDueAtUtc);

    private FailureOr<ClaimResult<OutgoingMessage>> NextResultOf(ChannelId channel) =>
        _results.TryGetValue(channel, out var queue) && queue.TryDequeue(out var result)
            ? result
            : new ClaimResult<OutgoingMessage>([], NextDueAtUtc: null);

    public readonly record struct ClaimCall(ChannelId Channel, int MaxCount, DateTime NowUtc, TimeSpan Lease);

    public readonly record struct RecordCall(OutgoingMessage Message, PublishTry Try, DateTime? NextTryAtUtc);

    public readonly record struct ReleaseCall(IReadOnlyList<OutgoingMessage> Messages, DateTime NowUtc, bool TokenCancelled);
}
