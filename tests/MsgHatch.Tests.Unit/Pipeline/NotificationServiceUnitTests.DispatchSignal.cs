using Microsoft.Extensions.Logging;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Tests.Unit.TestTypes;
using NSubstitute;
using static MsgHatch.Tests.Unit.TestTypes.TestRoutes;

namespace MsgHatch.Tests.Unit.Pipeline;

public sealed partial class NotificationServiceUnitTests
{
    [Fact]
    public async Task ProcessAsync_StoredMessagesOnTwoChannels_NotifiesTheTopicOfEachChannelOneTime()
    {
        // Arrange
        _doubles.Routes = [ARoute("u1"), ARoute("u2"), ARoute("u3", channel: TestChannel.SecondId, settings: new OtherTestChannelSettings())];
        var signal = Substitute.For<IDispatchSignal>();
        await using var provider = _doubles.Build(_time, more: b => b.UseDispatchSignal(_ => signal));

        // Act
        await ProcessAsync(provider, AContext());

        // Assert
        Assert.Equal([DispatchTopic.ForChannel(TestChannel.Id), DispatchTopic.ForChannel(TestChannel.SecondId)], NotifiedTopics(signal));
    }

    [Fact]
    public async Task ProcessAsync_FirstRouteOfAChannelFails_NotifiesEachChannelOneTimeInTheOrderOfItsFirstStoredMessage()
    {
        // Arrange
        _doubles.Routes =
        [
            ARoute("u1", settings: new OtherTestChannelSettings()), // fails the check, so the second channel stores first
            ARoute("u2", channel: TestChannel.SecondId, settings: new OtherTestChannelSettings()),
            ARoute("u3"),
            ARoute("u4", channel: TestChannel.SecondId, settings: new OtherTestChannelSettings()),
        ];
        var signal = Substitute.For<IDispatchSignal>();
        await using var provider = _doubles.Build(_time, more: b => b.UseDispatchSignal(_ => signal));

        // Act
        await ProcessAsync(provider, AContext());

        // Assert
        Assert.Equal([DispatchTopic.ForChannel(TestChannel.SecondId), DispatchTopic.ForChannel(TestChannel.Id)], NotifiedTopics(signal));
    }

    [Fact]
    public async Task ProcessAsync_AllRoutesOfAChannelFail_NotifiesOnlyTheOtherChannel()
    {
        // Arrange
        _doubles.Routes = [ARoute("u1", channel: TestChannel.SecondId), ARoute("u2")]; // the second channel needs other settings
        var signal = Substitute.For<IDispatchSignal>();
        await using var provider = _doubles.Build(_time, more: b => b.UseDispatchSignal(_ => signal));

        // Act
        await ProcessAsync(provider, AContext());

        // Assert
        Assert.Equal([DispatchTopic.ForChannel(TestChannel.Id)], NotifiedTopics(signal));
    }

    [Fact]
    public async Task ProcessAsync_NoStoredMessage_NotifiesNoTopic()
    {
        // Arrange
        _doubles.Routes = [];
        var signal = Substitute.For<IDispatchSignal>();
        await using var provider = _doubles.Build(_time, more: b => b.UseDispatchSignal(_ => signal));

        // Act
        await ProcessAsync(provider, AContext());

        // Assert
        Assert.Empty(NotifiedTopics(signal));
    }

    [Fact]
    public async Task ProcessAsync_OutboxStoreError_NotifiesNoTopic()
    {
        // Arrange
        _doubles.Routes = [ARoute("u1")];
        _doubles.Store(TenantKey.None).AddAsync(default!, Ct).ReturnsForAnyArgs(ValueTask.FromResult<Failure?>(new Failure(FailureTypes.Unavailable)));
        var signal = Substitute.For<IDispatchSignal>();
        await using var provider = _doubles.Build(_time, more: b => b.UseDispatchSignal(_ => signal));

        // Act
        await ProcessAsync(provider, AContext());

        // Assert
        Assert.Empty(NotifiedTopics(signal));
    }

    [Fact]
    public async Task ProcessAsync_NotifyError_StoresTheMessageAndLogsAWarning()
    {
        // Arrange
        _doubles.Routes = [ARoute("u1")];
        var signal = Substitute.For<IDispatchSignal>();
        signal.NotifyAsync(default, Ct).ReturnsForAnyArgs(ValueTask.FromResult<Failure?>(new Failure(FailureTypes.Unavailable)));
        await using var provider = _doubles.Build(_time, more: b => b.UseDispatchSignal(_ => signal));

        // Act
        var result = await ProcessAsync(provider, AContext());

        // Assert
        Assert.Equal(1, result.Value.Stored);
        Assert.Equal(LogLevel.Warning, Assert.Single(provider.LogRecords(), static r => r.Id.Id == 1010).Level);
        _ = _doubles.Store(TenantKey.None).Received(1).AddAsync(OutgoingMessagesTo("u1"), Ct);
        _ = signal.Received(1).NotifyAsync(DispatchTopic.ForChannel(TestChannel.Id), Ct);
    }

