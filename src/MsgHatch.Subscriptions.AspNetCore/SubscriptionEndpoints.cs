using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Persistence;
using MsgHatch.Subscriptions.Management;

namespace MsgHatch.Subscriptions.AspNetCore;

/// <summary>The HTTP endpoints of the subscription management API (section 4.17, D54).</summary>
public static class SubscriptionEndpoints
{
    /// <summary>
    /// Maps the minimal API endpoints of <see cref="ISubscriptionQueries"/> and <see cref="ISubscriptionCommands"/>: the
    /// channels, the message types, and the list, read, create, update, and delete of the subscriptions (D231). It also maps
    /// <c>POST {prefix}/verification</c> of <see cref="Verification.IRoutingVerifier"/> (D163). Each route takes the optional
    /// query parameter <c>tenantId</c>, and uses the services of <see cref="TenantKey.For"/> that tenant, or of
    /// <see cref="TenantKey.None"/>, when <see cref="SubscriptionEndpointOptions.CanAccess"/> allows it (D369). The routes
    /// accept each company id and user id, so they are for administrators. Each route requires authorization, so the
    /// default policy of the host applies, and a host with no authorization serves no route (D474). The host adds its
    /// policy on the returned group, for example with <c>.RequireAuthorization("SubscriptionAdmin")</c>, and both policies
    /// apply. A host that wants anonymous routes calls <c>.AllowAnonymous()</c> on the returned group. A <c>POST</c> or
    /// a <c>PUT</c> with no readable JSON content type gives 415, and so does a <c>DELETE</c> with a body that is not
    /// JSON (D487). A request body has at most 256 KiB, and a larger body gives 413 (D478).
    /// <see cref="MapMsgHatchMySubscriptions"/> maps the routes of the end users as a separate group (D357).
    /// </summary>
    /// <param name="routes">The endpoint route builder, for example the web application.</param>
    /// <param name="prefix">The path of the route group.</param>
    /// <param name="configure">The options of this group. With no <see cref="SubscriptionEndpointOptions.CanAccess"/>, a <c>tenantId</c> gives 403.</param>
    /// <returns>The route group.</returns>
    public static RouteGroupBuilder MapMsgHatchSubscriptions(
        this IEndpointRouteBuilder routes, string prefix = "/subscriptions", Action<SubscriptionEndpointOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(routes);
        ArgumentNullException.ThrowIfNull(prefix);
        var options = new SubscriptionEndpointOptions();
        configure?.Invoke(options);
        var group = routes.MapGroup(prefix).WithMetadata(options, new BodySizeLimit(BodySizeLimit.Subscriptions)).RequireAuthorization()
            .AddEndpointFilter(JsonRequests.RequireJsonContentTypeAsync);
        new SubscriptionRoutes(signedInUser: null, signedInTenant: null, signedInChannels: null).MapTo(group);
        SubscriptionRoutes.MapVerificationTo(group);
        return group;
    }

    /// <summary>
    /// Maps the same endpoints as <see cref="MapMsgHatchSubscriptions"/>, with no verification, under <c>{prefix}/me</c>,
    /// for the user-level subscriptions of the signed-in user only (D154, D357). The group is apart from the group of
    /// <see cref="MapMsgHatchSubscriptions"/>, so an authorization of one group never reaches the other. When the services
    /// of <paramref name="routes"/> have an <see cref="ITenantSource"/>, the options must set
    /// <see cref="MySubscriptionEndpointOptions.CurrentTenant"/> (D476). The method asks
    /// <see cref="IServiceProviderIsService"/> and resolves no source, and services with no such service count as a host
    /// with a tenant source (D494). With a tenant source, each request asks <see cref="ITenantSource.ContainsAsync"/> for the
    /// tenant of <see cref="MySubscriptionEndpointOptions.CurrentTenant"/> before a keyed resolve, so a tenant that the source
    /// does not find gives 404 <c>NotFound</c>, and an error of the source gives that error (D502). Each route requires
    /// authorization, so the default policy of the host applies, and a host with no authorization serves no route (D474). The host adds its policy on the returned group, and both policies apply.
    /// A host that wants anonymous routes calls <c>.AllowAnonymous()</c> on the returned group. A <c>POST</c> or a
    /// <c>PUT</c> with no readable JSON content type gives 415, and so does a <c>DELETE</c> with a body that is not
    /// JSON (D487). A request body has at most 256 KiB, and a larger body gives 413 (D478).
    /// </summary>
    /// <param name="routes">The endpoint route builder, for example the web application.</param>
    /// <param name="configure">The options, with <see cref="MySubscriptionEndpointOptions.CurrentUser"/>.</param>
    /// <param name="prefix">The path of the administrator routes. The group has the path <c>{prefix}/me</c>.</param>
    /// <returns>The route group of the <c>/me</c> routes.</returns>
    /// <exception cref="ArgumentException">
    /// The options have no <c>CurrentUser</c>, or no <c>CurrentTenant</c> in a host with a tenant source.
    /// </exception>
    public static RouteGroupBuilder MapMsgHatchMySubscriptions(
        this IEndpointRouteBuilder routes, Action<MySubscriptionEndpointOptions> configure, string prefix = "/subscriptions")
    {
        ArgumentNullException.ThrowIfNull(routes);
        ArgumentNullException.ThrowIfNull(configure);
        ArgumentNullException.ThrowIfNull(prefix);
        var options = new MySubscriptionEndpointOptions();
        configure(options);
        var currentUser = options.CurrentUser
            ?? throw new ArgumentException(
                "The options of MapMsgHatchMySubscriptions must set CurrentUser, the function that gives the signed-in user. CurrentUser is null.",
                nameof(configure));
        if (options.CurrentTenant is null && MayHaveTenantSource(routes.ServiceProvider))
        {
            throw new ArgumentException(
                "The options of MapMsgHatchMySubscriptions must set CurrentTenant, because the host has a tenant source. CurrentTenant is null. "
                + "Set a function that gives the tenant of the signed-in user, or a function that gives null for /me routes with no tenant.",
                nameof(configure));
        }

        var group = routes.MapGroup(prefix).MapGroup(SubscriptionApiRoutes.Me).WithMetadata(new BodySizeLimit(BodySizeLimit.Subscriptions))
            .RequireAuthorization()
            .AddEndpointFilter(JsonRequests.RequireJsonContentTypeAsync);
        HashSet<ChannelId> channels = [.. options.Channels];
        new SubscriptionRoutes(currentUser, options.CurrentTenant, channels).MapTo(group);
        return group;
    }

    private static bool MayHaveTenantSource(IServiceProvider services) =>
        services.GetService<IServiceProviderIsService>()?.IsService(typeof(ITenantSource)) ?? true;
}
