using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MsgHatch.Tests.Shared;

/// <summary>
/// A test authentication scheme that signs in each request with the claims of a function of the request, so a test of a
/// route group, which requires authorization (D474), needs no token. The <c>.AspNetCore</c> unit test projects compile
/// this file.
/// </summary>
internal static class TestSignIn
{
    public const string SchemeName = "TestSignIn";

    /// <summary>
    /// Adds the scheme as the default scheme, and the authorization services with the change of
    /// <paramref name="authorization"/>. With no <paramref name="claims"/>, the caller is signed in with no claim.
    /// </summary>
    public static IServiceCollection AddTestSignIn(
        this IServiceCollection services, Func<HttpRequest, IEnumerable<Claim>>? claims = null, Action<AuthorizationOptions>? authorization = null)
    {
        services.AddAuthentication(SchemeName).AddScheme<TestSignInOptions, TestSignInHandler>(SchemeName, options => options.Claims = claims ?? NoClaims);
        services.AddAuthorization(authorization ?? NoChange);
        return services;
    }

    /// <summary>A default policy that refuses each caller, also a signed-in caller.</summary>
    public static void RefuseEachCaller(AuthorizationOptions options) =>
        options.DefaultPolicy = new AuthorizationPolicyBuilder().RequireAssertion(static _ => false).Build();

    private static IEnumerable<Claim> NoClaims(HttpRequest request) => [];

    private static void NoChange(AuthorizationOptions options)
    {
    }

    private sealed class TestSignInOptions : AuthenticationSchemeOptions
    {
        public Func<HttpRequest, IEnumerable<Claim>> Claims { get; set; } = NoClaims;
    }

    private sealed class TestSignInHandler(IOptionsMonitor<TestSignInOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : AuthenticationHandler<TestSignInOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var caller = new ClaimsPrincipal(new ClaimsIdentity(Options.Claims(Request), SchemeName));
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(caller, SchemeName)));
        }
    }
}
