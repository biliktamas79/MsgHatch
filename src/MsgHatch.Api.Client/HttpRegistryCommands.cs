using MsgHatch.Api.Contracts;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;
using MsgHatch.Domain.Routing;

namespace MsgHatch.Api.Client;

/// <summary>
/// The registry commands over HTTP (D227, D283, D284). The registry belongs to the whole system (D269), so each command of a
/// tenant key gives the error of <see cref="DeliveryRules.CheckGlobalAction"/> with no HTTP call, as the in-process commands do
/// (D385). A save runs <see cref="RegistryEntryRules"/> first, and gives the error of a rule with no HTTP call (D285).
/// </summary>
/// <param name="api">The generated client of the routes.</param>
/// <param name="key">The tenant key of the service.</param>
internal sealed class HttpRegistryCommands(RegistryApi api, TenantKey key) : IRegistryCommands
{
    public async ValueTask<FailureOr<ChannelCheck>> CheckChannelAsync(ChannelId channel, CancellationToken ct) =>
        DeliveryRules.CheckGlobalAction(key) is { } invalid
            ? invalid
            : ApiResults.One(await api.CheckChannelAsync(channel.Name, ct).ConfigureAwait(false), static body => body.ToCheck());

    public async ValueTask<FailureOr<ChannelEntry>> SaveChannelAsync(ChannelEntry entry, CancellationToken ct) =>
        (DeliveryRules.CheckGlobalAction(key) ?? RegistryEntryRules.Check(entry)) is { } invalid
            ? invalid
            : ApiResults.One(await api.SaveChannelAsync(entry.Channel.Name, ChannelEntryRequest.From(entry), ct).ConfigureAwait(false), static body => body.ToEntry());

    public async ValueTask<FailureOr<MessageTypeEntry>> SaveMessageTypeAsync(MessageTypeEntry entry, CancellationToken ct) =>
        (DeliveryRules.CheckGlobalAction(key) ?? RegistryEntryRules.Check(entry)) is { } invalid
            ? invalid
            : ApiResults.One(await api.SaveMessageTypeAsync(entry.Type.Name, MessageTypeEntryRequest.From(entry), ct).ConfigureAwait(false), static body => body.ToEntry());

    public async ValueTask<Failure?> ResetChannelAsync(ChannelId channel, CancellationToken ct) =>
        DeliveryRules.CheckGlobalAction(key) ?? await api.ResetChannelAsync(channel.Name, ct).ConfigureAwait(false);

    public async ValueTask<Failure?> ResetMessageTypeAsync(MessageType type, CancellationToken ct) =>
        DeliveryRules.CheckGlobalAction(key) ?? await api.ResetMessageTypeAsync(type.Name, ct).ConfigureAwait(false);
}
