using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Channels.Email;
using MsgHatch.Channels.Email.DependencyInjection;
using MsgHatch.Channels.Email.Tests.Unit.TestTypes;
using MsgHatch.Domain.Attachments;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Pipeline;
using MsgHatch.Templates.DependencyInjection;
using MsgHatch.Templates.Tests.Unit.TestTypes;
using NSubstitute;
using static MsgHatch.Channels.Email.Tests.Unit.TestTypes.TestRoutes;

namespace MsgHatch.Templates.Liquid.Tests.Unit;

/// <summary>The list part of the static attachments of an email with the Liquid engine (D614): a condition of Liquid selects the files of each route.</summary>
public sealed partial class LiquidTemplateEngineUnitTests
{
    [Fact]
    public async Task ComposeAsync_StaticListWithACondition_AttachesTheFileOnlyToTheEmailOfTheRouteWhoseConditionHolds_D614()
    {
        // Arrange
        var store = Substitute.For<ITemplateStore>();
        store.FindAsync(default, Ct).ReturnsForAnyArgs(static call => ValueTask.FromResult(FailureOr<TemplateSource?>.ForValue(SourceOf(call.ArgAt<TemplateLookup>(0)))));
        store.FindFileAsync(default, Ct).ReturnsForAnyArgs(
            ValueTask.FromResult(FailureOr<TemplateFile?>.ForValue(new TemplateFile(new TemplateKey("terms", 1), "%PDF"u8.ToArray()))));
        var services = TestHost.CreateServices();
        services.AddMsgHatchWithStores().UseTemplateStore(_ => store).UseInMemoryAttachmentStore()
            .AddTestEvent(static m => m.WithPayload<OrderEmail, TestOrderLoader>(static p => p.AsEmail(
                "OrderEmail", LiquidTemplates.Engine, attachments: static a => a.WithStaticAttachments())));
        await using var provider = services.Build();
        await using var scope = provider.CreateAsyncScope();
        var composer = scope.ServiceProvider.GetRequiredService<IEnvelopeComposer<TestEvent, EmailMessage>>();

        // Act
        var result = await composer.ComposeAsync(TestMessages.AReceivedMessage(new TestEvent("1001")), new[] { AnEmailRoute("u1"), AnEmailRoute("u2") }, Ct);

        // Assert
        Assert.Equal(
            ("terms.pdf", (IReadOnlyList<EmailAttachment>?)null),
            (Assert.Single(result.Value[0].Value.Attachments!).FileName, result.Value[1].Value.Attachments));
    }

    /// <summary>The parts of the email, and a list part that names <c>terms.pdf</c> only for the payload of <c>u1</c>.</summary>
    private static TemplateSource? SourceOf(TemplateLookup lookup) =>
        (lookup.Part, lookup.Kind) switch
        {
            ("subject", _) => new TemplateSource(new TemplateKey("subject", 1), "Order"),
            ("body", TemplatePartKind.Html) => new TemplateSource(new TemplateKey("body", 1), "<p>{{ Name }}</p>"),
            ("attachments", _) => new TemplateSource(new TemplateKey("attachments", 1), "{% if Name == 'u1' %}terms.pdf{% endif %}"),
            _ => null,
        };
}
