using MassTransit;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Inbox;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Outbox;
using MsgHatch.Domain.Persistence;
using MsgHatch.Domain.Pipeline;
using MsgHatch.Tests.Unit.TestTypes;
using MsgHatch.Inbound.MassTransit.DependencyInjection;
using MsgHatch.Inbound.MassTransit.Tests.Unit.TestTypes;
using NSubstitute;

namespace MsgHatch.Inbound.MassTransit.Tests.Unit;

/// <summary>
/// The consumer with the real pipeline of MsgHatch on the in-memory stores and a substitute router (D11, D418). The class
/// is in the collection of the telemetry tests, because its process spans would reach their listeners.
/// </summary>
[Collection(SequentialTelemetry.Name)]
public sealed class MsgHatchConsumerPipelineUnitTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task MsgHatchConsumer_PublishedEventWithTwoRoutes_StoresTwoOutgoingMessages()
    {
        // Arrange
        await using var provider = InboundTestHost.PipelineHost(MassTransitInboundMode.Process);
        var consumes = await provider.StartedWithWatch();
        var messageId = NewId.NextGuid();

        // Act
        await provider.Harness().Bus.Publish(new OrderPlaced { OrderId = "o-1" }, c => c.MessageId = messageId, Ct);
        var exception = await consumes.NextEndAsync(Ct);

        // Assert
        Assert.Null(exception);
        Assert.Equal([("a1", messageId), ("a2", messageId)], Outgoing(provider));
    }

    [Fact]
    public async Task MsgHatchConsumer_EventOfATenantThatTheTenantSourceDoesNotKnow_EndsWithTheExceptionOfD420AndStoresNothing_D479()
    {
        // Arrange
        var source = Substitute.For<ITenantSource>();
        source.ContainsAsync(default, Ct).ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<bool>.ForValue(false)));
        var services = TestHost.CreateServices();
        services.AddOrderPipeline(MassTransitInboundMode.Process, InboundTestHost.TwoRoutes()).UseTenantSource(_ => source);
        services.AddTestBus(static (context, e) => e.MsgHatchConsumer<OrderPlaced>(context));
        await using var provider = services.Build();
        var consumes = await provider.StartedWithWatch();

        // Act
        await provider.Harness().Bus.Publish(new OrderPlaced { OrderId = "o-9" }, static c => c.Headers.Set("msghatch-tenant", "south"), Ct);
        var exception = await consumes.NextEndAsync(Ct);

        // Assert
        Assert.IsType<InvalidOperationException>(exception);
        Assert.Empty(provider.GetRequiredService<InMemoryOutboxStore>().GetMessages());
    }

    [Fact]
    public async Task MsgHatchConsumer_EventWithATransientErrorOfOneOfTwoRoutes_StoresTheOtherRouteAndEndsWithTheExceptionOfD420_D505()
    {
        // Arrange
        var composer = Substitute.For<IEnvelopeComposer<OrderPlaced, TestEnvelope>>();
        composer.ComposeAsync(default!, default, Ct).ReturnsForAnyArgs(ValueTask.FromResult(
            FailureOr<IReadOnlyList<FailureOr<TestEnvelope>>>.ForValue([new TestEnvelope("a1"), new Failure(FailureTypes.Unavailable)])));
        var services = TestHost.CreateServices();
        services.AddOrderPipeline(MassTransitInboundMode.Process, InboundTestHost.TwoRoutes(), composer);
        services.AddTestBus(static (context, e) => e.MsgHatchConsumer<OrderPlaced>(context));
        await using var provider = services.Build();
        var consumes = await provider.StartedWithWatch();
        var messageId = NewId.NextGuid();

        // Act
        await provider.Harness().Bus.Publish(new OrderPlaced { OrderId = "o-5" }, c => c.MessageId = messageId, Ct);
        var exception = await consumes.NextEndAsync(Ct);

        // Assert
        Assert.IsType<InvalidOperationException>(exception);
        Assert.Equal([("a1", messageId)], Outgoing(provider));
    }

    [Fact]
    public async Task MsgHatchConsumer_SecondDeliveryOfTheSameMessageId_StoresNothingMore_D11()
    {
        // Arrange
        await using var provider = InboundTestHost.PipelineHost(MassTransitInboundMode.Process);
        var consumes = await provider.StartedWithWatch();
        var messageId = NewId.NextGuid();
        await provider.Harness().Bus.Publish(new OrderPlaced { OrderId = "o-2" }, c => c.MessageId = messageId, Ct);
        await consumes.NextEndAsync(Ct);
        var first = OutgoingIds(provider);

        // Act
        await provider.Harness().Bus.Publish(new OrderPlaced { OrderId = "o-2" }, c => c.MessageId = messageId, Ct);
        var exception = await consumes.NextEndAsync(Ct);

        // Assert
        Assert.Null(exception);
        Assert.Equal(2, first.Length);
        Assert.Equal(first, OutgoingIds(provider));
    }

    [Fact]
    public async Task MsgHatchConsumer_ModeAccept_AddsTheEventWithItsTenantAndTestFlagToTheInbox()
    {
        // Arrange
        await using var provider = InboundTestHost.PipelineHost(MassTransitInboundMode.Accept);
        var consumes = await provider.StartedWithWatch();
        var messageId = NewId.NextGuid();

        // Act
        await provider.Harness().Bus.Publish(new OrderPlaced { OrderId = "o-3" }, c =>
        {
            c.MessageId = messageId;
            c.Headers.Set("msghatch-tenant", "north");
            c.Headers.Set("msghatch-test", "true");
        }, Ct);
        var exception = await consumes.NextEndAsync(Ct);

        // Assert
        Assert.Null(exception);
        var received = Assert.Single(provider.GetRequiredService<InMemoryInboxStore>().GetMessages());
        Assert.Equal((messageId, "north", MessageFlags.Test), (received.Delivery.Id, received.Tenant?.Value, received.Flags));
        Assert.Empty(provider.GetRequiredService<InMemoryOutboxStore>().GetMessages());
    }

    private static (string Text, Guid SourceMessageId)[] Outgoing(IServiceProvider provider) =>
        [.. provider.GetRequiredService<InMemoryOutboxStore>().GetMessages()
            .Select(static m => (((TestEnvelope)m.Content).Text, m.SourceMessageId))
            .Order()];

    private static Guid[] OutgoingIds(IServiceProvider provider) =>
        [.. provider.GetRequiredService<InMemoryOutboxStore>().GetMessages().Select(static m => m.Delivery.Id).Order()];
}
