using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;
using MsgHatch.Domain.Outbox;
using MsgHatch.Tests.Unit.TestTypes;
using NSubstitute;
using static MsgHatch.Tests.Unit.TestTypes.OutboxDispatchDoubles;

namespace MsgHatch.Tests.Unit.Dispatch;

/// <summary>
/// The claim limit of an outgoing message (D514), the kept try of a send with no record (D517), and the release of a
/// claimed message that the work does not start (D516).
/// </summary>
public sealed partial class OutboxDispatcherUnitTests
{
    private static readonly Failure _storeIsDown = new(FailureTypes.Unavailable);

    [Theory]
    [InlineData(5, 0)]
    [InlineData(8, 3)]
    public async Task DispatchPendingAsync_AtMost5ClaimsWithNoRecordedTry_SendsTheMessage(int claimCount, int tryCount)
    {
        // Arrange
        var message = AMessageWithClaims(claimCount, tryCount);
        _doubles.ClaimsGive(TestChannel.Id, Claim(message));
        var transport = TestTransports.For(TestChannel.Id);
        await using var provider = _doubles.Build(transports: transport);

        // Act
        var summary = await provider.GetRequiredService<IOutboxDispatcher>().DispatchPendingAsync(10, Ct);

        // Assert
        Assert.Equal(new DispatchSummary(1, 1, 0, 0), summary.Value);
        _ = transport.Received(1).SendAsync(message, null, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(6, 0, "A message must have at most 5 claims with no recorded try. It has 6.")]
    [InlineData(9, 3, "A message must have at most 5 claims with no recorded try. It has 6.")]
    public async Task DispatchPendingAsync_MoreThan5ClaimsWithNoRecordedTry_RecordsAFinalTryWithNoSendAndLogs1411(
        int claimCount, int tryCount, string text)
    {
        // Arrange
        var message = AMessageWithClaims(claimCount, tryCount);
        _doubles.ClaimsGive(TestChannel.Id, Claim(message));
        var transport = TestTransports.For(TestChannel.Id);
        await using var provider = _doubles.Build(more: static b => b.ConfigureChannelDown(TestChannel.Id, static o => o.ErrorThreshold = 1), transports: transport);

        // Act
        var summary = await provider.GetRequiredService<IOutboxDispatcher>().DispatchPendingAsync(10, Ct);

        // Assert
        var record = await _doubles.NextRecordAsync();
        var logged = Assert.Single(provider.LogRecords(), static r => r.Id.Id == 1411);
        Assert.Equal(
            (new DispatchSummary(1, 0, 0, 1), tryCount + 1, PublishOutcome.PermanentError, (int?)508, "TooManyClaims", text, (DateTime?)null),
            (summary.Value, record.Try.TryNumber, record.Try.Outcome, record.Try.ErrorCode, record.Try.ErrorName, record.Try.ErrorMessage,
                record.NextTryAtUtc));
        Assert.Equal(
            (LogLevel.Error, claimCount.ToString(System.Globalization.CultureInfo.InvariantCulture), tryCount.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            (logged.Level, logged.GetStructuredStateValue("ClaimCount"), logged.GetStructuredStateValue("TryCount")));
        Assert.Empty(SetDownStates());
        await transport.DidNotReceiveWithAnyArgs().SendAsync(default!, default, Ct);
    }

    [Fact]
    public async Task DispatchPendingAsync_FinalTryOfTheClaimLimitWhoseRecordFails2Times_LogsNoEventAndCountsNoResult()
    {
        // Arrange
        _doubles.ClaimsGive(TestChannel.Id, Claim(AMessageWithClaims(6, 0)));
        _doubles.Store.RecordTryAsync(default!, default!, default, Ct).ReturnsForAnyArgs(ValueTask.FromResult<Failure?>(_storeIsDown));
        await using var provider = _doubles.Build(transports: TestTransports.For(TestChannel.Id));

        // Act
        var summary = await provider.GetRequiredService<IOutboxDispatcher>().DispatchPendingAsync(10, Ct);

        // Assert
        Assert.Equal(new DispatchSummary(1, 0, 0, 0), summary.Value);
        Assert.DoesNotContain(provider.LogRecords(), static r => r.Id.Id is 1410 or 1411);
        _ = _doubles.Store.Received(2).RecordTryAsync(
            Arg.Any<OutgoingMessage>(), Arg.Is<PublishTry>(static t => t.ErrorCode == 508), null, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DispatchPendingAsync_SendWhoseRecordFails2Times_KeepsTheTryAndRecordsItAtTheNextClaimWithNoSend()
    {
        // Arrange
        var message = AMessage();
        _doubles.ClaimsGive(TestChannel.Id, Claim(message), Claim(message));
        List<PublishTry> recordCalls = [];
        _doubles.Store.RecordTryAsync(default!, default!, default, Ct).ReturnsForAnyArgs(call =>
        {
            recordCalls.Add(call.ArgAt<PublishTry>(1));
            return ValueTask.FromResult(recordCalls.Count <= 2 ? _storeIsDown : null);
        });
        var transport = TestTransports.For(TestChannel.Id);
        await using var provider = _doubles.Build(static o => o.MaxDegreeOfParallelism = 1, transports: transport);
        var dispatcher = provider.GetRequiredService<IOutboxDispatcher>();
        var first = await dispatcher.DispatchPendingAsync(10, Ct);

        // Act
        var second = await dispatcher.DispatchPendingAsync(10, Ct);

        // Assert
        var logged = Assert.Single(provider.LogRecords(), static r => r.Id.Id == 1410);
        Assert.Equal(
            (new DispatchSummary(1, 0, 0, 0), new DispatchSummary(1, 1, 0, 0), 3, LogLevel.Error, "1", "503"),
            (first.Value, second.Value, recordCalls.Count, logged.Level, logged.GetStructuredStateValue("TryNumber"),
                logged.GetStructuredStateValue("ErrorCode")));
        Assert.Equal([recordCalls[0], recordCalls[0], recordCalls[0]], recordCalls);
        Assert.Equal((PublishOutcome.Succeeded, 1), (recordCalls[2].Outcome, recordCalls[2].TryNumber));
        _ = transport.Received(1).SendAsync(message, null, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task PublishAsync_KeptTryWithAnotherNumber_SendsAgain()
    {
        // Arrange
        var message = AMessage(id: _fixedId);
        var afterATryOfAnotherProcess = AMessage(id: _fixedId, tryCount: 1); // another process recorded the try 1, so the kept try 1 is not the next try
        _doubles.ClaimsGive(TestChannel.Id, Claim(message), Claim(afterATryOfAnotherProcess));
        var records = 0;
        _doubles.Store.RecordTryAsync(default!, default!, default, Ct).ReturnsForAnyArgs(
            _ => ValueTask.FromResult(++records <= 2 ? _storeIsDown : null));
        var transport = TestTransports.For(TestChannel.Id);
        await using var provider = _doubles.Build(static o => o.MaxDegreeOfParallelism = 1, transports: transport);
        var dispatcher = provider.GetRequiredService<IOutboxDispatcher>();
        await dispatcher.DispatchPendingAsync(10, Ct);

        // Act
        var second = await dispatcher.DispatchPendingAsync(10, Ct);

        // Assert
        Assert.Equal(new DispatchSummary(1, 1, 0, 0), second.Value);
        _ = transport.Received(1).SendAsync(message, null, Arg.Any<CancellationToken>());
        _ = transport.Received(1).SendAsync(afterATryOfAnotherProcess, null, Arg.Any<CancellationToken>());
        _ = _doubles.Store.Received(1).RecordTryAsync(
            afterATryOfAnotherProcess, Arg.Is<PublishTry>(static t => t.TryNumber == 2 && t.Outcome == PublishOutcome.Succeeded), null,
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task PublishAsync_257SendsWithNoRecord_Keeps256TriesAndLogs257Events()
    {
        // Arrange
        OutgoingMessage[] messages = [.. Enumerable.Range(0, 257).Select(static _ => AMessage(id: Guid.NewGuid()))];
        _doubles.ClaimsGive(TestChannel.Id, Claim(messages), Claim(messages));
        var storeIsDown = true;
        _doubles.Store.RecordTryAsync(default!, default!, default, Ct).ReturnsForAnyArgs(
            _ => ValueTask.FromResult(Volatile.Read(ref storeIsDown) ? _storeIsDown : null));
        var transport = TestTransports.For(TestChannel.Id);
        await using var provider = _doubles.Build(transports: transport);
        var dispatcher = provider.GetRequiredService<IOutboxDispatcher>();
        await dispatcher.DispatchPendingAsync(300, Ct);
        Volatile.Write(ref storeIsDown, false);

        // Act
        var second = await dispatcher.DispatchPendingAsync(300, Ct);

        // Assert: the second batch records the 256 kept tries with no send, and sends the one message that the full set did not keep
        Assert.Equal(
            (new DispatchSummary(257, 257, 0, 0), 257),
            (second.Value, provider.LogRecords().Count(static r => r.Id.Id == 1410)));
        _ = transport.Received(258).SendAsync(Arg.Any<OutgoingMessage>(), null, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DispatchPendingAsync_RecordOfTheSucceededTryFailsEachTime_EndsTheMessageAtTheClaim6WithOneTransportCall()
    {
        // Arrange
        var inMemory = new InMemoryOutboxStore();
        var message = TestMessages.AnOutgoingMessage();
        await inMemory.For(TenantKey.None).AddAsync([message], Ct);
        var transport = TestTransports.For(TestChannel.Id);
        await using var provider = BuildOn(AStoreThatRecordsNoSucceededTry(inMemory), inMemory, transport);
        var dispatcher = provider.GetRequiredService<IOutboxDispatcher>();
        await DispatchWithALeaseBetweenAsync(dispatcher, batches: 5);

        // Act
        var sixth = await dispatcher.DispatchPendingAsync(10, Ct);

        // Assert
        var delivery = Assert.Single(inMemory.GetMessages()).Delivery;
        var final = Assert.Single(inMemory.GetTries(message.Delivery.Id));
        Assert.Equal(
            (new DispatchSummary(1, 0, 0, 1), DeliveryStatus.Failed, 6, 1, (int?)508),
            (sixth.Value, delivery.Status, delivery.ClaimCount, delivery.TryCount, final.ErrorCode));
        Assert.Equal(
            (1, 5),
            (provider.LogRecords().Count(static r => r.Id.Id == 1411), provider.LogRecords().Count(static r => r.Id.Id == 1410)));
        _ = transport.Received(1).SendAsync(Arg.Any<OutgoingMessage>(), null, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DispatchPendingAsync_NewDispatcherForEachClaim_Sends5TimesAndEndsTheMessageAtTheClaim6()
    {
        // Arrange
        var inMemory = new InMemoryOutboxStore();
        var message = TestMessages.AnOutgoingMessage();
        await inMemory.For(TenantKey.None).AddAsync([message], Ct);
        var store = AStoreThatRecordsNoSucceededTry(inMemory);
        var transport = TestTransports.For(TestChannel.Id);
        await DispatchWithANewHostAsync(store, inMemory, transport);
        await DispatchWithANewHostAsync(store, inMemory, transport);
        await DispatchWithANewHostAsync(store, inMemory, transport);
        await DispatchWithANewHostAsync(store, inMemory, transport);
        await DispatchWithANewHostAsync(store, inMemory, transport);

        // Act
        var sixth = await DispatchWithANewHostAsync(store, inMemory, transport);

        // Assert
        var delivery = Assert.Single(inMemory.GetMessages()).Delivery;
        Assert.Equal(
            (new DispatchSummary(1, 0, 0, 1), DeliveryStatus.Failed, 6, 1),
            (sixth.Value, delivery.Status, delivery.ClaimCount, delivery.TryCount));
        _ = transport.Received(5).SendAsync(Arg.Any<OutgoingMessage>(), null, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RetryOutgoingAsync_MessageThatTheClaimLimitEnded_GetsItsClaimsAgain()
    {
        // Arrange
        var inMemory = new InMemoryOutboxStore();
        await inMemory.For(TenantKey.None).AddAsync([TestMessages.AnOutgoingMessage()], Ct);
        await using var provider = BuildOn(AStoreThatRecordsNoSucceededTry(inMemory), inMemory, TestTransports.For(TestChannel.Id));
        await DispatchWithALeaseBetweenAsync(provider.GetRequiredService<IOutboxDispatcher>(), batches: 6);
        var ended = Assert.Single(inMemory.GetMessages()).Delivery;
        await using var scope = provider.CreateAsyncScope();
        var commands = scope.ServiceProvider.GetRequiredKeyedService<IDeliveryCommands>(TenantKey.None);

        // Act
        var retried = await commands.RetryOutgoingAsync(new OutboxQuery { Status = DeliveryStatus.Failed }, Ct);

        // Assert
        var delivery = Assert.Single(inMemory.GetMessages()).Delivery;
        Assert.Equal(
            ((DeliveryStatus.Failed, 6, 1), false, (DeliveryStatus.Pending, 1, 1)),
            ((ended.Status, ended.ClaimCount, ended.TryCount), retried.IsFailure, (delivery.Status, delivery.ClaimCount, delivery.TryCount)));
    }

    [Fact]
    public async Task RunAsync_DownChannelAfterTheClaim_ReleasesEachSkippedMessage()
    {
        // Arrange
        OutgoingMessage[] messages = [AMessage(), AMessage(), AMessage()];
        _doubles.ClaimsGive(TestChannel.Id, Claim(messages));
        var transport = TestTransports.For(TestChannel.Id, new Failure(FailureTypes.Unavailable));
        await using var provider = _doubles.Build(
            static o => (o.EnablePolling, o.MaxDegreeOfParallelism) = (false, 1),
            static b => b.ConfigureChannelDown(TestChannel.Id, static o => o.ErrorThreshold = 1), transport);

        // Act
        await using var running = new RunningLoop(provider.GetRequiredService<IOutboxDispatcher>().RunAsync);

        // Assert
        ReleaseCall[] releases = [await _doubles.NextReleaseAsync(), await _doubles.NextReleaseAsync()];
        OutgoingMessage[] skipped = [messages[1], messages[2]];
        Assert.Equal(skipped, releases.SelectMany(static release => release.Messages));
        Assert.Equal([false, false], releases.Select(static release => release.TokenCancelled));
        _ = transport.Received(1).SendAsync(messages[0], null, Arg.Any<CancellationToken>());
    }

    private static OutgoingMessage<TestEnvelope> AMessageWithClaims(int claimCount, int tryCount)
    {
        var message = AMessage(tryCount: tryCount);
        return message with { Delivery = message.Delivery with { ClaimCount = claimCount } };
    }

    /// <summary>A store that forwards to the in-memory store, and gives an error for each record of a try with the outcome <c>Succeeded</c>.</summary>
    private static IOutboxDispatchStore AStoreThatRecordsNoSucceededTry(InMemoryOutboxStore inMemory)
    {
        var store = Substitute.For<IOutboxDispatchStore>();
        store.ClaimDueAsync(default, default, default, default, default).ReturnsForAnyArgs(call => inMemory.ClaimDueAsync(
            call.ArgAt<ChannelId>(0), call.ArgAt<int>(1), call.ArgAt<DateTime>(2), call.ArgAt<TimeSpan>(3), call.ArgAt<CancellationToken>(4)));
        store.RecordTryAsync(default!, default!, default, default).ReturnsForAnyArgs(call =>
            call.ArgAt<PublishTry>(1).Outcome == PublishOutcome.Succeeded
                ? ValueTask.FromResult<Failure?>(_storeIsDown)
                : inMemory.RecordTryAsync(call.ArgAt<OutgoingMessage>(0), call.ArgAt<PublishTry>(1), call.ArgAt<DateTime?>(2), call.ArgAt<CancellationToken>(3)));
        store.GetDownChannelsAsync(default).ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<IReadOnlyList<ChannelDown>>.ForValue([])));
        return store;
    }

    private ServiceProvider BuildOn(IOutboxDispatchStore store, InMemoryOutboxStore inMemory, ITransport transport)
    {
        var services = TestHost.CreateServices(_doubles.Time);
        services.AddMsgHatch(static o => o.EnableLogging = false).AddTestChannel()
            .UseOutboxStore((_, key) => inMemory.For(key)).UseOutboxDispatchStore(_ => store).UseTransport(_ => transport);
        return services.Build();
    }

    /// <summary>Runs the batches, each one after the end of the lease of 60 seconds of the batch before, and one more lease end.</summary>
    private async Task DispatchWithALeaseBetweenAsync(IOutboxDispatcher dispatcher, int batches)
    {
        foreach (var _ in Enumerable.Range(0, batches))
        {
            await dispatcher.DispatchPendingAsync(10, Ct);
            _doubles.Time.Advance(TimeSpan.FromSeconds(61));
        }
    }

    /// <summary>One batch of a new host on the same store, as after a stop of the process, and then the end of its lease.</summary>
    private async Task<FailureOr<DispatchSummary>> DispatchWithANewHostAsync(IOutboxDispatchStore store, InMemoryOutboxStore inMemory, ITransport transport)
    {
        await using var provider = BuildOn(store, inMemory, transport);
        var summary = await provider.GetRequiredService<IOutboxDispatcher>().DispatchPendingAsync(10, Ct);
        _doubles.Time.Advance(TimeSpan.FromSeconds(61));
        return summary;
    }
}
