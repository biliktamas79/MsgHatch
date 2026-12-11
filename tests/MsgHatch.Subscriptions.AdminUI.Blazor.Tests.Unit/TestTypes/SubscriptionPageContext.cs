using Bunit;
using Bunit.TestDoubles;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Persistence;
using MsgHatch.Subscriptions.AdminUI.Blazor.DependencyInjection;
using MsgHatch.Subscriptions.Management;
using MsgHatch.Subscriptions.Verification;
using NSubstitute;
using static MsgHatch.Subscriptions.AdminUI.Blazor.Tests.Unit.TestTypes.SubscriptionTestData;

namespace MsgHatch.Subscriptions.AdminUI.Blazor.Tests.Unit.TestTypes;

public abstract class SubscriptionPageContext : BunitContext
{
    private RendererInfo _rendererInfo = new("Server", isInteractive: true);

    protected SubscriptionPageContext()
    {
        JSInterop.SetupModule("./_content/MsgHatch.AdminUI.Blazor/adminDialog.js").Mode = JSRuntimeMode.Loose;
        Caller = AddAuthorization();
        Caller.SetAuthorized("admin");
        Caller.SetPolicies("MsgHatchAdmin");
        Registry.Entries.Returns([FaxSettingsEntry]);
        Queries.GetChannelsAsync(Arg.Any<CancellationToken>()).Returns(Ok(Channels));
        Queries.GetMessageTypesAsync(new MessageTypeQuery {  }, Arg.Any<CancellationToken>())
            .Returns(Ok<IReadOnlyList<MessageTypeState>>([new MessageTypeState(Requests, [Fax, Pager], []), new MessageTypeState(Notices, [Pager], [])]));
        Services.AddKeyedSingleton(TenantKey.None, Queries);
        Services.AddKeyedSingleton(TenantKey.None, Commands);
        Services.AddKeyedSingleton(TenantKey.None, Verifier);
        Services.AddSingleton(Registry);
        Services.AddMsgHatchSubscriptionsAdminUI();
    }

    /// <summary>
    /// The caller of the pages: signed in, and admitted by the policy of the admin pages (D486). A test of a refused caller
    /// calls <c>Caller.SetPolicies()</c>.
    /// </summary>
    protected BunitAuthorizationContext Caller { get; }

    protected ISubscriptionQueries Queries { get; } = Substitute.For<ISubscriptionQueries>();

    protected ISubscriptionCommands Commands { get; } = Substitute.For<ISubscriptionCommands>();

    protected IRoutingVerifier Verifier { get; } = Substitute.For<IRoutingVerifier>();

    protected IContentTypeRegistry Registry { get; } = Substitute.For<IContentTypeRegistry>();

    protected NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

    /// <summary>The count of the calls of the doubled APIs of the pages.</summary>
    protected int ApiCalls => Queries.ReceivedCalls().Count() + Commands.ReceivedCalls().Count() + Verifier.ReceivedCalls().Count();

    /// <summary>Renders the next pages as a prerender does: a static render, which is not interactive (I-9).</summary>
    protected void Prerender() => _rendererInfo = new RendererInfo("Static", isInteractive: false);

    /// <summary>
    /// Renders with the renderer info of the test: an interactive render on the server, or a static render after
    /// <see cref="Prerender"/>. The info is set at the render, because the set builds the services, so a test adds its
    /// services before the render.
    /// </summary>
    public override IRenderedComponent<TComponent> Render<TComponent>(Action<ComponentParameterCollectionBuilder<TComponent>>? parameterBuilder = null)
    {
        SetRendererInfo(_rendererInfo);
        return base.Render(parameterBuilder);
    }
}
