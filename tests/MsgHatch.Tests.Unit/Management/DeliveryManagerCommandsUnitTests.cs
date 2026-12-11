using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;
using MsgHatch.Tests.Unit.Contracts;
using MsgHatch.Tests.Unit.TestTypes;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using static MsgHatch.Tests.Unit.TestTypes.DeliveryTestServices;

namespace MsgHatch.Tests.Unit.Management;

/// <summary>The use cases of <see cref="IDeliveryCommands"/> on the in-process delivery manager, the default of <c>AddMsgHatch</c>.</summary>
public sealed class DeliveryManagerCommandsUnitTests : DeliveryCommandsTestsBase<IDeliveryCommands>
{
    private const int _notifyFailed = 1805;

    private readonly DeliveryTestServices _doubles = new();

    [Fact]
    public async Task ResumeChannelAsync_NotifyThrows_ReturnsNoErrorAndLogsTheWarning1805WithTheException_D469()
    {
        // Arrange
        await using var host = await StartWithTheDoublesAsync();
        AChannelThatComesUp();
        var thrown = new InvalidOperationException("signal");
        _doubles.Signal.NotifyAsync(default, Ct).ThrowsAsyncForAnyArgs(thrown);

        // Act
        var error = await host.Service(TenantKey.None).ResumeChannelAsync(TestChannel.Id, Ct);

        // Assert
        var record = Assert.Single(host.Server.LogRecords(), static r => r.Id.Id == _notifyFailed);
        Assert.Equal(
            ((Failure?)null, LogLevel.Warning, Code(FailureTypes.Exception), (Exception?)thrown),
            (error, record.Level, record.GetStructuredStateValue("ErrorCode"), record.Exception));
    }

    [Fact]
    public async Task ResumeChannelAsync_NotifyGivesAnError_ReturnsNoErrorAndLogsTheWarning1805WithTheError_D469()
    {
        // Arrange
        await using var host = await StartWithTheDoublesAsync();
        AChannelThatComesUp();
        _doubles.Signal.NotifyAsync(default, Ct).ReturnsForAnyArgs(ValueTask.FromResult<Failure?>(new Failure(FailureTypes.Unavailable)));

        // Act
        var error = await host.Service(TenantKey.None).ResumeChannelAsync(TestChannel.Id, Ct);

        // Assert
        var record = Assert.Single(host.Server.LogRecords(), static r => r.Id.Id == _notifyFailed);
        Assert.Equal(
            ((Failure?)null, nameof(IDeliveryCommands.ResumeChannelAsync), DispatchTopic.ForChannel(TestChannel.Id).Name, Code(FailureTypes.Unavailable)),
            (error, record.GetStructuredStateValue("Operation"), record.GetStructuredStateValue("Topic"), record.GetStructuredStateValue("ErrorCode")));
    }

    [Fact]
    public async Task ResumeChannelAsync_NotifyCancelledByTheCaller_LogsTheWarning1805WithOperationCancelled_D469()
    {
        // Arrange
        await using var host = await StartWithTheDoublesAsync();
        AChannelThatComesUp();
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        _doubles.Signal.NotifyAsync(default, Ct).ReturnsForAnyArgs<ValueTask<Failure?>>(_ =>
        {
            caller.Cancel();
            throw new OperationCanceledException(caller.Token);
        });

        // Act
        await host.Service(TenantKey.None).ResumeChannelAsync(TestChannel.Id, caller.Token);

        // Assert
        var record = Assert.Single(host.Server.LogRecords(), static r => r.Id.Id == _notifyFailed);
        Assert.Equal(Code(FailureTypes.OperationCancelled), record.GetStructuredStateValue("ErrorCode"));
    }

    [Fact]
    public async Task ResumeChannelAsync_NotifyWorks_LogsNoEvent1805_D469()
    {
        // Arrange
        await using var host = await StartWithTheDoublesAsync();
        AChannelThatComesUp();

        // Act
        await host.Service(TenantKey.None).ResumeChannelAsync(TestChannel.Id, Ct);

        // Assert
        await _doubles.Signal.Received(1).NotifyAsync(DispatchTopic.ForChannel(TestChannel.Id), Arg.Any<CancellationToken>());
        Assert.DoesNotContain(host.Server.LogRecords(), static r => r.Id.Id == _notifyFailed);
    }

