using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Routing;
using MsgHatch.Tests.Unit.TestTypes;
using MsgHatch.Domain.Traffic;

namespace MsgHatch.Tests.Unit.Traffic;

/// <summary>
/// The default company of a try that <c>UseTrafficMonitoring</c> selects (D345, D352): the id of a company target, and no
/// company for each other target, because a router of the host can give an address target another id.
/// </summary>
public sealed class CompanyTargetScopeResolverUnitTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static TheoryData<string, DeliveryTarget, string?> TargetRows => new()
    {
        { "a company target", new DeliveryTarget(DeliveryTargetKind.Company, "100"), "100" },
        { "a user target", new DeliveryTarget(DeliveryTargetKind.User, "1"), null },
        { "a tenant target", new DeliveryTarget(DeliveryTargetKind.Tenant, ""), null },
        { "an address target with an id", new DeliveryTarget(DeliveryTargetKind.Addresses, "100"), null },
        { "an address target with an empty id", new DeliveryTarget(DeliveryTargetKind.Addresses, ""), null },
    };

    [Theory]
    [MemberData(nameof(TargetRows))]
    public async Task CompaniesOfAsync_Target_GivesOnlyTheIdOfACompanyTarget(string row, DeliveryTarget target, string? expected)
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseTrafficMonitoring();
        await using var provider = services.Build();
        var resolver = provider.GetRequiredService<ITrafficScopeResolver>();

        // Act
        var companies = await resolver.CompaniesOfAsync(TenantKey.None, [target], Ct);

        // Assert
        Assert.Equal((row, expected), (row, Assert.Single(companies)));
    }
}
