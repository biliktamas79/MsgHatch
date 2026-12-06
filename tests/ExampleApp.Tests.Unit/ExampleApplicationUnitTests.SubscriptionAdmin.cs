using System.Net;
using System.Net.Http.Headers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using ExampleApp.Tests.Unit.TestTypes;
using static ExampleApp.Tests.Unit.TestTypes.ExampleHost;
using static ExampleApp.Tests.Unit.TestTypes.ExampleTokens;

namespace ExampleApp.Tests.Unit;

/// <summary>
/// The policy <c>SubscriptionAdmin</c> of the administrator routes of the subscriptions (HB-08). The <c>/me</c> group keeps
/// the default policy, so a signed-in end user with no role reads only the own subscriptions.
/// </summary>
public sealed partial class ExampleApplicationUnitTests
{
    [Theory]
    [InlineData(ExampleApplication.SubscriptionAdmin, HttpStatusCode.OK)]
    [InlineData(ExampleApplication.DeliveryAdmin, HttpStatusCode.Forbidden)]
    [InlineData(null, HttpStatusCode.Forbidden)]
    public async Task SubscriptionRoute_RoleOfTheToken_PassesOnlyTheSubscriptionAdminPolicy(string? role, HttpStatusCode expected)
    {
        // Arrange
        await using var example = ExampleWebApp.Build(_configuration);
        await example.App.StartAsync(Ct);
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{ExampleApplication.SubscriptionsPrefix}/channels");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", TokenOf("1", role is null ? [] : [role]));

        // Act
        using var response = await example.App.GetTestClient().SendAsync(request, Ct);

        // Assert
        Assert.Equal((role, expected), (role, response.StatusCode));
    }

    [Fact]
    public async Task Build_SubscriptionGroups_EachAdministratorRouteRequiresSubscriptionAdminAndEachMeRouteNoPolicy()
    {
        // Arrange
        await using var example = ExampleWebApp.Build(_configuration);

        // Act
        var routes = ((IEndpointRouteBuilder)example.App).DataSources.SelectMany(static source => source.Endpoints).OfType<RouteEndpoint>()
            .Where(static route => route.RoutePattern.RawText!.StartsWith(ExampleApplication.SubscriptionsPrefix, StringComparison.Ordinal));

        // Assert
        Assert.Equal(["admin SubscriptionAdmin", "me none"], routes.Select(GroupAndPolicyOf).Distinct().Order(StringComparer.Ordinal));
    }

    private static string GroupAndPolicyOf(RouteEndpoint route)
    {
        const string me = $"{ExampleApplication.SubscriptionsPrefix}/me";
        var path = route.RoutePattern.RawText!.TrimEnd('/');
        var group = path == me || path.StartsWith($"{me}/", StringComparison.Ordinal) ? "me" : "admin";
        var policies = string.Join('+', route.Metadata.GetOrderedMetadata<IAuthorizeData>().Select(static data => data.Policy).OfType<string>());
        return $"{group} {(policies.Length == 0 ? "none" : policies)}";
    }
}
