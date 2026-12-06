using BenchmarkDotNet.Attributes;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Pipeline;

namespace MsgHatch.Domain.Tests.Performance;

/// <summary>
/// One event through the pipeline (section 4.11), with 1, 100, and 10,000 routes from a router that does nothing else,
/// on the in-memory stores. Each call has the same message id, so the in-memory outbox ignores the messages of each
/// call after the first, and keeps no more messages. The service comes from one DI scope, so the benchmark measures the
/// pipeline, not the scope. The second case has an event of the tenant <c>north</c> in a host with the configured tenant
/// source, so it also measures the check of the tenant (D479).
/// </summary>
[MemoryDiagnoser]
public class NotificationServicePerfTests
{
    private static readonly MessageContext _context = new(Guid.Parse("6d1c2bd5-0f1a-4cc5-9a3b-5d3c08f1b1aa"));
    private static readonly MessageContext _tenantContext = new(Guid.Parse("0b7e5f3c-2a4d-4e8b-9c61-7f2d3e4a5b6c"), new TenantId("north"));

    private ServiceProvider _provider = null!;
    private AsyncServiceScope _scope;
    private INotificationService _notifications = null!;
    private ServiceProvider _tenantProvider = null!;
    private AsyncServiceScope _tenantScope;
    private INotificationService _tenantNotifications = null!;
    private PerfEvent _event = null!;

    [Params(1, 100, 10_000)]
    public int Routes { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        services.AddLogging();
        services.AddMsgHatch(static o => o.Roles = MsgHatchRoles.Consumer).UseInMemoryStores().AddPerfMessage();
        _provider = services.BuildServiceProvider();
        _scope = _provider.CreateAsyncScope();
        _notifications = _scope.ServiceProvider.GetRequiredService<INotificationService>();
        _event = new PerfEvent(Routes);
        _ = ProcessAsync().Value ?? throw new InvalidOperationException("The first event failed.");

        var tenantServices = new ServiceCollection();
        tenantServices.AddSingleton<IConfiguration>(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["MsgHatch:Tenants:Ids:0"] = "north" })
            .Build());
        tenantServices.AddLogging();
        tenantServices.AddMsgHatch(static o => o.Roles = MsgHatchRoles.Consumer).UseInMemoryStores().UseConfiguredTenants().AddPerfMessage();
        _tenantProvider = tenantServices.BuildServiceProvider();
        _tenantScope = _tenantProvider.CreateAsyncScope();
        _tenantNotifications = _tenantScope.ServiceProvider.GetRequiredService<INotificationService>();
        _ = ProcessAsync_TenantWithATenantSource().Value ?? throw new InvalidOperationException("The first event of the tenant failed.");
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _scope.Dispose();
        _provider.Dispose();
        _tenantScope.Dispose();
        _tenantProvider.Dispose();
    }

    [Benchmark]
    public ErrorOr<NotificationResult> ProcessAsync() => _notifications.ProcessAsync(_event, _context, default).GetAwaiter().GetResult();

    [Benchmark]
    public ErrorOr<NotificationResult> ProcessAsync_TenantWithATenantSource() =>
        _tenantNotifications.ProcessAsync(_event, _tenantContext, default).GetAwaiter().GetResult();
}
