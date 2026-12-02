using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Routing;
using MsgHatch.Domain.Traffic;
using MsgHatch.Subscriptions.DependencyInjection;
using MsgHatch.Subscriptions.Tests.Unit.TestTypes;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace MsgHatch.Subscriptions.Tests.Unit.Traffic;

/// <summary>
/// The company of a traffic row that <c>UseSubscriptions</c> selects (D345): the id of a company target, and the company of
/// a user from the recipient directory of the tenant, read one time for each user.
/// </summary>
public sealed class DirectoryTrafficScopeResolverUnitTests
{
    private static readonly TenantKey _north = TenantKey.For(new TenantId("north"));
    private static readonly DeliveryTarget _user = new(DeliveryTargetKind.User, "1");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static TheoryData<string, DeliveryTarget, string?> TargetRows => new()
    {
        { "a company target", new DeliveryTarget(DeliveryTargetKind.Company, "200"), "200" },
        { "a user of a company", new DeliveryTarget(DeliveryTargetKind.User, "1"), "100" },
        { "a user with no company", new DeliveryTarget(DeliveryTargetKind.User, "2"), null },
        { "an unknown user", new DeliveryTarget(DeliveryTargetKind.User, "3"), null },
        { "a tenant target", new DeliveryTarget(DeliveryTargetKind.Tenant, "north"), null },
        { "an address target of a company", new DeliveryTarget(DeliveryTargetKind.Addresses, "200"), "200" },
        { "an address target of the default level", new DeliveryTarget(DeliveryTargetKind.Addresses, ""), null },
    };

    [Theory]
    [MemberData(nameof(TargetRows))]
    public async Task CompanyOfAsync_Target_GivesTheCompanyOfTheTarget(string row, DeliveryTarget target, string? expected)
    {
        // Arrange
        var directory = ADirectory();
        await using var provider = BuildWith(directory);

        // Act
        var company = await provider.GetRequiredService<ITrafficScopeResolver>().CompanyOfAsync(_north, target, Ct);

        // Assert
        Assert.Equal((row, expected), (row, company));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CompanyOfAsync_SameUserTwoTimes_ReadsTheDirectoryOneTime(bool subscriptionsFirst)
    {
        // Arrange
        var directory = ADirectory();
        await using var provider = BuildWith(directory, subscriptionsFirst);
        var resolver = provider.GetRequiredService<ITrafficScopeResolver>();

        // Act
        var companies = (await resolver.CompanyOfAsync(_north, _user, Ct), await resolver.CompanyOfAsync(_north, _user, Ct));

        // Assert
        Assert.Equal(("100", "100"), companies);
        _ = directory.Received(1).GetUsersAsync(Arg.Any<IReadOnlyList<UserId>>(), Ct);
    }

    [Fact]
    public async Task CompanyOfAsync_DirectoryError_GivesNoCompanyAndOneWarning()
    {
        // Arrange
        var directory = Substitute.For<IRecipientDirectory>();
        directory.GetUsersAsync(default!, Ct).ReturnsForAnyArgs(new Error(Errors.Unavailable));
        await using var provider = BuildWith(directory);

        // Act
        var company = await provider.GetRequiredService<ITrafficScopeResolver>().CompanyOfAsync(_north, _user, Ct);

        // Assert
        Assert.Null(company);
        Assert.Equal([LogLevel.Warning], ResolverRecordsOf(provider));
    }

    [Fact]
    public async Task CompanyOfAsync_AfterADirectoryError_ReadsTheDirectoryAgain()
    {
        // Arrange
        var directory = Substitute.For<IRecipientDirectory>();
        directory.GetUsersAsync(default!, Ct).ReturnsForAnyArgs(
            new Error(Errors.Unavailable), ErrorOr<IReadOnlyList<UserProfile>>.ForValue([TestSubscriptions.AUser("1")]));
        await using var provider = BuildWith(directory);
        var resolver = provider.GetRequiredService<ITrafficScopeResolver>();
        await resolver.CompanyOfAsync(_north, _user, Ct);

        // Act
        var company = await resolver.CompanyOfAsync(_north, _user, Ct);

        // Assert
        Assert.Equal("100", company);
        _ = directory.Received(2).GetUsersAsync(Arg.Any<IReadOnlyList<UserId>>(), Ct);
    }

    [Fact]
    public async Task CompanyOfAsync_DirectoryThrows_GivesNoCompanyAndOneWarning()
    {
        // Arrange
        var directory = Substitute.For<IRecipientDirectory>();
        directory.GetUsersAsync(default!, Ct).ThrowsAsyncForAnyArgs(new InvalidOperationException("directory"));
        await using var provider = BuildWith(directory);

        // Act
        var company = await provider.GetRequiredService<ITrafficScopeResolver>().CompanyOfAsync(_north, _user, Ct);

        // Assert
        Assert.Null(company);
        Assert.Equal([LogLevel.Warning], ResolverRecordsOf(provider));
    }

    [Fact]
    public async Task CompanyOfAsync_NoDirectory_GivesNoCompanyAndNoWarningForAUser()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseTrafficMonitoring().UseSubscriptions();
        await using var provider = services.Build();

        // Act
        var company = await provider.GetRequiredService<ITrafficScopeResolver>().CompanyOfAsync(_north, _user, Ct);

        // Assert
        Assert.Null(company);
        Assert.Empty(ResolverRecordsOf(provider));
    }

    private static IRecipientDirectory ADirectory()
    {
        var directory = Substitute.For<IRecipientDirectory>();
        directory.GetUsersAsync(default!, Ct).ReturnsForAnyArgs(call => ErrorOr<IReadOnlyList<UserProfile>>.ForValue(
            [.. call.Arg<IReadOnlyList<UserId>>().Select(static user => user.Value switch
            {
                "1" => TestSubscriptions.AUser("1", company: "100"),
                "2" => TestSubscriptions.AUser("2", company: null),
                _ => null,
            }).OfType<UserProfile>()]));
        return directory;
    }

    private static ServiceProvider BuildWith(IRecipientDirectory directory, bool subscriptionsFirst = false)
    {
        var services = TestHost.CreateServices();
        var builder = services.AddMsgHatch();
        _ = subscriptionsFirst ? builder.UseSubscriptions().UseTrafficMonitoring() : builder.UseTrafficMonitoring().UseSubscriptions();
        builder.UseRecipientDirectory((_, _) => directory);
        return services.Build();
    }

    private static List<LogLevel> ResolverRecordsOf(IServiceProvider provider) =>
        [.. provider.LogRecords().Where(static record => record.Id.Id == 1138).Select(static record => record.Level)];
}
