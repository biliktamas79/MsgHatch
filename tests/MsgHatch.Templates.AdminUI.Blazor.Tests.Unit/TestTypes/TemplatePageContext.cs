using Bunit;
using Bunit.TestDoubles;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using MsgHatch.Domain.Identity;
using MsgHatch.Templates.AdminUI.Blazor.DependencyInjection;
using MsgHatch.Templates.Management;
using NSubstitute;

namespace MsgHatch.Templates.AdminUI.Blazor.Tests.Unit.TestTypes;

public abstract class TemplatePageContext : BunitContext
{
    private RendererInfo _rendererInfo = new("Server", isInteractive: true);

    protected TemplatePageContext()
    {
        JSInterop.SetupModule("./_content/MsgHatch.AdminUI.Blazor/adminDialog.js").Mode = JSRuntimeMode.Loose;
        Caller = AddAuthorization();
        Caller.SetAuthorized("admin");
        Caller.SetPolicies("MsgHatchAdmin");
        Services.AddKeyedSingleton(TenantKey.None, Queries);
        Services.AddKeyedSingleton(TenantKey.None, Commands);
        Services.AddSingleton<TimeProvider>(Clock);
        Services.AddMsgHatchTemplatesAdminUI();
        Services.AddSingleton(EditorSettings);
        Queries.PreviewTemplateAsync(default, default!, default).ReturnsForAnyArgs(TemplateTestData.Ok<IReadOnlyList<TemplatePreview>>([]));
    }

    /// <summary>
    /// The caller of the pages: signed in, and admitted by the policy of the admin pages (D486). A test of a refused caller
    /// calls <c>Caller.SetPolicies()</c>.
    /// </summary>
    protected BunitAuthorizationContext Caller { get; }

    protected FakeTimeProvider Clock { get; } = new(new DateTimeOffset(2030, 1, 1, 0, 0, 0, TimeSpan.Zero));

    protected TestEditorSettings EditorSettings { get; } = new();

    protected ITemplateQueries Queries { get; } = Substitute.For<ITemplateQueries>();

    protected ITemplateCommands Commands { get; } = Substitute.For<ITemplateCommands>();

    protected NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

    /// <summary>The count of the calls of the doubled APIs of the pages.</summary>
    protected int ApiCalls => Queries.ReceivedCalls().Count() + Commands.ReceivedCalls().Count();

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
