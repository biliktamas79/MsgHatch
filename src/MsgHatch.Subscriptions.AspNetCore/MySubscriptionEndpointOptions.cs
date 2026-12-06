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
    /// Gives the tenant of the signed-in user for the <c>/me</c> routes, or null for no tenant. It is required when the host
    /// has an <see cref="MsgHatch.Domain.Persistence.ITenantSource"/>, so a host with tenants never puts the users of each
    /// tenant into the store of no tenant: with no function, the map throws <see cref="ArgumentException"/> (D476, D494). A
    /// host with tenants that wants the <c>/me</c> routes with no tenant sets <c>_ =&gt; null</c> on purpose. In a host with
    /// no tenant source, no function gives <see cref="TenantKey.None"/>. With a tenant source, each <c>/me</c> request asks
    /// <see cref="MsgHatch.Domain.Persistence.ITenantSource.ContainsAsync"/> for a tenant that is not null, before a keyed
    /// resolve: a tenant that the source does not find gives 404 <c>NotFound</c>, and an error of the source gives that error
    /// (D502). A null tenant asks nothing.
    /// </summary>
    public Func<ClaimsPrincipal, TenantId?>? CurrentTenant { get; set; }

    /// <summary>
    /// The channels that the signed-in user can name in a subscription. A create or an update with another channel gives
    /// 403, and <c>GET /me/channels</c> gives only these channels. An opt-out with no channel names no channel. The set is
    /// empty by default, so the <c>/me</c> routes allow only an opt-out with no channel until the host adds a channel (D385).
    /// </summary>
    public ISet<ChannelId> Channels { get; } = new HashSet<ChannelId>();
}
