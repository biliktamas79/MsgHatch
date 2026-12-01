using Microsoft.Extensions.Options;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Inbox;
using MsgHatch.Domain.Outbox;
using MsgHatch.Domain.Traffic;

namespace ExampleApp;

/// <summary>
/// Runs the dispatch loops of this process (D101, D102): the inbox loop for the role <see cref="MsgHatchRoles.Consumer"/>,
/// and the outbox loops for the role <see cref="MsgHatchRoles.Publisher"/>. One process with both roles runs both. With
/// the traffic monitoring, it also runs the traffic monitor of the process next to the loops (D343, D349).
/// </summary>
/// <param name="inbox">The inbox processor.</param>
/// <param name="outbox">The outbox dispatcher.</param>
/// <param name="options">The options, with the roles of the process.</param>
/// <param name="monitor">The traffic monitor, or null with no traffic monitoring.</param>
public sealed class MsgHatchWorker(
    IInboxProcessor inbox, IOutboxDispatcher outbox, IOptions<MsgHatchOptions> options, ITrafficMonitor? monitor = null) : BackgroundService
{
    /// <inheritdoc/>
    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var roles = options.Value.Roles;
        return Task.WhenAll(
            roles.HasFlag(MsgHatchRoles.Consumer) ? inbox.RunAsync(stoppingToken).AsTask() : Task.CompletedTask,
            roles.HasFlag(MsgHatchRoles.Publisher) ? outbox.RunAsync(stoppingToken).AsTask() : Task.CompletedTask,
            monitor is null ? Task.CompletedTask : monitor.RunAsync(stoppingToken).AsTask());
    }
}
