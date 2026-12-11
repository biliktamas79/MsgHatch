using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Outbox;
using MsgHatch.Domain.Routing;
using MsgHatch.Domain.Time;

namespace MsgHatch.Domain.Management;

/// <summary>
/// The in-process registry queries (D268): the values of <see cref="IMessageRegistry"/>, joined with the entries of
/// <see cref="IRegistryWriter.GetEntriesAsync"/> (D286) and with the state rows of <see cref="IOutboxDispatchStore"/> (D278).
/// With no writer, for example with the in-memory reader of a setup in code, each revision is 0 and each entry is null. An error of the writer or of the
/// store is the error of the query. The channel check runs the health check of the transport of the host, and records a
/// new state with the store methods of D277, as the outbox loop does (D283). A save runs <see cref="RegistryEntryRules"/>
/// first, and then calls the writer. With no writer, each save and each reset gives <see cref="FailureTypes.NotFound"/> (D284).
/// The registry belongs to the whole system, so each command of a tenant key gives the error of
/// <see cref="DeliveryRules.CheckGlobalAction"/> first (D385).
/// </summary>
internal sealed class RegistryManager(
    TenantKey key, IMessageRegistry registry, IRegistryWriter? writer, IOutboxDispatchStore outbox, IEnumerable<ITransport> transports,
    IOptionsMonitor<ChannelDownOptions> downOptions, IDispatchSignal signal, TimeProvider time, ProviderAnswers answers, ILogger dispatchLogger)
    : IRegistryQueries, IRegistryCommands
{
    private readonly ChannelMarks _marks = new(outbox, signal, downOptions, time, dispatchLogger);

    public static RegistryManager Create(IServiceProvider services, TenantKey key) =>
        new(
            key, services.GetRequiredService<IMessageRegistry>(), services.GetService<IRegistryWriter>(),
            services.GetRequiredService<IOutboxDispatchStore>(), services.GetServices<ITransport>(),
            services.GetRequiredService<IOptionsMonitor<ChannelDownOptions>>(), services.GetRequiredService<IDispatchSignal>(),
            services.GetRequiredService<TimeProvider>(), services.GetRequiredService<ProviderAnswers>(),
            Loggers.For<OutboxDispatcher>(services));

    public async ValueTask<FailureOr<IReadOnlyList<RegistryChannel>>> GetChannelsAsync(CancellationToken ct)
    {
        var entries = await EntriesAsync(ct);
        if (entries.IsFailure)
        {
            return entries.Failure;
        }

        var rows = await RowsOfTheWindowAsync(ct);
        if (rows.IsFailure)
        {
            return rows.Failure;
        }

        var latest = rows.Value.GroupBy(static row => row.Channel).ToDictionary(static group => group.Key, static group => group.MaxBy(static row => row.Version)!);
        return FailureOr<IReadOnlyList<RegistryChannel>>.ForValue([.. registry.Channels.Select(channel =>
        {
            var entry = entries.Value.Channels.GetValueOrDefault(channel.Id);
            return new RegistryChannel
            {
                Id = channel.Id,
                Name = channel.Name,
                Description = channel.Description,
                Features = channel.Features,
                Enabled = channel.Enabled,
                Revision = entry?.Revision ?? 0,
                Current = latest.GetValueOrDefault(channel.Id),
                Entry = entry,
            };
        })]);
    }

    public async ValueTask<FailureOr<IReadOnlyList<RegistryMessageType>>> GetMessageTypesAsync(CancellationToken ct)
    {
        var entries = await EntriesAsync(ct);
        return entries.IsFailure
            ? entries.Failure
            : FailureOr<IReadOnlyList<RegistryMessageType>>.ForValue([.. registry.MessageTypes.Select(type =>
            {
                var entry = entries.Value.MessageTypes.GetValueOrDefault(type.Type);
                return new RegistryMessageType
                {
                    Type = type.Type,
                    DisplayName = type.DisplayName,
                    Description = type.Description,
                    Channels = type.Channels,
                    Enabled = type.Enabled,
                    DisabledChannels = type.DisabledChannels ?? [],
                    Revision = entry?.Revision ?? 0,
                    Entry = entry,
                };
            })]);
    }

    public async ValueTask<FailureOr<IReadOnlyList<ChannelState>>> GetChannelHistoryAsync(ChannelId channel, CancellationToken ct)
    {
        if (registry.FindChannel(channel) is null)
        {
            return new Failure(FailureTypes.NotFound, $"The channel {channel.Name} is not registered.");
        }

        var rows = await RowsOfTheWindowAsync(ct);
        return rows.IsFailure
            ? rows.Failure
            : FailureOr<IReadOnlyList<ChannelState>>.ForValue([.. rows.Value.Where(row => row.Channel == channel)]);
    }

    public async ValueTask<FailureOr<ChannelCheck>> CheckChannelAsync(ChannelId channel, CancellationToken ct)
    {
        if (DeliveryRules.CheckGlobalAction(key) is { } global)
        {
            return global;
        }

        if (registry.FindChannel(channel) is null)
        {
            return new Failure(FailureTypes.NotFound, $"The channel {channel.Name} is not registered.");
        }

        if (transports.FirstOrDefault(transport => transport.Channel == channel) is not { } transport)
        {
            return new Failure(
                FailureTypes.NotFound, $"This host has no transport of the channel {channel.Name}. Check the channel on a host that registers its transport.");
        }

        Failure? health;
        try
        {
            health = await transport.CheckHealthAsync(ct);
        }
        catch (Exception exception) when (!(exception is OperationCanceledException && ct.IsCancellationRequested))
        {
            return Boundary.FailureOf(exception);
        }
        finally
        {
            answers.Of(channel).Record();
        }

        if (health is { Type: var type } && type == FailureTypes.OperationCancelled)
        {
            return health;
        }

        var changed = await _marks.MarkAsync(channel, health, ct);
        return changed.IsFailure ? changed.Failure : new ChannelCheck(channel, health?.Type.Code, health?.Type.Name, changed.Value);
    }

    public async ValueTask<FailureOr<ChannelEntry>> SaveChannelAsync(ChannelEntry entry, CancellationToken ct) =>
        (DeliveryRules.CheckGlobalAction(key) ?? RegistryEntryRules.Check(entry)) is { } invalid ? invalid
        : writer is null ? NoWriter()
        : await writer.SaveChannelAsync(entry, ct);

    public async ValueTask<FailureOr<MessageTypeEntry>> SaveMessageTypeAsync(MessageTypeEntry entry, CancellationToken ct) =>
        (DeliveryRules.CheckGlobalAction(key) ?? RegistryEntryRules.Check(entry)) is { } invalid ? invalid
        : writer is null ? NoWriter()
        : await writer.SaveMessageTypeAsync(entry, ct);

    public async ValueTask<Failure?> ResetChannelAsync(ChannelId channel, CancellationToken ct) =>
        DeliveryRules.CheckGlobalAction(key) ?? (writer is null ? NoWriter() : await writer.ResetChannelAsync(channel, ct));

    public async ValueTask<Failure?> ResetMessageTypeAsync(MessageType type, CancellationToken ct) =>
        DeliveryRules.CheckGlobalAction(key) ?? (writer is null ? NoWriter() : await writer.ResetMessageTypeAsync(type, ct));

    /// <summary>The error of a save or a reset in a host with no registry writer, for example a setup in code (D284).</summary>
    private static Failure NoWriter() =>
        new(FailureTypes.NotFound, "The host has no registry writer, so it cannot change the registry settings (D284). Call UseStoredRegistry to keep the registry settings in a store.");

    /// <summary>The stored entries of the writer by channel and by message type, or no entry for a host with no writer (D286).</summary>
    private async ValueTask<FailureOr<Entries>> EntriesAsync(CancellationToken ct)
    {
        if (writer is null)
        {
            return new Entries([], []);
        }

        var entries = await writer.GetEntriesAsync(ct);
        return entries.IsFailure ? entries.Failure : new Entries(
            entries.Value.Channels.DistinctBy(static entry => entry.Channel).ToDictionary(static entry => entry.Channel),
            entries.Value.MessageTypes.DistinctBy(static entry => entry.Type).ToDictionary(static entry => entry.Type));
    }

    /// <summary>The state rows of the window of <see cref="ChannelState.HistoryWindow"/>, with the row of each channel that was current at its start.</summary>
    private ValueTask<FailureOr<IReadOnlyList<ChannelState>>> RowsOfTheWindowAsync(CancellationToken ct) =>
        outbox.GetChannelStatesAsync(time.GetUtcNowDateTime() - ChannelState.HistoryWindow, ct);

    private sealed record Entries(Dictionary<ChannelId, ChannelEntry> Channels, Dictionary<MessageType, MessageTypeEntry> MessageTypes);
}
