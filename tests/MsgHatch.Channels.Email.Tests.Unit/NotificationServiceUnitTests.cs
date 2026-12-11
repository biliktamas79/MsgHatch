using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Outbox;
using MsgHatch.Domain.Pipeline;
using MsgHatch.Domain.Routing;
using MsgHatch.Channels.Email.DependencyInjection;
using MsgHatch.Templates;
using MsgHatch.Channels.Email.Tests.Unit.TestTypes;
using NSubstitute;
using MsgHatch.Templates.Tests.Unit.TestTypes;
using static MsgHatch.Channels.Email.Tests.Unit.TestTypes.TestAddresses;

namespace MsgHatch.Channels.Email.Tests.Unit;

/// <summary>The email registration through <see cref="INotificationService.ProcessAsync{TEvent}"/>: steps 3 to 5 of section 4.8 for email.</summary>
public sealed class NotificationServiceUnitTests
{
    private static readonly TenantId _tenant = new("t1");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ProcessAsync_InMemoryStoresEmbeddedTemplatesAndATestRouter_StoresARenderedEmailForEachRouteInTheInMemoryOutbox()
    {
        // Arrange
        const string type = "OrderShipped";
        const string emailName = "OrderShippedEmail";
        var services = TestHost.CreateServices();
        services.AddMsgHatchWithStores().UseTestTemplates()
            .AddTestEvent(static m => m.WithPayload<OrderEmail, TestOrderLoader>(static p => p.AsEmail(emailName)), name: type);
        await using var provider = services.Build();

        // Act
        var result = await ProcessAsync(provider, new MessageContext(Guid.NewGuid(), _tenant, MessageFlags.None));

        // Assert
        Assert.Equal(2, result.Value.Stored);
        Assert.Equal(
            [
                ((TenantId?)_tenant, new MessageType(type), new DeliveryTarget(DeliveryTargetKind.User, "u1"), $"Email:{emailName}",
                    (RouteTrace?)new TestTrace("TestRouter"), EmailValue.Of(new EmailMessage
                    {
                        To = [An("client1@example.com")],
                        Subject = "Order 3 for u1",
                        HtmlBody = "<p>Total: 1234.5</p>",
                        TextBody = "Total: 1234.5",
                    })),
                (_tenant, new MessageType(type), new DeliveryTarget(DeliveryTargetKind.User, "u2"), $"Email:{emailName}",
                    new TestTrace("TestRouter"), EmailValue.Of(new EmailMessage
                    {
                        To = [An("client2@example.com")],
                        Subject = "u2 rendelése: 3",
                        HtmlBody = "<p>Összeg: 1234,5</p>",
                        TextBody = null,
                    })),
            ],
            provider.GetRequiredService<InMemoryOutboxStore>().GetMessages()
                .Select(static message => (message.Tenant, message.Type, message.Target, message.ContentType, message.Trace, EmailValue.Of(((OutgoingMessage<EmailMessage>)message).Envelope))));
    }

    [Fact]
    public async Task ProcessAsync_EmailWithNoRetryConfiguration_StoresEmailsWithNoExpiry()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatchWithStores().UseTestTemplates()
            .AddTestEvent(static m => m.WithPayload<OrderEmail, TestOrderLoader>(static p => p.AsEmail("OrderShippedEmail")), name: "OrderShipped");
        await using var provider = services.Build();

        // Act
        await ProcessAsync(provider, new MessageContext(Guid.NewGuid(), Tenant: null, MessageFlags.None));

        // Assert
        Assert.Equal([(DateTime?)null, null], provider.GetRequiredService<InMemoryOutboxStore>().GetMessages().Select(static message => message.Delivery.ExpiresAtUtc));
    }

    [Fact]
    public async Task ProcessAsync_EventOfATenant_PreparesOneTemplateForEachGroupWithTheEngineOfItsKey()
    {
        // Arrange
        var prepares = new List<(TenantKey Key, string Language)>();
        var services = TestHost.CreateServices();
        services.AddMsgHatchWithStores()
            .AddTestEvent(m => m.WithPayload<OrderEmail, TestOrderLoader>(p => p.AsEmail("OrderShippedEmail", new TestEngineFactory((_, key) => AnEngineRecordingTo(prepares, key)))));
        await using var provider = services.Build();

        // Act
        await ProcessAsync(provider, new MessageContext(Guid.NewGuid(), _tenant, MessageFlags.None));

        // Assert
        Assert.Equal([(TenantKey.For(_tenant), "en"), (TenantKey.For(_tenant), "hu")], prepares);
    }

    private static ITemplateEngine<OrderEmail> AnEngineRecordingTo(List<(TenantKey Key, string Language)> prepares, TenantKey key)
    {
        var engine = Substitute.For<ITemplateEngine<OrderEmail>>();
        engine.PrepareAsync(default, Ct).ReturnsForAnyArgs(call =>
        {
            prepares.Add((key, call.ArgAt<TemplateRequest>(0).Language));
            return ValueTask.FromResult<FailureOr<ITemplate<OrderEmail>>>(new Failure(FailureTypes.NotFound));
        });
        return engine;
    }

    private static async Task<FailureOr<NotificationResult>> ProcessAsync(IServiceProvider provider, MessageContext context)
    {
        await using var scope = provider.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<INotificationService>().ProcessAsync(new TestEvent("1001"), context, Ct);
    }
}