    [Fact]
    public async Task ProcessAsync_NotifyThatThrows_StoresTheMessageAndLogsAWarning_A18()
    {
        // Arrange
        _doubles.Routes = [ARoute("u1")];
        var signal = Substitute.For<IDispatchSignal>();
        signal.NotifyAsync(default, Ct).ReturnsForAnyArgs<ValueTask<Failure?>>(_ => throw new InvalidOperationException());
        await using var provider = _doubles.Build(_time, more: b => b.UseDispatchSignal(_ => signal));

        // Act
        var result = await ProcessAsync(provider, AContext());

        // Assert
        Assert.Equal((1, LogLevel.Warning), (result.Value.Stored, Assert.Single(provider.LogRecords(), static r => r.Id.Id == 1010).Level));
    }

    [Fact]
    public async Task ProcessAsync_NotifyErrorOfAMessageOfATenant_LogsTheIdsOfTheReceivedMessage_D37()
    {
        // Arrange
        _doubles.Routes = [ARoute("u1")];
        var signal = Substitute.For<IDispatchSignal>();
        signal.NotifyAsync(default, Ct).ReturnsForAnyArgs(ValueTask.FromResult<Failure?>(new Failure(FailureTypes.Unavailable)));
        await using var provider = _doubles.Build(_time, more: b => b.UseDispatchSignal(_ => signal));
        var context = AContext(_tenant);

        // Act
        await ProcessAsync(provider, context);

        // Assert
        var record = Assert.Single(provider.LogRecords(), static r => r.Id.Id == 1010);
        Assert.Equal(
            (context.MessageId.ToString(), "TestEvent", _tenant.Value, "None"),
            (record.GetStructuredStateValue("MessageId"), record.GetStructuredStateValue("MessageType"), record.GetStructuredStateValue("Tenant"),
                record.GetStructuredStateValue("MessageFlags")));
        _ = signal.Received(1).NotifyAsync(DispatchTopic.ForChannel(TestChannel.Id), Ct);
    }

    [Fact]
    public async Task AcceptAsync_NotifyError_LogsTheIdsOfTheReceivedMessage_D37()
    {
        // Arrange
        var signal = Substitute.For<IDispatchSignal>();
        signal.NotifyAsync(default, Ct).ReturnsForAnyArgs(ValueTask.FromResult<Failure?>(new Failure(FailureTypes.Unavailable)));
        await using var provider = _doubles.Build(_time, more: b => b.UseDispatchSignal(_ => signal));
        var context = AContext(_tenant, MessageFlags.Test);

        // Act
        await AcceptAsync(provider, new TestEvent("text"), context);

        // Assert
        var record = Assert.Single(provider.LogRecords(), static r => r.Id.Id == 1010);
        Assert.Equal(
            (context.MessageId.ToString(), "TestEvent", _tenant.Value, "Test"),
            (record.GetStructuredStateValue("MessageId"), record.GetStructuredStateValue("MessageType"), record.GetStructuredStateValue("Tenant"),
                record.GetStructuredStateValue("MessageFlags")));
        _ = signal.Received(1).NotifyAsync(DispatchTopic.Inbox, Ct);
    }

    [Fact]
    public async Task AcceptAsync_StoredEvent_NotifiesTheInboxTopic()
    {
        // Arrange
        var signal = Substitute.For<IDispatchSignal>();
        await using var provider = _doubles.Build(_time, more: b => b.UseDispatchSignal(_ => signal));

        // Act
        await AcceptAsync(provider, new TestEvent("text"), AContext());

        // Assert
        Assert.Equal([DispatchTopic.Inbox], NotifiedTopics(signal));
    }

    [Fact]
    public async Task AcceptAsync_InboxStoreError_NotifiesNoTopic()
    {
        // Arrange
        _doubles.Inbox(TenantKey.None).AddAsync(default!, Ct).ReturnsForAnyArgs(ValueTask.FromResult<Failure?>(new Failure(FailureTypes.Unavailable)));
        var signal = Substitute.For<IDispatchSignal>();
        await using var provider = _doubles.Build(_time, more: b => b.UseDispatchSignal(_ => signal));

        // Act
        await AcceptAsync(provider, new TestEvent("text"), AContext());

        // Assert
        Assert.Empty(NotifiedTopics(signal));
    }

    private static DispatchTopic[] NotifiedTopics(IDispatchSignal signal) =>
        [.. signal.ReceivedCalls()
            .Where(static call => call.GetMethodInfo().Name == nameof(IDispatchSignal.NotifyAsync))
            .Select(static call => (DispatchTopic)call.GetArguments()[0]!)];
}
