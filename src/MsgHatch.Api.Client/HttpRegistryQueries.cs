using MsgHatch.Api.Contracts;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;

namespace MsgHatch.Api.Client;

/// <summary>
/// The registry queries over HTTP (D227, D271). A query has no input, so it runs no rule before the call. Each tenant key
/// gets the same values, because the registry belongs to the whole system (D269).
/// </summary>
/// <param name="api">The generated client of the routes.</param>
internal sealed class HttpRegistryQueries(RegistryApi api) : IRegistryQueries
{
    public async ValueTask<FailureOr<IReadOnlyList<RegistryChannel>>> GetChannelsAsync(CancellationToken ct) =>
        ApiResults.All(await api.GetChannelsAsync(ct).ConfigureAwait(false), static channel => channel.ToChannel());

    public async ValueTask<FailureOr<IReadOnlyList<RegistryMessageType>>> GetMessageTypesAsync(CancellationToken ct) =>
        ApiResults.All(await api.GetMessageTypesAsync(ct).ConfigureAwait(false), static type => type.ToMessageType());

    public async ValueTask<FailureOr<IReadOnlyList<ChannelState>>> GetChannelHistoryAsync(ChannelId channel, CancellationToken ct) =>
        ApiResults.All(await api.GetChannelHistoryAsync(channel.Name, ct).ConfigureAwait(false), static row => row.ToState());
}