    [Fact]
    public async Task RetryOutgoingAsync_TwoChangedChannelsAndANotifyThatThrowsFirst_NotifiesBothAndKeepsTheCounts_D469()
    {
        // Arrange
        await using var host = await StartWithTheDoublesAsync();
        var onSecond = ASummary("Test:OtherEnvelope") with { Channel = TestChannel.SecondId };
        _doubles.Outbox.QueryAsync(default!, Ct).ReturnsForAnyArgs(Page(null, ASummary(), onSecond));
        _doubles.Outbox.RetryAsync(default!, default, default, Ct).ReturnsForAnyArgs(Changed(1), Changed(1));
        _doubles.Signal.NotifyAsync(default, Ct).ReturnsForAnyArgs<ValueTask<Failure?>>(
            _ => throw new InvalidOperationException("signal"), _ => ValueTask.FromResult<Failure?>(null));

        // Act
        var result = await host.Service(TenantKey.None).RetryOutgoingAsync(new OutboxQuery { Status = DeliveryStatus.Failed }, Ct);

        // Assert
        string[] topics = [DispatchTopic.ForChannel(TestChannel.Id).Name, DispatchTopic.ForChannel(TestChannel.SecondId).Name];
        Assert.Equal(topics.Order(), _doubles.Signal.ReceivedCalls().Select(static call => ((DispatchTopic)call.GetArguments()[0]!).Name).Order());
        Assert.Equal((2, 1), (result.Value.Changed, host.Server.LogRecords().Count(static r => r.Id.Id == _notifyFailed)));
    }

    [Fact]
    public async Task RetryReceivedAsync_NotifyGivesAnError_KeepsTheCountsAndLogsTheWarning1805WithTheTenant_D469()
    {
        // Arrange
        await using var host = await StartWithTheDoublesAsync();
        _doubles.Inbox.QueryAsync(default!, Ct).ReturnsForAnyArgs(Page(null, AReceivedSummary()));
        _doubles.Inbox.RetryAsync(default!, default, default, Ct).ReturnsForAnyArgs(Changed(1));
        _doubles.Signal.NotifyAsync(default, Ct).ReturnsForAnyArgs(ValueTask.FromResult<Failure?>(new Failure(FailureTypes.Unavailable)));

        // Act
        var result = await host.Service(T1).RetryReceivedAsync(new InboxQuery { Status = DeliveryStatus.Failed }, Ct);

        // Assert
        var record = Assert.Single(host.Server.LogRecords(), static r => r.Id.Id == _notifyFailed);
        Assert.Equal(
            (1, "t1", DispatchTopic.Inbox.Name),
            (result.Value.Changed, record.GetStructuredStateValue("Tenant"), record.GetStructuredStateValue("Topic")));
    }

    [Fact]
    public async Task RetryReceivedAsync_SecondPageFails_GivesTheErrorAndNotifiesTheInboxTopic()
    {
        // Arrange
        await using var host = await StartWithTheDoublesAsync();
        var next = new MessageCursor(TestHost.Start.UtcDateTime, Guid.NewGuid());
        _doubles.Inbox.QueryAsync(default!, Ct).ReturnsForAnyArgs(Page(next, AReceivedSummary()), UnavailablePage());
        _doubles.Inbox.RetryAsync(default!, default, default, Ct).ReturnsForAnyArgs(Changed(1));

        // Act
        var result = await host.Service(T1).RetryReceivedAsync(new InboxQuery { Status = DeliveryStatus.Failed }, Ct);

        // Assert
        Assert.Equal(FailureTypes.Unavailable, result.Failure?.Type);
        await _doubles.Signal.Received(1).NotifyAsync(DispatchTopic.Inbox, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RetryReceivedAsync_FirstPageFails_NotifiesNothing()
    {
        // Arrange
        await using var host = await StartWithTheDoublesAsync();
        _doubles.Inbox.QueryAsync(default!, Ct).ReturnsForAnyArgs(UnavailablePage());

        // Act
        var result = await host.Service(T1).RetryReceivedAsync(new InboxQuery { Status = DeliveryStatus.Failed }, Ct);

        // Assert
        Assert.Equal((FailureTypes.Unavailable, 0), (result.Failure?.Type, _doubles.Signal.ReceivedCalls().Count()));
    }

    protected override ValueTask<IRegistryQueriesTestHost<IDeliveryCommands>> StartAsync(Action<IServiceCollection> addServerServices) =>
        InProcessRegistryQueriesHost.StartAsync<IDeliveryCommands>(addServerServices);

    private static string Code(FailureType type) => type.Code.ToString(CultureInfo.InvariantCulture);

    private static ValueTask<FailureOr<MessagePage<ReceivedMessageSummary>>> UnavailablePage() =>
        ValueTask.FromResult(FailureOr<MessagePage<ReceivedMessageSummary>>.ForFailure(new Failure(FailureTypes.Unavailable)));

    private ValueTask<IRegistryQueriesTestHost<IDeliveryCommands>> StartWithTheDoublesAsync() =>
        StartAsync(services => _doubles.AddTo(services));

    private void AChannelThatComesUp() =>
        _doubles.OutboxDispatch.SetChannelUpAsync(default, default, default, Ct).ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<bool>.ForValue(true)));
}
