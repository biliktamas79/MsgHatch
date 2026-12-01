using MsgHatch.Domain.Identity;

namespace ExampleApp.Tests.Unit.TestTypes;

/// <summary>The two tenants of the traffic simulator.</summary>
public static class TrafficTenants
{
    public static readonly TenantId North = new("north");
    public static readonly TenantId South = new("south");
}
