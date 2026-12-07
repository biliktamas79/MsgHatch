using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Inbox;
using MsgHatch.Domain.Tests.Unit.TestTypes;
using NSubstitute;

namespace MsgHatch.Domain.Tests.Unit.Dispatch;

/// <summary>The claim limit of a received message (D514), and the claim count of a message that the stop of the host gives back (D515).</summary>
public sealed partial class InboxProcessorUnitTests
{
    [Fact]
    public async Task ProcessPendingAsync_MessageWith5ClaimsAndNoTry_FailsItWithNoPipelineRunAndLogs1412()
    {
        // Arrange
        await using var provider = Build();
        var claimedFiveTimes = AMessage();
        var message = await AddAsync(provider, claimedFiveTimes with { Delivery = claimedFiveTimes.Delivery with { ClaimCount = 5 } });

        // Act
        var summary = await provider.GetRequiredService<IInboxProcessor>().ProcessPendingAsync(10, Ct);

        // Assert
        var delivery = Stored(provider, message).Delivery;
        var logged = Assert.Single(provider.LogRecords(), static r => r.Id.Id == 1412);
        Assert.Equal(
            (new DispatchSummary(1, 0, 0, 1), DeliveryStatus.Failed, 6, (DateTime?)null),
            (summary.Value, delivery.Status, delivery.ClaimCount, delivery.LeaseUntilUtc));
        Assert.StartsWith("TooManyClaims: ", delivery.LastError, StringComparison.Ordinal);
        Assert.Equal(
            (LogLevel.Error, "6", "0"),
            (logged.Level, logged.GetStructuredStateValue("ClaimCount"), logged.GetStructuredStateValue("TryCount")));
        await _router.DidNotReceiveWithAnyArgs().RouteAsync(default!, Ct);
    }

    [Fact]
    public async Task ProcessPendingAsync_MessageWith4ClaimsAndNoTry_RunsThePipeline()
    {
        // Arrange
        await using var provider = Build();
        var claimedFourTimes = AMessage();
        var message = await AddAsync(provider, claimedFourTimes with { Delivery = claimedFourTimes.Delivery with { ClaimCount = 4 } });

        // Act
        var summary = await provider.GetRequiredService<IInboxProcessor>().ProcessPendingAsync(10, Ct);

        // Assert
        Assert.Equal((new DispatchSummary(1, 1, 0, 0), 5), (summary.Value, Stored(provider, message).Delivery.ClaimCount));
        Assert.DoesNotContain(provider.LogRecords(), static r => r.Id.Id == 1412);
    }

    [Fact]
    public async Task RunAsync_StopBeforeTheStartOfAMessage_ReleasesItAndItsClaimCountIs0()
    {
        // Arrange
        await using var provider = Build(OneWorker());
        ReceivedMessage[] messages = [await AddAsync(provider, AMessage()), await AddAsync(provider, AMessage())];
        var running = await RunUntilTheFirstRouteAsync(provider);

        // Act
        await running.DisposeAsync();

        // Assert
        int[] theReleasedAndTheStarted = [0, 1];
        Assert.Equal(theReleasedAndTheStarted, messages.Select(m => Stored(provider, m).Delivery.ClaimCount).Order());
    }
}
