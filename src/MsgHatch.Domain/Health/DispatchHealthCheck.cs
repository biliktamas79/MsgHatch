using Microsoft.Extensions.Diagnostics.HealthChecks;
using MsgHatch.Domain.Dispatch;

namespace MsgHatch.Domain.Health;

/// <summary>
/// The dispatch check (D430, D436): whether each dispatch loop that the process created runs. It reads memory only, so it
/// has no cache and calls no store. A loop that does not run, and a process with no loop, give the failure status of the
/// registration. The data has one entry for each loop: its topic, and <c>Running</c> or <c>NotRunning</c> (D433).
/// </summary>
internal sealed class DispatchHealthCheck(DispatchLoops loops) : IHealthCheck
{
    public const string Running = nameof(Running);
    public const string NotRunning = nameof(NotRunning);

    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var all = loops.All;
        if (all.IsEmpty)
        {
            return Task.FromResult(new HealthCheckResult(
                context.Registration.FailureStatus,
                "The process has no dispatch loop. A worker of the host must run IInboxProcessor.RunAsync or IOutboxDispatcher.RunAsync."));
        }

        var data = all.ToDictionary(static loop => loop.Topic.Name, static loop => (object)(loop.IsRunning ? Running : NotRunning));
        string[] stopped = [.. all.Where(static loop => !loop.IsRunning).Select(static loop => loop.Topic.Name)];
        return Task.FromResult(stopped.Length == 0
            ? HealthCheckResult.Healthy(all.Length == 1 ? "1 dispatch loop runs." : $"{all.Length} dispatch loops run.", data)
            : new HealthCheckResult(context.Registration.FailureStatus, NotRunningText(stopped), data: data));
    }

    private static string NotRunningText(string[] stopped)
    {
        string[] methods =
        [
            .. stopped.Select(static topic => topic == DispatchTopic.Inbox.Name ? "IInboxProcessor.RunAsync" : "IOutboxDispatcher.RunAsync").Distinct(),
        ];
        var loopsText = stopped.Length == 1 ? $"The dispatch loop {stopped[0]} does not run." : $"The dispatch loops {string.Join(", ", stopped)} do not run.";
        return $"{loopsText} A worker of the host must run {string.Join(" and ", methods)}.";
    }
}
