using System.Security.Claims;
using ExampleApp.Traffic;

namespace ExampleApp.Tests.Unit.Traffic;

/// <summary>The access rules of the live traffic (D339) for the three roles.</summary>
public sealed class TrafficAccessUnitTests
{
    public static TheoryData<string, ClaimsPrincipal, string?, string?, bool> WatchRows => new()
    {
        { "operator, a tenant", Caller(ExampleApplication.DeliveryAdmin), "south", null, true },
        { "operator, a company", Caller(ExampleApplication.DeliveryAdmin), "south", "200", true },
        { "operator, no tenant", Caller(ExampleApplication.DeliveryAdmin), null, null, true },
        { "tenant admin, its tenant", Caller(TrafficAccess.TenantAdmin, "north"), "north", null, true },
        { "tenant admin, a company of its tenant", Caller(TrafficAccess.TenantAdmin, "north"), "north", "200", true },
        { "tenant admin, another tenant", Caller(TrafficAccess.TenantAdmin, "north"), "south", null, false },
        { "tenant admin, no tenant", Caller(TrafficAccess.TenantAdmin, "north"), null, null, false },
        { "tenant admin with no tenant claim", Caller(TrafficAccess.TenantAdmin), "north", null, false },
        { "company admin, its company", Caller(TrafficAccess.CompanyAdmin, "north", "100"), "north", "100", true },
        { "company admin, another company", Caller(TrafficAccess.CompanyAdmin, "north", "100"), "north", "200", false },
        { "company admin, its company id in another tenant", Caller(TrafficAccess.CompanyAdmin, "north", "100"), "south", "100", false },
        { "company admin, the whole tenant", Caller(TrafficAccess.CompanyAdmin, "north", "100"), "north", null, false },
        { "company admin with no company claim", Caller(TrafficAccess.CompanyAdmin, "north"), "north", "100", false },
        { "no role, with claims", Caller(role: null, "north", "100"), "north", "100", false },
    };

    public static TheoryData<string, ClaimsPrincipal, string?, bool, bool> IntervalRows => new()
    {
        { "operator", Caller(ExampleApplication.DeliveryAdmin), "south", true, true },
        { "tenant admin, its tenant", Caller(TrafficAccess.TenantAdmin, "north"), "north", true, true },
        { "tenant admin, another tenant", Caller(TrafficAccess.TenantAdmin, "north"), "south", false, false },
        { "company admin, its tenant", Caller(TrafficAccess.CompanyAdmin, "north", "100"), "north", false, true },
        { "company admin, another tenant", Caller(TrafficAccess.CompanyAdmin, "north", "100"), "south", false, false },
        { "no role", Caller(role: null, "north"), "north", false, false },
    };

    [Theory]
    [MemberData(nameof(WatchRows))]
    public void CanWatch_RoleAndClaimsOfTheCaller_GiveTheRight(string row, ClaimsPrincipal caller, string? tenant, string? company, bool expected)
    {
        // Act
        var allowed = TrafficAccess.CanWatch(caller, tenant, company);

        // Assert
        Assert.Equal((row, expected), (row, allowed));
    }

    [Theory]
    [MemberData(nameof(IntervalRows))]
    public void CanSetIntervalAndCanReadInterval_RoleAndClaimsOfTheCaller_GiveTheRights(string row, ClaimsPrincipal caller, string? tenant, bool set, bool read)
    {
        // Act
        var rights = (TrafficAccess.CanSetInterval(caller, tenant), TrafficAccess.CanReadInterval(caller, tenant));

        // Assert
        Assert.Equal((row, set, read), (row, rights.Item1, rights.Item2));
    }

    private static ClaimsPrincipal Caller(string? role, string? tenant = null, string? company = null)
    {
        List<Claim> claims = [new(ClaimTypes.NameIdentifier, "1")];
        claims.AddRange(Optional(ClaimTypes.Role, role));
        claims.AddRange(Optional(TrafficAccess.TenantClaim, tenant));
        claims.AddRange(Optional(TrafficAccess.CompanyClaim, company));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "Test"));
    }

    private static IEnumerable<Claim> Optional(string type, string? value) => value is null ? [] : [new Claim(type, value)];
}
