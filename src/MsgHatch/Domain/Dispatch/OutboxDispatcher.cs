using System.Collections.Frozen;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Outbox;
using MsgHatch.Domain.Telemetry;

namespace MsgHatch.Domain.Dispatch;

/// <summary>
/// The outbox dispatcher, with one dispatch loop for each channel whose transport the host registered (D101). Each loop
/// has its own claim loop, work queue, and workers, so a slow channel does not delay another channel.
/// </summary>
// ponytail: one OutboxOptions for all channel loops, add options for each channel if one process hosts channels with different needs
internal sealed class OutboxDispatcher(IReadOnlyList<DispatchLoop<OutgoingMessage>> loops) : IOutboxDispatcher
{
    public static OutboxDispatcher Create(IServiceProvider services)
    {
        var store = services.GetRequiredService<IOutboxDispatchStore>();
        var channelStates = services.GetRequiredService<IChannelStateStore>();
        var options = services.GetRequiredService<IOptionsMonitor<OutboxOptions>>().Get(OptionNames.Outbox);
        var retryOptions = services.GetRequiredService<IOptionsMonitor<RetryOptions>>();
        var signal = services.GetRequiredService<IDispatchSignal>();
        var time = services.GetRequiredService<TimeProvider>();
        var downOptions = services.GetRequiredService<IOptionsMonitor<ChannelDownOptions>>();
        var testDelivery = services.GetRequiredService<IOptionsMonitor<TestDeliveryOptions>>();
        var metrics = services.GetRequiredService<MsgHatchMetrics>();
        var created = services.GetRequiredService<DispatchLoops>();
        var logger = Loggers.For<OutboxDispatcher>(services);
        var upgrades = services.GetRequiredService<MsgHatchSetup>().Messages
            .SelectMany(static message => message.EnvelopeUpgrades)
            .DistinctBy(static upgrade => upgrade.ContentType, StringComparer.Ordinal)
            .ToFrozenDictionary(static upgrade => upgrade.ContentType, StringComparer.Ordinal);
        return new OutboxDispatcher(
        [
            .. services.GetServices<ITransport>().Select(transport => ObservedLoop(
                new OutboxChannelWork(
                    transport, store, channelStates, upgrades, options, downOptions.Get(transport.Channel.Name),
                    testDelivery.Get(transport.Channel.Name), retryOptions, time, metrics, logger,
                    services.GetRequiredService<ProviderAnswers>().Of(transport.Channel)),
                options, signal, time, metrics, created, logger)),
        ]);
    }

    private static DispatchLoop<OutgoingMessage> ObservedLoop(
        OutboxChannelWork work, DispatchOptions options, IDispatchSignal signal, TimeProvider time, MsgHatchMetrics metrics,
        DispatchLoops created, ILogger logger)
    {
        var loop = new DispatchLoop<OutgoingMessage>(work, options, signal, time, logger);
        metrics.ObserveQueue(work.Channel.Name, () => loop.QueueLength);
        metrics.ObserveChannel(work.Channel, () => work.LastClaimWasDown);
        created.Add(loop);
        return loop;
    }

    public async ValueTask RunAsync(CancellationToken ct) =>
        await Task.WhenAll(loops.Select(loop => loop.RunAsync(ct).AsTask()));

    public ValueTask<FailureOr<DispatchSummary>> DispatchPendingAsync(int batchSize, CancellationToken ct) =>
        batchSize < 1
            ? ValueTask.FromResult<FailureOr<DispatchSummary>>(new Failure(FailureTypes.ValidationFailed, $"batchSize must be 1 or more. It is {batchSize}."))
            : Boundary.RunAsync(() => DispatchEachChannelAsync(batchSize, ct), ct);

    private async ValueTask<FailureOr<DispatchSummary>> DispatchEachChannelAsync(int batchSize, CancellationToken ct)
    {
        var total = default(DispatchSummary);
        foreach (var loop in loops)
        {
            var summary = await loop.RunOnceAsync(batchSize, ct);
            if (summary.IsFailure)
            {
                return summary.Failure;
            }

            total = new DispatchSummary(
                total.Claimed + summary.Value.Claimed, total.Succeeded + summary.Value.Succeeded,
                total.Retried + summary.Value.Retried, total.Failed + summary.Value.Failed);
        }

        return total;
    }
}
