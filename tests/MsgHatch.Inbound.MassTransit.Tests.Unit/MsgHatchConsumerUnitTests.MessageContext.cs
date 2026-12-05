using MassTransit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Pipeline;
using MsgHatch.Domain.Tests.Unit.TestTypes;
using MsgHatch.Inbound.MassTransit.DependencyInjection;
using MsgHatch.Inbound.MassTransit.Tests.Unit.TestTypes;
using NSubstitute;
using MessageContext = MsgHatch.Domain.Delivery.MessageContext;

namespace MsgHatch.Inbound.MassTransit.Tests.Unit;

/// <summary>The message context of a MassTransit message: the message id, the tenant, and the test flag (D419, D422).</summary>
public sealed partial class MsgHatchConsumerUnitTests
{
    private const string _tenantHeader = "msghatch-tenant";
    private const string _testHeader = "msghatch-test";

    public static TheoryData<string?, string?> TenantRows => new()
    {
        { null, null },
        { "north", "north" },
    };

    public static TheoryData<string?, MessageFlags> TestFlagRows => new()
    {
        { null, MessageFlags.None },
        { "true", MessageFlags.Test },
        { "TRUE", MessageFlags.Test },
        { "false", MessageFlags.None },
    };

    public static TheoryData<string, string> InvalidHeaderRows => new()
    {
        { _tenantHeader, "" },
        { _testHeader, "yes" },
    };

