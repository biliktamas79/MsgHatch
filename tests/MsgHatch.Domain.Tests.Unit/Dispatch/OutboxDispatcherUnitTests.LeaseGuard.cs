using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Outbox;
using MsgHatch.Domain.Telemetry;
using MsgHatch.Domain.Tests.Unit.TestTypes;
using NSubstitute;
using static MsgHatch.Domain.Tests.Unit.TestTypes.OutboxDispatchDoubles;

namespace MsgHatch.Domain.Tests.Unit.Dispatch;

/// <summary>
/// The lease guard of a batch of the outbox (D512): a claim whose lease ends within the safety margin of 10 seconds gets
/// no send and no try.
/// </summary>
public sealed partial class OutboxDispatcherUnitTests
{
    [Theory]
    [InlineData("inside the margin", 5)]
    [InlineData("at the end of the margin", 10)]
    public async Task DispatchPendingAsync_MessageWhoseLeaseEndsWithinTheSafetyMargin_SendsNothingAndReleasesIt(string row, int leaseSeconds)
    {
        // Arrange
        var message = AMessage(leaseUntilUtc: _doubles.Now.AddSeconds(leaseSeconds));
        _doubles.ClaimsGive(TestChannel.Id, Claim(message));
        var transport = TestTransports.For(TestChannel.Id);
        await using var provider = _doubles.Build(transports: transport);

        // Act
        var summary = await provider.GetRequiredService<IOutboxDispatcher>().DispatchPendingAsync(10, Ct);

        // Assert
        var release = await _doubles.NextReleaseAsync();
        OutgoingMessage[] released = [message];
        Assert.Equal(released, release.Messages);
        Assert.Equal(
            (row, new DispatchSummary(1, 0, 0, 0), _doubles.Now, false, false, false),
            (row, summary.Value, release.NowUtc, release.TokenCancelled, _doubles.HasMoreRecords, _doubles.HasMoreReleases));
        await transport.DidNotReceiveWithAnyArgs().SendAsync(default!, default, Ct);
    }

    [Fact]
    public async Task DispatchPendingAsync_MessageWhoseLeaseEndsOneTickAfterTheSafetyMargin_SendsItAndReleasesNothing()
    {
        // Arrange
        var message = AMessage(leaseUntilUtc: _doubles.Now.AddSeconds(10).AddTicks(1));
        _doubles.ClaimsGive(TestChannel.Id, Claim(message));
        var transport = TestTransports.For(TestChannel.Id);
        await using var provider = _doubles.Build(transports: transport);

        // Act
        var summary = await provider.GetRequiredService<IOutboxDispatcher>().DispatchPendingAsync(10, Ct);

        // Assert
        Assert.Equal((new DispatchSummary(1, 1, 0, 0), false), (summary.Value, _doubles.HasMoreReleases));
        _ = transport.Received(1).SendAsync(message, null, Arg.Any<CancellationToken>());
        _ = _doubles.Store.DidNotReceiveWithAnyArgs().ReleaseAsync(default!, default, Ct);
    }

