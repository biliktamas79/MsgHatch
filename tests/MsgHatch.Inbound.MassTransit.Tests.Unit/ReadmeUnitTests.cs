using MassTransit;
using MassTransit.Testing;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Pipeline;
using MsgHatch.Domain.Tests.Unit.TestTypes;
using MsgHatch.Inbound.MassTransit.DependencyInjection;
using MsgHatch.Inbound.MassTransit.Tests.Unit.TestTypes;
using MsgHatch.Tests.Shared;
using NSubstitute;
using MessageContext = MsgHatch.Domain.Delivery.MessageContext;

namespace MsgHatch.Inbound.MassTransit.Tests.Unit;

/// <summary>The examples of the README of the package run as tests, and the README check compares them (D311).</summary>
public sealed class ReadmeUnitTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void Readme_Snippets_EqualTheirSources() => ReadmeCheck.AssertSnippets();

    [Fact]
    public void Readme_OptionsTables_NameEachOption() => ReadmeCheck.AssertOptionsTables(typeof(MassTransitInboundOptions));

    [Fact]
    public async Task UseMassTransitInbound_SettingsOfTheReadme_BindTheModeProcess()
    {
        // Arrange
        var services = TestHost.CreateServices(configuration: ReadmeCheck.ReadSettings("options.json"));

        // Act
        #region readme:setup
        services.AddMsgHatch()
            .UseMassTransitInbound();
        #endregion
        await using var provider = services.Build();

        // Assert
        Assert.Equal(MassTransitInboundMode.Process, provider.InboundOptions().Mode);
    }

    [Fact]
    public async Task WithMassTransitTenant_FunctionOfTheReadme_GivesTheTenantOfTheEvent()
    {
        // Arrange
        var notifications = Substitute.For<INotificationService>();
        notifications.Processes<OrderPlaced>(InboundTestHost.Stored);
        var services = TestHost.CreateServices();
        #region readme:tenant
        services.AddMsgHatch()
            .AddMessage("OrderPlaced", 1, InboundJsonContext.Default.OrderPlaced, m => m
                .WithMassTransitTenant(static e => e.Tenant is null ? null : TenantId.Create(e.Tenant).Value))
            .UseMassTransitInbound();
        #endregion
        services.AddTestBus(static (context, e) => e.MsgHatchConsumer<OrderPlaced>(context));
        services.ReplaceNotifications(notifications);
        await using var provider = services.Build();
        var harness = provider.Harness();
        await harness.Start();
        var messageId = NewId.NextGuid();

        // Act
        await harness.Bus.Publish(new OrderPlaced { OrderId = "o-1", Tenant = "north" }, c => c.MessageId = messageId, Ct);

        // Assert
        Assert.True(await harness.Consumed.Any<OrderPlaced>(Ct));
        await notifications.Received(1).ProcessAsync(
            Arg.Any<OrderPlaced>(), new MessageContext(messageId, TenantId.Create("north").Value), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task MsgHatchConsumer_EndpointsOfTheReadme_GiveBothMessageTypesToMsgHatch()
    {
        // Arrange
        var notifications = Substitute.For<INotificationService>();
        notifications.Processes<OrderPlaced>(InboundTestHost.Stored);
        notifications.Processes<OrderShipped>(InboundTestHost.Stored);
        var services = TestHost.CreateServices();
        services.AddMsgHatch().AddOrderMessages().UseMassTransitInbound();
        services.AddMassTransitTestHarness(static x => x.UsingInMemory(static (context, bus) =>
        {
            #region readme:endpoints
            bus.ReceiveEndpoint("orders", e =>
            {
                e.MsgHatchConsumer<OrderPlaced>(context);
                e.MsgHatchConsumer<OrderShipped>(context);
            });
            #endregion
        }));
        services.ReplaceNotifications(notifications);
        await using var provider = services.Build();
        var harness = provider.Harness();
        await harness.Start();

        // Act
        await harness.Bus.Publish(new OrderPlaced { OrderId = "o-1" }, Ct);
        await harness.Bus.Publish(new OrderShipped { OrderId = "o-2" }, Ct);

        // Assert
        Assert.True(await harness.Consumed.Any<OrderShipped>(Ct));
        Assert.True(await harness.Consumed.Any<OrderPlaced>(Ct));
        await notifications.Received(1).ProcessAsync(Arg.Any<OrderPlaced>(), Arg.Any<MessageContext>(), Arg.Any<CancellationToken>());
        await notifications.Received(1).ProcessAsync(Arg.Any<OrderShipped>(), Arg.Any<MessageContext>(), Arg.Any<CancellationToken>());
    }
}
