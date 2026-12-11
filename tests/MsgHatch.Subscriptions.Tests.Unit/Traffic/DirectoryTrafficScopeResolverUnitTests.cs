using System.Globalization;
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
/// The companies of the traffic rows that <c>UseSubscriptions</c> selects (D345, D555): the id of a company target, and the
/// company of a user from the recipient directory of the tenant, with one read for each call, which the resolver keeps for 10
/// minutes and for at most 10,000 users (C-13).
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
    public async Task CompaniesOfAsync_Target_GivesTheCompanyOfTheTarget(string row, DeliveryTarget target, string? expected)
    {
        // Arrange
        var directory = ADirectory();
        await using var provider = BuildWith(directory);

        // Act
        var companies = await provider.GetRequiredService<ITrafficScopeResolver>().CompaniesOfAsync(_north, [target], Ct);

        // Assert
        Assert.Equal((row, expected), (row, Assert.Single(companies)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CompaniesOfAsync_SameUserTwoTimes_ReadsTheDirectoryOneTime(bool subscriptionsFirst)
    {
        // Arrange
        var directory = ADirectory();
        await using var provider = BuildWith(directory, subscriptionsFirst);
        var resolver = provider.GetRequiredService<ITrafficScopeResolver>();

        // Act
        var companies = (await CompanyOfAsync(resolver, _user), await CompanyOfAsync(resolver, _user));

        // Assert
        Assert.Equal(("100", "100"), companies);
        _ = directory.Received(1).GetUsersAsync(Arg.Any<IReadOnlyList<UserId>>(), Ct);
    }

    [Fact]
    public async Task CompaniesOfAsync_UnknownUserTwoTimes_ReadsTheDirectoryTwoTimes_C13()
    {
        // Arrange
        var directory = ADirectory();
        await using var provider = BuildWith(directory);
        var resolver = provider.GetRequiredService<ITrafficScopeResolver>();
        var unknown = new DeliveryTarget(DeliveryTargetKind.User, "3");

        // Act
        var companies = (await CompanyOfAsync(resolver, unknown), await CompanyOfAsync(resolver, unknown));

        // Assert
        Assert.Equal(((string?)null, (string?)null), companies);
        _ = directory.Received(2).GetUsersAsync(Arg.Any<IReadOnlyList<UserId>>(), Ct);
    }

    [Theory]
    [InlineData(599, 1)]
    [InlineData(600, 2)]
    public async Task CompaniesOfAsync_SameUserAfterAWait_ReadsTheDirectoryAgainAfterTenMinutes_C13(int seconds, int expectedReads)
    {
        // Arrange
        var directory = ADirectory();
        var time = TestHost.NewFakeTime();
        await using var provider = BuildWith(directory, time: time);
        var resolver = provider.GetRequiredService<ITrafficScopeResolver>();
        await CompanyOfAsync(resolver, _user);
        time.Advance(TimeSpan.FromSeconds(seconds));

        // Act
        var company = await CompanyOfAsync(resolver, _user);

        // Assert
        Assert.Equal("100", company);
        _ = directory.Received(expectedReads).GetUsersAsync(Arg.Any<IReadOnlyList<UserId>>(), Ct);
    }

    [Theory]
    [InlineData(10_000, 1)]
    [InlineData(10_001, 2)]
    public async Task CompaniesOfAsync_FirstUserAfterOtherUsers_ReadsItAgainOnlyAboveTheLimitOf10000Users_C13(int users, int expectedReads)
    {
        // Arrange
        var directory = ADirectoryOfEachUser();
        await using var provider = BuildWith(directory);
        var resolver = provider.GetRequiredService<ITrafficScopeResolver>();
        await ResolveUsersAsync(resolver, users);

        // Act
        var company = await CompanyOfAsync(resolver, _user);

        // Assert
        Assert.Equal("100", company);
        _ = directory.Received(expectedReads).GetUsersAsync(Arg.Is<IReadOnlyList<UserId>>(static read => read[0].Value == "1"), Ct);
    }

    [Fact]
    public async Task CompaniesOfAsync_DirectoryError_GivesNoCompanyAndOneWarningWithTheUser_D37()
    {
        // Arrange
        var directory = Substitute.For<IRecipientDirectory>();
        directory.GetUsersAsync(default!, Ct).ReturnsForAnyArgs(new Failure(FailureTypes.Unavailable));
        await using var provider = BuildWith(directory);

        // Act
        var company = await CompanyOfAsync(provider.GetRequiredService<ITrafficScopeResolver>(), _user);

        // Assert
        Assert.Null(company);
        Assert.Equal([(LogLevel.Warning, (string?)_user.Id, (string?)"1")], ResolverRecordsOf(provider));
    }

    [Fact]
    public async Task CompaniesOfAsync_AfterADirectoryError_ReadsTheDirectoryAgain()
    {
        // Arrange
        var directory = Substitute.For<IRecipientDirectory>();
        directory.GetUsersAsync(default!, Ct).ReturnsForAnyArgs(
            new Failure(FailureTypes.Unavailable), FailureOr<IReadOnlyList<UserProfile>>.ForValue([TestSubscriptions.AUser("1")]));
        await using var provider = BuildWith(directory);
        var resolver = provider.GetRequiredService<ITrafficScopeResolver>();
        await CompanyOfAsync(resolver, _user);

        // Act
        var company = await CompanyOfAsync(resolver, _user);

        // Assert
        Assert.Equal("100", company);
        _ = directory.Received(2).GetUsersAsync(Arg.Any<IReadOnlyList<UserId>>(), Ct);
    }

    [Fact]
    public async Task CompaniesOfAsync_DirectoryThrows_GivesNoCompanyAndOneWarningWithTheUser_D37()
    {
        // Arrange
        var directory = Substitute.For<IRecipientDirectory>();
        directory.GetUsersAsync(default!, Ct).ThrowsAsyncForAnyArgs(new InvalidOperationException("directory"));
        await using var provider = BuildWith(directory);

        // Act
        var company = await CompanyOfAsync(provider.GetRequiredService<ITrafficScopeResolver>(), _user);

        // Assert
        Assert.Null(company);
        Assert.Equal([(LogLevel.Warning, (string?)_user.Id, (string?)"1")], ResolverRecordsOf(provider));
    }

    [Fact]
    public async Task CompaniesOfAsync_TargetsOf3Users_MakesOneDirectoryCall()
    {
        // Arrange
        var directory = ADirectory();
        await using var provider = BuildWith(directory);
        DeliveryTarget[] targets =
        [
            new(DeliveryTargetKind.User, "1"), new(DeliveryTargetKind.Company, "200"), new(DeliveryTargetKind.User, "2"),
            new(DeliveryTargetKind.User, "3"), new(DeliveryTargetKind.User, "1"),
        ];

        // Act
        var companies = await provider.GetRequiredService<ITrafficScopeResolver>().CompaniesOfAsync(_north, targets, Ct);

        // Assert
        Assert.Equal(["100", "200", null, null, "100"], companies);
        _ = directory.Received(1).GetUsersAsync(Arg.Any<IReadOnlyList<UserId>>(), Ct);
        _ = directory.Received(1).GetUsersAsync(
            Arg.Is<IReadOnlyList<UserId>>(static read => string.Join(",", read.Select(static user => user.Value)) == "1,2,3"), Ct);
    }

    [Fact]
    public async Task CompaniesOfAsync_DirectoryErrorForTwoUsers_GivesNoCompanyAndOneWarningWithTheCountAndNoUser_D37()
    {
        // Arrange
        var directory = Substitute.For<IRecipientDirectory>();
        directory.GetUsersAsync(default!, Ct).ReturnsForAnyArgs(new Failure(FailureTypes.Unavailable));
        await using var provider = BuildWith(directory);
        DeliveryTarget[] targets = [new(DeliveryTargetKind.User, "1"), new(DeliveryTargetKind.User, "2")];

        // Act
        var companies = await provider.GetRequiredService<ITrafficScopeResolver>().CompaniesOfAsync(_north, targets, Ct);

        // Assert
        Assert.Equal([null, null], companies);
        Assert.Equal([(LogLevel.Warning, (string?)null, (string?)"2")], ResolverRecordsOf(provider));
    }

    [Fact]
    public async Task CompaniesOfAsync_NoDirectory_GivesNoCompanyAndNoWarningForAUser()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseTrafficMonitoring().UseSubscriptions();
        await using var provider = services.Build();

        // Act
        var company = await CompanyOfAsync(provider.GetRequiredService<ITrafficScopeResolver>(), _user);

        // Assert
        Assert.Null(company);
        Assert.Empty(ResolverRecordsOf(provider));
    }

    private static IRecipientDirectory ADirectory()
    {
        var directory = Substitute.For<IRecipientDirectory>();
        directory.GetUsersAsync(default!, Ct).ReturnsForAnyArgs(call => FailureOr<IReadOnlyList<UserProfile>>.ForValue(
            [.. call.Arg<IReadOnlyList<UserId>>().Select(static user => user.Value switch
            {
                "1" => TestSubscriptions.AUser("1", company: "100"),
                "2" => TestSubscriptions.AUser("2", company: null),
                _ => null,
            }).OfType<UserProfile>()]));
        return directory;
    }

    /// <summary>A directory that finds each user, in the company 100.</summary>
    private static IRecipientDirectory ADirectoryOfEachUser()
    {
        var directory = Substitute.For<IRecipientDirectory>();
        directory.GetUsersAsync(default!, Ct).ReturnsForAnyArgs(call => FailureOr<IReadOnlyList<UserProfile>>.ForValue(
            [.. call.Arg<IReadOnlyList<UserId>>().Select(static user => TestSubscriptions.AUser(user.Value, company: "100"))]));
        return directory;
    }

    /// <summary>Resolves the users 1 to <paramref name="count"/> with one call.</summary>
    private static async Task ResolveUsersAsync(ITrafficScopeResolver resolver, int count) =>
        await resolver.CompaniesOfAsync(
            _north, [.. Enumerable.Range(1, count).Select(static user => new DeliveryTarget(DeliveryTargetKind.User, user.ToString(CultureInfo.InvariantCulture)))], Ct);

    /// <summary>Gives the company of one target with one call.</summary>
    private static async Task<string?> CompanyOfAsync(ITrafficScopeResolver resolver, DeliveryTarget target) =>
        Assert.Single(await resolver.CompaniesOfAsync(_north, [target], Ct));

    private static ServiceProvider BuildWith(IRecipientDirectory directory, bool subscriptionsFirst = false, TimeProvider? time = null)
    {
        var services = TestHost.CreateServices(time);
        var builder = services.AddMsgHatch();
        _ = subscriptionsFirst ? builder.UseSubscriptions().UseTrafficMonitoring() : builder.UseTrafficMonitoring().UseSubscriptions();
        builder.UseRecipientDirectory((_, _) => directory);
        return services.Build();
    }

    private static List<(LogLevel Level, string? UserId, string? UserCount)> ResolverRecordsOf(IServiceProvider provider) =>
        [.. provider.LogRecords().Where(static record => record.Id.Id == 1138)
            .Select(static record => (record.Level, record.GetStructuredStateValue("UserId"), record.GetStructuredStateValue("UserCount")))];
}