    [Fact]
    public async Task DispatchPendingAsync_FirstSendOfTwoThatUsesTheLeaseWithOneWorker_SendsOnlyTheFirstAndReleasesTheSecond()
    {
        // Arrange
        var leaseEndUtc = _doubles.Now.AddSeconds(60);
        OutgoingMessage[] messages = [AMessage(leaseUntilUtc: leaseEndUtc), AMessage(leaseUntilUtc: leaseEndUtc)];
        _doubles.ClaimsGive(TestChannel.Id, Claim(messages));
        var transport = ATransportWhoseSendMovesTheClock(TimeSpan.FromSeconds(55));
        await using var provider = _doubles.Build(static o => o.MaxDegreeOfParallelism = 1, transports: transport);

        // Act
        var summary = await provider.GetRequiredService<IOutboxDispatcher>().DispatchPendingAsync(10, Ct);

        // Assert
        OutgoingMessage[] released = [messages[1]];
        Assert.Equal(released, (await _doubles.NextReleaseAsync()).Messages);
        Assert.Equal(new DispatchSummary(2, 1, 0, 0), summary.Value);
        _ = transport.Received(1).SendAsync(messages[0], null, Arg.Any<CancellationToken>());
        _ = transport.DidNotReceive().SendAsync(messages[1], Arg.Any<string?>(), Arg.Any<CancellationToken>());
        _ = _doubles.Store.Received(1).RecordTryAsync(
            messages[0], Arg.Is<PublishTry>(t => t.Outcome == PublishOutcome.Succeeded), null, Arg.Any<CancellationToken>());
        _ = _doubles.Store.DidNotReceive().RecordTryAsync(messages[1], Arg.Any<PublishTry>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DispatchPendingAsync_LeaseThatEndsBetweenTheStartAndTheSend_CallsNoTransportAndRecordsNoTry()
    {
        // Arrange
        var message = AVersionOneMessage("old") with
        {
            Delivery = TestMessages.ADeliveryState() with { LeaseUntilUtc = _doubles.Now.AddSeconds(60) },
        };
        _doubles.ClaimsGive(TestChannel.Id, Claim(message));
        var transport = TestTransports.For(TestChannel.Id);
        await using var provider = BuildWithEnvelopeVersionTwo(transport, old =>
        {
            _doubles.Time.Advance(TimeSpan.FromSeconds(55)); // the position started, and the lease minus the margin ends before the send
            return new TestEnvelope(old.Text);
        });
        var spans = new ConcurrentQueue<Activity>();
        using var listener = SequentialTelemetry.ListenTo([MsgHatchTelemetry.SourceName], spans);

        // Act
        var summary = await provider.GetRequiredService<IOutboxDispatcher>().DispatchPendingAsync(10, Ct);

        // Assert
        Assert.Equal((new DispatchSummary(1, 0, 0, 0), false), (summary.Value, _doubles.HasMoreRecords));
        Assert.Empty(SetDownStates());
        Assert.DoesNotContain(spans, s => Equals(s.GetTagItem("messaging.message.id"), message.Delivery.Id.ToString()));
        await transport.DidNotReceiveWithAnyArgs().SendAsync(default!, default, Ct);
        _ = _doubles.Store.DidNotReceiveWithAnyArgs().RecordTryAsync(default!, default!, default, Ct);
        _ = _doubles.Store.Received(1).ReleaseAsync(
            Arg.Is<IReadOnlyList<OutgoingMessage>>(released => released.Count == 1 && ReferenceEquals(released[0], message)),
            TestHost.Start.UtcDateTime.AddSeconds(55), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DispatchPendingAsync_FailedReleaseOfASkippedMessage_LogsTheEvent1407AndGivesTheSummary()
    {
        // Arrange
        _doubles.ClaimsGive(TestChannel.Id, Claim(AMessage(leaseUntilUtc: _doubles.Now.AddSeconds(5))));
        _doubles.ReleaseGives(new Error(Errors.Unavailable));
        await using var provider = _doubles.Build(transports: TestTransports.For(TestChannel.Id));

        // Act
        var summary = await provider.GetRequiredService<IOutboxDispatcher>().DispatchPendingAsync(10, Ct);

        // Assert
        var record = Assert.Single(provider.LogRecords(), static r => r.Id.Id == 1407);
        Assert.Equal(
            (new DispatchSummary(1, 0, 0, 0), LogLevel.Warning, "1", "503"),
            (summary.Value, record.Level, record.GetStructuredStateValue("Count"), record.GetStructuredStateValue("ErrorCode")));
    }

    private ITransport ATransportWhoseSendMovesTheClock(TimeSpan sendTime)
    {
        var transport = Substitute.For<ITransport>();
        transport.Channel.Returns(TestChannel.Id);
        transport.SendAsync(default!, default, default).ReturnsForAnyArgs(_ =>
        {
            _doubles.Time.Advance(sendTime);
            return ValueTask.FromResult<ErrorOr<PublishReceipt>>(new PublishReceipt("provider-1"));
        });
        return transport;
    }
}
