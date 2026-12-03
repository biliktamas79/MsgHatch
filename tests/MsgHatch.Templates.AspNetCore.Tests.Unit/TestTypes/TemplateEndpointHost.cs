using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Templates.Management;
using NSubstitute;

namespace MsgHatch.Templates.AspNetCore.Tests.Unit.TestTypes;

/// <summary>
/// A web application on a <see cref="TestServer"/> with the template endpoints, and a manager substitute for
/// <see cref="TenantKey.None"/> and for the tenant <c>t2</c>. Each substitute gives the entry of a save with the version
/// 7, the text <c>Order of {{Name}}</c> with the version 5 for a read, two entries for a list, no error for a delete, one part
/// with two engines, and two issues for a check. Each request has the caller <see cref="CallerName"/>, and with no
/// options a <c>tenantId</c> gives 403 (D369). With <c>onKestrel</c>, the application listens on a free port of
/// <c>127.0.0.1</c> instead, because only Kestrel applies the body size limit of a route (H-9).
/// </summary>
public sealed class TemplateEndpointHost : IAsyncDisposable
{
    public const string CallerName = "editor";

    public static readonly TenantId T2 = new("t2");

    private readonly WebApplication _app;

    private TemplateEndpointHost(WebApplication app, ITemplateManagement manager, ITemplateManagement t2Manager, HttpClient client)
    {
        _app = app;
        Manager = manager;
        T2Manager = t2Manager;
        Client = client;
    }

    /// <summary>The manager of <see cref="TenantKey.None"/>.</summary>
    public ITemplateManagement Manager { get; }

    /// <summary>The manager of the tenant <see cref="T2"/>.</summary>
    public ITemplateManagement T2Manager { get; }

    public HttpClient Client { get; }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>The access rule of a host that lets each caller use each tenant.</summary>
    public static void AllowEachTenant(TemplateEndpointOptions options) => options.CanAccess = static (_, _, _) => ValueTask.FromResult(true);

    public static async Task<TemplateEndpointHost> StartAsync(
        Action<TemplateEndpointOptions>? configure = null, Action<IServiceCollection>? services = null, bool onKestrel = false)
    {
        var builder = WebApplication.CreateSlimBuilder();
        if (onKestrel)
        {
            builder.WebHost.UseUrls("http://127.0.0.1:0");
        }
        else
        {
            builder.WebHost.UseTestServer();
        }

        var manager = AManager();
        var t2Manager = AManager();
        AddBoth(builder.Services, TenantKey.None, manager);
        AddBoth(builder.Services, TenantKey.For(T2), t2Manager);
        services?.Invoke(builder.Services);
        var app = builder.Build();
        app.Use(static (context, next) =>
        {
            context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, CallerName)], "Test"));
            return next(context);
        });
        app.MapMsgHatchTemplates(configure: configure);
        await app.StartAsync(Ct);
        var client = onKestrel ? new HttpClient { BaseAddress = new Uri(app.Urls.Single()) } : app.GetTestClient();
        return new TemplateEndpointHost(app, manager, t2Manager, client);
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _app.StopAsync(Ct);
        await _app.DisposeAsync();
    }

    private static void AddBoth(IServiceCollection services, TenantKey key, ITemplateManagement management)
    {
        services.AddKeyedSingleton<ITemplateQueries>(key, management);
        services.AddKeyedSingleton<ITemplateCommands>(key, management);
    }

    private static ITemplateManagement AManager()
    {
        var manager = Substitute.For<ITemplateManagement>();
        manager.SaveTemplateAsync(default, default!, default, default).ReturnsForAnyArgs(static call =>
            ValueTask.FromResult(ErrorOr<TemplateEntry>.ForValue(new TemplateEntry(call.ArgAt<TemplateLookup>(0), 7))));
        manager.GetTemplateAsync(default, default).ReturnsForAnyArgs(
            ValueTask.FromResult(ErrorOr<TemplateSource>.ForValue(new TemplateSource(new TemplateKey("C:\\host\\templates\\A.en.subject.txt", 5), "Order of {{Name}}"))));
        manager.GetTemplatesAsync(default!, default).ReturnsForAnyArgs(ValueTask.FromResult(ErrorOr<IReadOnlyList<TemplateEntry>>.ForValue(
        [
            new TemplateEntry(new TemplateLookup(new MessageType("A"), "en", Scope: null, "subject", TemplatePartKind.PlainText), 5) { VersionText = "Version five" },
            new TemplateEntry(new TemplateLookup(new MessageType("A"), "hu", "42", "body", TemplatePartKind.Html), 6),
        ])));
        manager.DeleteTemplateAsync(default, default).ReturnsForAnyArgs(ValueTask.FromResult<Error?>(null));
        manager.GetTemplatePartsAsync(default, default).ReturnsForAnyArgs(ValueTask.FromResult(ErrorOr<IReadOnlyList<TemplatePartInfo>>.ForValue(
            [new TemplatePartInfo(new MessageType("A"), new TemplatePart("subject", TemplatePartKind.PlainText), ["placeholder", "liquid"], HasSample: true)])));
        manager.CheckTemplateAsync(default, default!, default).ReturnsForAnyArgs(ValueTask.FromResult(ErrorOr<IReadOnlyList<TemplateIssue>>.ForValue(
            [new TemplateIssue("An issue.", 2, 5), new TemplateIssue("Another issue.", Line: null, Column: null)])));
        manager.PreviewTemplateAsync(default, default!, default).ReturnsForAnyArgs(ValueTask.FromResult(ErrorOr<IReadOnlyList<TemplatePreview>>.ForValue(
            [new TemplatePreview("Email:A", "Rendelés Minta"), new TemplatePreview("Sms:A", "<p>Minta</p>")])));
        return manager;
    }
}
