using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace MsgHatch.Domain.Tests.Unit.TestTypes;

/// <summary>Shared by the health check tests: runs one check through <see cref="HealthCheckService"/>, and reads the registrations.</summary>
public static class HealthReports
{
    public static async Task<HealthReportEntry> CheckAsync(this IServiceProvider provider, string name, CancellationToken ct)
    {
        var report = await provider.GetRequiredService<HealthCheckService>().CheckHealthAsync(registration => registration.Name == name, ct);
        return report.Entries[name];
    }

    /// <summary>
    /// Runs one check again until its entry meets <paramref name="until"/>, for a result that a refresh in the background
    /// changes, with <see cref="TestHost.HangGuard"/> as the upper limit.
    /// </summary>
    public static async Task<HealthReportEntry> CheckUntilAsync(
        this IServiceProvider provider, string name, Func<HealthReportEntry, bool> until, CancellationToken ct)
    {
        using var hang = new CancellationTokenSource(TestHost.HangGuard, TimeProvider.System);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, hang.Token);
        var entry = await provider.CheckAsync(name, linked.Token);
        while (!until(entry))
        {
            await Task.Yield();
            entry = await provider.CheckAsync(name, linked.Token);
        }

        return entry;
    }

    public static Dictionary<string, object> DataOf(HealthReportEntry entry) => entry.Data.ToDictionary();

    public static ICollection<HealthCheckRegistration> Registrations(this IServiceProvider provider) =>
        provider.GetRequiredService<IOptions<HealthCheckServiceOptions>>().Value.Registrations;

    public static HealthCheckRegistration Registration(this IServiceProvider provider, string name) =>
        Assert.Single(provider.Registrations(), registration => registration.Name == name);
}
