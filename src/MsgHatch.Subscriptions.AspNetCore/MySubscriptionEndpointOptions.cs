using System.Security.Claims;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Subscriptions.AspNetCore;

/// <summary>The options of <see cref="SubscriptionEndpoints.MapMsgHatchMySubscriptions"/> (section 4.17, D154, D357).</summary>
public sealed class MySubscriptionEndpointOptions
{
    /// <summary>
    /// Gives the user id of the signed-in user, or null when the user has none. The <c>/me</c> routes give only the
    /// user-level subscriptions of that user. A null user id there gives 403. It is required.
    /// </summary>
    public Func<ClaimsPrincipal, UserId?>? CurrentUser { get; set; }

    /// <summary>
    /// Gives the tenant of the signed-in user for the <c>/me</c> routes, or null for no tenant. With no function, the
    /// <c>/me</c> routes use <see cref="TenantKey.None"/>.
    /// </summary>
    public Func<ClaimsPrincipal, TenantId?>? CurrentTenant { get; set; }

    /// <summary>
    /// The channels that the signed-in user can name in a subscription. A create or an update with another channel gives
    /// 403, and <c>GET /me/channels</c> gives only these channels. An opt-out with no channel names no channel. The set is
    /// empty by default, so the <c>/me</c> routes allow only an opt-out with no channel until the host adds a channel (D385).
    /// </summary>
    public ISet<ChannelId> Channels { get; } = new HashSet<ChannelId>();
}
