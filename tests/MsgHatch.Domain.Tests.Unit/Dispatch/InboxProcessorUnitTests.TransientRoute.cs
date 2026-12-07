using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Inbox;
using MsgHatch.Domain.Outbox;
using MsgHatch.Domain.Pipeline;
using MsgHatch.Domain.Routing;
using MsgHatch.Domain.Tests.Unit.TestTypes;
using NSubstitute;
using static MsgHatch.Domain.Tests.Unit.TestTypes.TestRoutes;

namespace MsgHatch.Domain.Tests.Unit.Dispatch;

/// <summary>The inbox message of an event with a transient error of one route, whose other routes the pipeline stored (D505).</summary>
public sealed partial class InboxProcessorUnitTests
{
    [Fact]
    public async Task ProcessPendingAsync_LastTryWithATransientErrorOfOneRoute_FailsTheInboxMessageAndKeepsTheTwoOutgoingMessages()
    {
        // Arrange
        await using var provider = BuildWithATransientErrorOfTheSecondOfThreeRoutes();
        var message = await AddAsync(provider, AMessage(maxTryCount: 1)); // the first try is the last try

        // Act
        var summary = await provider.GetRequiredService<IInboxProcessor>().ProcessPendingAsync(10, Ct);

        // Assert
        var delivery = Stored(provider, message).Delivery;
        Assert.Equal(
            (new DispatchSummary(1, 0, 0, 1), DeliveryStatus.Failed, 1, true),
            (summary.Value, delivery.Status, delivery.TryCount, delivery.LastError?.StartsWith("Unavailable", StringComparison.Ordinal)));
        Assert.Equal(
            ["u1", "u3"],
            provider.GetRequiredService<InMemoryOutboxStore>().GetMessages().Select(static m => m.Target.Id).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task ProcessPendingAsync_FirstOfEightTriesWithATransientErrorOfOneRoute_RetriesTheInboxMessageAndKeepsTheTwoOutgoingMessages()
    {
        // Arrange
        await using var provider = BuildWithATransientErrorOfTheSecondOfThreeRoutes();
        var message = await AddAsync(provider, AMessage(maxTryCount: 8));

        // Act
        var summary = await provider.GetRequiredService<IInboxProcessor>().ProcessPendingAsync(10, Ct);

        // Assert
        var delivery = Stored(provider, message).Delivery;
        Assert.Equal(
            (new DispatchSummary(1, 0, 1, 0), DeliveryStatus.Pending, 1, true),
            (summary.Value, delivery.Status, delivery.TryCount, delivery.NextTryAtUtc > _time.UtcNow));
        Assert.Equal(
            ["u1", "u3"],
            provider.GetRequiredService<InMemoryOutboxStore>().GetMessages().Select(static m => m.Target.Id).Order(StringComparer.Ordinal));
    }

    private ServiceProvider BuildWithATransientErrorOfTheSecondOfThreeRoutes()
    {
        MessageRoute[] routes = [ARoute("u1"), ARoute("u2"), ARoute("u3")];
        var composer = Substitute.For<IEnvelopeComposer<TestEvent, TestEnvelope>>();
        composer.ComposeAsync(default!, default, Ct).ReturnsForAnyArgs(ValueTask.FromResult(
            ErrorOr<IReadOnlyList<ErrorOr<TestEnvelope>>>.ForValue([new TestEnvelope("first"), new Error(Errors.Unavailable), new TestEnvelope("third")])));
        var services = TestHost.CreateServices(_time);
        services.AddMsgHatch(static o => o.EnableLogging = false)
            .AddTestChannel()
            .UseInMemoryStores()
            .AddMessage("TestEvent", 2, TestJsonContext.Default.TestEvent, m => m
                .WithRouter((_, _) => PipelineDoubles.RouterGiving<TestEvent>(() => routes))
                .AsChannel(TestChannel.Id, "TestEnvelope", 1, TestJsonContext.Default.TestEnvelope, (_, _) => composer));
        return services.Build();
    }
}