    [Theory]
    [MemberData(nameof(TenantRows))]
    public async Task MsgHatchConsumer_TenantHeader_GivesTheTenantOfTheMessageContext(string? header, string? expectedTenant)
    {
        // Arrange
        var notifications = Substitute.For<INotificationService>();
        notifications.Processes<OrderPlaced>(InboundTestHost.Stored);
        await using var provider = OrdersHost(notifications, static (context, e) => e.MsgHatchConsumer<OrderPlaced>(context));
        var harness = await StartedHarness(provider);
        var messageId = NewId.NextGuid();
        TenantId? tenant = expectedTenant is null ? null : TenantId.Create(expectedTenant).Value;

        // Act
        await harness.PublishWithHeader(new OrderPlaced(), messageId, _tenantHeader, header, Ct);

        // Assert
        Assert.True(await harness.Consumed.Any<OrderPlaced>(Ct));
        await notifications.Received(1).ProcessAsync(Arg.Any<OrderPlaced>(), new MessageContext(messageId, tenant), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task MsgHatchConsumer_TenantFunctionAndHeader_TakesTheTenantFromTheFunction()
    {
        // Arrange
        var west = TenantId.Create("west").Value;
        var notifications = Substitute.For<INotificationService>();
        notifications.Processes<OrderPlaced>(InboundTestHost.Stored);
        var services = TestHost.CreateServices();
        services.AddMsgHatch()
            .AddMessage("OrderPlaced", 1, InboundJsonContext.Default.OrderPlaced, m => m.WithMassTransitTenant(_ => west))
            .UseMassTransitInbound();
        services.AddTestBus(static (context, e) => e.MsgHatchConsumer<OrderPlaced>(context));
        services.ReplaceNotifications(notifications);
        await using var provider = services.Build();
        var harness = await StartedHarness(provider);
        var messageId = NewId.NextGuid();

        // Act
        await harness.PublishWithHeader(new OrderPlaced(), messageId, _tenantHeader, "north", Ct);

        // Assert
        Assert.True(await harness.Consumed.Any<OrderPlaced>(Ct));
        await notifications.Received(1).ProcessAsync(Arg.Any<OrderPlaced>(), new MessageContext(messageId, west), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task WithMassTransitTenant_SecondCall_ReplacesTheFunction()
    {
        // Arrange
        var east = TenantId.Create("east").Value;
        var notifications = Substitute.For<INotificationService>();
        notifications.Processes<OrderPlaced>(InboundTestHost.Stored);
        var services = TestHost.CreateServices();
        services.AddMsgHatch()
            .AddMessage("OrderPlaced", 1, InboundJsonContext.Default.OrderPlaced, m => m
                .WithMassTransitTenant(static _ => TenantId.Create("west").Value)
                .WithMassTransitTenant(_ => east))
            .UseMassTransitInbound();
        services.AddTestBus(static (context, e) => e.MsgHatchConsumer<OrderPlaced>(context));
        services.ReplaceNotifications(notifications);
        await using var provider = services.Build();
        var harness = await StartedHarness(provider);
        var messageId = NewId.NextGuid();

        // Act
        await harness.Bus.Publish(new OrderPlaced(), c => c.MessageId = messageId, Ct);

        // Assert
        Assert.True(await harness.Consumed.Any<OrderPlaced>(Ct));
        await notifications.Received(1).ProcessAsync(Arg.Any<OrderPlaced>(), new MessageContext(messageId, east), Arg.Any<CancellationToken>());
    }

    [Theory]
    [MemberData(nameof(TestFlagRows))]
    public async Task MsgHatchConsumer_TestHeader_GivesTheFlagsOfTheMessageContext(string? header, MessageFlags expectedFlags)
    {
        // Arrange
        var notifications = Substitute.For<INotificationService>();
        notifications.Processes<OrderPlaced>(InboundTestHost.Stored);
        await using var provider = OrdersHost(notifications, static (context, e) => e.MsgHatchConsumer<OrderPlaced>(context));
        var harness = await StartedHarness(provider);
        var messageId = NewId.NextGuid();

        // Act
        await harness.PublishWithHeader(new OrderPlaced(), messageId, _testHeader, header, Ct);

        // Assert
        Assert.True(await harness.Consumed.Any<OrderPlaced>(Ct));
        await notifications.Received(1).ProcessAsync(Arg.Any<OrderPlaced>(), new MessageContext(messageId, null, expectedFlags), Arg.Any<CancellationToken>());
    }

    [Theory]
    [MemberData(nameof(InvalidHeaderRows))]
    public async Task MsgHatchConsumer_InvalidHeader_CallsNothingMovesTheMessageAndLogsHeaderInvalid(string header, string value)
    {
        // Arrange
        var notifications = Substitute.For<INotificationService>();
        await using var provider = OrdersHost(notifications, static (context, e) => e.MsgHatchConsumer<OrderPlaced>(context));
        var harness = await StartedHarness(provider);
        var messageId = NewId.NextGuid();

        // Act
        await harness.PublishWithHeader(new OrderPlaced(), messageId, header, value, Ct); // a value that is not valid

        // Assert
        Assert.Equal(messageId, await provider.MessageIdInTheErrorQueue(Ct));
        await notifications.DidNotReceive().ProcessAsync(Arg.Any<OrderPlaced>(), Arg.Any<MessageContext>(), Arg.Any<CancellationToken>());
        var record = Assert.Single(provider.LogRecords(), static r => r.Id.Id == 3601);
        Assert.Equal((LogLevel.Error, header, messageId.ToString()), (record.Level, record.GetStructuredStateValue("Header"), record.GetStructuredStateValue("MessageId")));
    }

    [Fact]
    public async Task MsgHatchConsumer_MessageWithNoId_CallsNothingMovesTheMessageAndLogsMessageIdMissing()
    {
        // Arrange
        var notifications = Substitute.For<INotificationService>();
        await using var provider = OrdersHost(notifications, static (context, e) => e.MsgHatchConsumer<OrderPlaced>(context));
        var harness = await StartedHarness(provider);
        var endpoint = await harness.Bus.GetSendEndpoint(new Uri($"queue:{InboundTestHost.Queue}"));

        // Act
        await endpoint.Send(new OrderPlaced(), static c => c.MessageId = null, Ct); // no message id

        // Assert
        Assert.Null(await provider.MessageIdInTheErrorQueue(Ct));
        await notifications.DidNotReceive().ProcessAsync(Arg.Any<OrderPlaced>(), Arg.Any<MessageContext>(), Arg.Any<CancellationToken>());
        var record = Assert.Single(provider.LogRecords(), static r => r.Id.Id == 3600);
        Assert.Equal((LogLevel.Error, nameof(OrderPlaced)), (record.Level, record.GetStructuredStateValue("EventType")));
    }
}
