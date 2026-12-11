using Bunit;
using Bunit.TestDoubles;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using MsgHatch.AdminUI.Blazor.DependencyInjection;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;
using MsgHatch.Domain.Routing;
using NSubstitute;

namespace MsgHatch.AdminUI.Blazor.Tests.Unit.TestTypes;

/// <summary>
/// The bUnit context of the registry pages: <see cref="IRegistryQueries"/> of <see cref="TenantKey.None"/> is a substitute
/// that gives the channels Email, Sms, and Fax, and the message types Requests on Email and Sms, Notices on Email (disabled),
/// and Invoices on Email (disabled on Email). <see cref="IRegistryCommands"/> of <see cref="TenantKey.None"/> is a
/// substitute too. <see cref="IDeliveryQueries"/> of <see cref="TenantKey.None"/> is a substitute that gives an empty page of
/// the outbox and of the inbox, and <see cref="IDeliveryCommands"/> is a substitute too, for the delivery pages.
/// <see cref="ITenantQueries"/> and <see cref="ITenantCommands"/> of <see cref="TenantKey.None"/> are substitutes, for the tenant pages. The pages
/// render as in an interactive render on the server. The module of the dialogs answers each call (I-8).
/// </summary>
public abstract class RegistryPageContext : BunitContext
{
    public static readonly ChannelId Email = new("Email");
    public static readonly ChannelId Sms = new("Sms");
    public static readonly ChannelId Fax = new("Fax");

    private RendererInfo _rendererInfo = new("Server", isInteractive: true);

    protected RegistryPageContext()
    {
        JSInterop.SetupModule("./_content/MsgHatch.AdminUI.Blazor/adminDialog.js").Mode = JSRuntimeMode.Loose;
        Caller = AddAuthorization();
        Caller.SetAuthorized("admin");
        Caller.SetPolicies("MsgHatchAdmin");
        Queries.GetChannelsAsync(Arg.Any<CancellationToken>()).Returns(Ok(Channels));
        Queries.GetMessageTypesAsync(Arg.Any<CancellationToken>()).Returns(Ok(MessageTypes));
        Queries.GetChannelHistoryAsync(default, Arg.Any<CancellationToken>()).ReturnsForAnyArgs(Ok<IReadOnlyList<ChannelState>>([]));
        Services.AddKeyedSingleton(TenantKey.None, Queries);
        Services.AddKeyedSingleton(TenantKey.None, Commands);
        DeliveryQueries.GetOutgoingMessagesAsync(default!, Arg.Any<CancellationToken>()).ReturnsForAnyArgs(Ok(new MessagePage<OutgoingMessageSummary>([], null)));
        DeliveryQueries.GetReceivedMessagesAsync(default!, Arg.Any<CancellationToken>()).ReturnsForAnyArgs(Ok(new MessagePage<ReceivedMessageSummary>([], null)));
        DeliveryQueries.GetChannelsAsync(Arg.Any<CancellationToken>()).Returns(Ok<IReadOnlyList<ChannelStatus>>([]));
        Services.AddKeyedSingleton(TenantKey.None, DeliveryQueries);
        Services.AddKeyedSingleton(TenantKey.None, DeliveryCommands);
        Services.AddKeyedSingleton(TenantKey.None, TenantQueries);
        Services.AddKeyedSingleton(TenantKey.None, TenantCommands);
        Services.AddSingleton<TimeProvider>(Time);
        Services.AddMsgHatchAdminUI();
    }

    public static IReadOnlyList<RegistryChannel> Channels { get; } =
    [
        new()
        {
            Id = Email,
            Name = "Email channel",
            Description = "Sends emails",
            Features = ChannelFeatures.Languages | ChannelFeatures.RichText,
            Enabled = true,
            Revision = 2,
        },
        new() { Id = Sms, Name = "Text messages", Description = null, Features = ChannelFeatures.None, Enabled = false, Revision = 0 },
        new() { Id = Fax, Name = "Fax", Description = null, Features = ChannelFeatures.GroupDelivery, Enabled = true, Revision = 0 },
    ];

    public static IReadOnlyList<RegistryMessageType> MessageTypes { get; } =
    [
        new()
        {
            Type = new MessageType("Requests"),
            DisplayName = "Requests of a client",
            Description = null,
            Channels = [Email, Sms],
            Enabled = true,
            DisabledChannels = [],
            Revision = 0,
        },
        new()
        {
            Type = new MessageType("Notices"),
            DisplayName = null,
            Description = null,
            Channels = [Email],
            Enabled = false,
            DisabledChannels = [],
            Revision = 1,
        },
        new()
        {
            Type = new MessageType("Invoices"),
            DisplayName = "Invoices",
            Description = null,
            Channels = [Email],
            Enabled = true,
            DisabledChannels = [Email],
            Revision = 3,
        },
    ];

    /// <summary>
    /// The caller of the pages: signed in, and admitted by the policy of the admin pages (D486). A test of a refused caller
    /// calls <c>Caller.SetPolicies()</c>.
    /// </summary>
    protected BunitAuthorizationContext Caller { get; }

    protected IRegistryQueries Queries { get; } = Substitute.For<IRegistryQueries>();

    protected IRegistryCommands Commands { get; } = Substitute.For<IRegistryCommands>();

    protected IDeliveryQueries DeliveryQueries { get; } = Substitute.For<IDeliveryQueries>();

    protected IDeliveryCommands DeliveryCommands { get; } = Substitute.For<IDeliveryCommands>();

    protected ITenantQueries TenantQueries { get; } = Substitute.For<ITenantQueries>();

    protected ITenantCommands TenantCommands { get; } = Substitute.For<ITenantCommands>();

    protected NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

    /// <summary>The count of the calls of the doubled APIs of the pages.</summary>
    protected int ApiCalls =>
        Queries.ReceivedCalls().Count() + Commands.ReceivedCalls().Count() + DeliveryQueries.ReceivedCalls().Count() + DeliveryCommands.ReceivedCalls().Count()
        + TenantQueries.ReceivedCalls().Count() + TenantCommands.ReceivedCalls().Count();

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

    /// <summary>The clock of the pages, at 2030-01-01T00:00:00Z.</summary>
    protected FakeTimeProvider Time { get; } = new(new DateTimeOffset(2030, 1, 1, 0, 0, 0, TimeSpan.Zero));

    protected DateTime Now => Time.GetUtcNow().UtcDateTime;

    /// <summary>The text of an element with each run of white space as one space.</summary>
    protected static string SpacedTextOf(AngleSharp.Dom.IElement element) =>
        string.Join(' ', element.TextContent.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    protected static ValueTask<FailureOr<T>> Ok<T>(T value) => ValueTask.FromResult(FailureOr<T>.ForValue(value));

    protected static ValueTask<FailureOr<T>> Fail<T>(FailureType type) => ValueTask.FromResult(FailureOr<T>.ForFailure(new Failure(type)));
}
