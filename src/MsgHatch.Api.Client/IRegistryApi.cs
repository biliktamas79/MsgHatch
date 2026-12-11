using MsgHatch.Api.Contracts;
using MsgHatch.Domain.Failures;
using MsgHatch.Http;

namespace MsgHatch.Api.Client;

/// <summary>
/// The routes of the registry API (section 4.20, D271, D283, D284). The generator writes <c>RegistryApi</c>, which sends each call
/// and gives each failure as a <see cref="Failure"/> (D233, D236). The registry belongs to the whole system, so a route takes
/// no <c>tenantId</c> (D269).
/// </summary>
[HttpApi(typeof(RegistryRequestJson), typeof(RegistryResponseJson))]
internal interface IRegistryApi
{
    [HttpCall("GET", RegistryApiRoutes.Channels)]
    Task<FailureOr<IReadOnlyList<RegistryChannelResponse>>> GetChannelsAsync(CancellationToken ct);

    [HttpCall("GET", RegistryApiRoutes.ChannelHistory)]
    Task<FailureOr<IReadOnlyList<ChannelStateResponse>>> GetChannelHistoryAsync(string channel, CancellationToken ct);

    [HttpCall("POST", RegistryApiRoutes.ChannelCheck)]
    Task<FailureOr<ChannelCheckResponse>> CheckChannelAsync(string channel, CancellationToken ct);

    [HttpCall("GET", RegistryApiRoutes.MessageTypes)]
    Task<FailureOr<IReadOnlyList<RegistryMessageTypeResponse>>> GetMessageTypesAsync(CancellationToken ct);

    [HttpCall("PUT", RegistryApiRoutes.Channel)]
    Task<FailureOr<ChannelEntryResponse>> SaveChannelAsync(string channel, [HttpBody] ChannelEntryRequest body, CancellationToken ct);

    [HttpCall("DELETE", RegistryApiRoutes.Channel)]
    Task<Failure?> ResetChannelAsync(string channel, CancellationToken ct);

    [HttpCall("PUT", RegistryApiRoutes.MessageType)]
    Task<FailureOr<MessageTypeEntryResponse>> SaveMessageTypeAsync(string type, [HttpBody] MessageTypeEntryRequest body, CancellationToken ct);

    [HttpCall("DELETE", RegistryApiRoutes.MessageType)]
    Task<Failure?> ResetMessageTypeAsync(string type, CancellationToken ct);
}
