using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Subscriptions.DependencyInjection;
using MsgHatch.Subscriptions.Tests.Unit.TestTypes;
using NSubstitute;

namespace MsgHatch.Subscriptions.Tests.Unit;

/// <summary>The standard logging wrapper tests for <see cref="IRecipientDirectory"/>.</summary>
public sealed class RecipientDirectoryLoggingWrapperUnitTests
{
    private const string _userEmail = "client1@acme.example";
    private const string _companyEmail = "admin@acme.example";
    private const string _companyId = "100";
    private static readonly TenantKey _t1 = TenantKey.For(new TenantId("t1"));
    private static readonly IReadOnlyList<UserProfile> _users =
        [TestSubscriptions.AUser("1", email: _userEmail), TestSubscriptions.AUser("2", uiLanguage: "hu")];

    private static readonly IReadOnlyList<CompanyProfile> _companies = [TestSubscriptions.ACompany(email: _companyEmail)];
    private static readonly UserId[] _userIds = [new("1"), new("2")];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static TheoryData<string, object?> SuccessRows => new()
    {
        { "GetUsers", _users },
        { "GetCompanyUsers", _users },
        { "GetCompanies", _companies },
    };

    public static TheoryData<string, int> SuccessEventRows => new()
    {
        { "GetUsers", 1112 },
        { "GetCompanyUsers", 1114 },
        { "GetCompanies", 1116 },
    };

    public static TheoryData<string, int, LogLevel, int> ErrorRows
    {
        get
        {
            var rows = new TheoryData<string, int, LogLevel, int>();
            foreach (var (operation, eventId) in new[] { ("GetUsers", 1113), ("GetCompanyUsers", 1115), ("GetCompanies", 1117) })
            {
                rows.Add(operation, FailureTypes.Unavailable.Code, LogLevel.Warning, eventId);
                rows.Add(operation, FailureTypes.NotFound.Code, LogLevel.Error, eventId);
                rows.Add(operation, FailureTypes.OperationCancelled.Code, LogLevel.Information, eventId);
            }

            return rows;
        }
    }

    public static TheoryData<string> Operations => ["GetUsers", "GetCompanyUsers", "GetCompanies"];

    [Theory]
    [MemberData(nameof(SuccessRows))]
    public async Task Operation_InnerSuccess_ReturnsTheResultUnchanged(string operation, object? expected)
    {
        // Arrange
        var inner = ADirectory(error: null);
        await using var provider = BuildWith(inner);
        await using var scope = provider.CreateAsyncScope();

        // Act
        var result = await CallAsync(scope.ServiceProvider.GetRequiredKeyedService<IRecipientDirectory>(_t1), operation);

        // Assert
        Assert.Equal((operation, true, (Failure?)null), (operation, ReferenceEquals(expected, result.Value), result.Failure));
        await ReceivedOneCallAsync(inner, operation);
    }

    [Theory]
    [MemberData(nameof(Operations))]
    public async Task Operation_InnerError_ReturnsTheSameError(string operation)
    {
        // Arrange
        var error = new Failure(FailureTypes.Unavailable);
        var inner = ADirectory(error);
        await using var provider = BuildWith(inner);
        await using var scope = provider.CreateAsyncScope();

        // Act
        var result = await CallAsync(scope.ServiceProvider.GetRequiredKeyedService<IRecipientDirectory>(_t1), operation);

        // Assert
        Assert.Equal((operation, true), (operation, ReferenceEquals(error, result.Failure)));
        await ReceivedOneCallAsync(inner, operation);
    }

    [Theory]
    [MemberData(nameof(SuccessEventRows))]
    public async Task Operation_InnerSuccess_LogsADebugRecordWithItsEventIdAndTheTenantOfTheKey(string operation, int eventId)
    {
        // Arrange
        var inner = ADirectory(error: null);
        await using var provider = BuildWith(inner);
        await using var scope = provider.CreateAsyncScope();

        // Act
        await CallAsync(scope.ServiceProvider.GetRequiredKeyedService<IRecipientDirectory>(_t1), operation);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal((operation, LogLevel.Debug, eventId, "t1"), (operation, record.Level, record.Id.Id, record.GetStructuredStateValue("Tenant")));
        await ReceivedOneCallAsync(inner, operation);
    }

    [Theory]
    [MemberData(nameof(ErrorRows))]
    public async Task Operation_InnerError_LogsTheLevelOfTheErrorWithItsEventId(string operation, int errorCode, LogLevel level, int eventId)
    {
        // Arrange
        var inner = ADirectory(new Failure(FailureTypeOf(errorCode)));
        await using var provider = BuildWith(inner);
        await using var scope = provider.CreateAsyncScope();

        // Act
        await CallAsync(scope.ServiceProvider.GetRequiredKeyedService<IRecipientDirectory>(_t1), operation);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal((operation, errorCode, level, eventId), (operation, errorCode, record.Level, record.Id.Id));
        await ReceivedOneCallAsync(inner, operation);
    }

    [Theory]
    [MemberData(nameof(Operations))]
    public async Task Operation_ProfilesWithEmailAddresses_NoLogRecordContainsAnAddress(string operation)
    {
        // Arrange
        var inner = ADirectory(error: null);
        await using var provider = BuildWith(inner);
        await using var scope = provider.CreateAsyncScope();

        // Act
        await CallAsync(scope.ServiceProvider.GetRequiredKeyedService<IRecipientDirectory>(_t1), operation);

        // Assert
        Assert.Equal(
            (operation, 1, false),
            (operation, provider.LogRecords().Count, provider.LogRecords().Any(static record => record.ContainsText(_userEmail) || record.ContainsText(_companyEmail))));
        await ReceivedOneCallAsync(inner, operation);
    }

    [Theory]
    [InlineData("GetCompanyUsers", 1114)]
    [InlineData("GetCompanies", 1116)]
    public async Task CompanyOperation_InnerSuccess_LogsTheCompanyId_D37(string operation, int eventId)
    {
        // Arrange
        var inner = ADirectory(error: null);
        await using var provider = BuildWith(inner);
        await using var scope = provider.CreateAsyncScope();

        // Act
        await CallAsync(scope.ServiceProvider.GetRequiredKeyedService<IRecipientDirectory>(_t1), operation);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal((operation, eventId, _companyId), (operation, record.Id.Id, record.GetStructuredStateValue("CompanyId")));
        await ReceivedOneCallAsync(inner, operation);
    }

    [Theory]
    [InlineData("GetCompanyUsers", 1115)]
    [InlineData("GetCompanies", 1117)]
    public async Task CompanyOperation_InnerError_LogsTheCompanyId_D37(string operation, int eventId)
    {
        // Arrange
        var inner = ADirectory(new Failure(FailureTypes.Unavailable));
        await using var provider = BuildWith(inner);
        await using var scope = provider.CreateAsyncScope();

        // Act
        await CallAsync(scope.ServiceProvider.GetRequiredKeyedService<IRecipientDirectory>(_t1), operation);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal((operation, eventId, _companyId), (operation, record.Id.Id, record.GetStructuredStateValue("CompanyId")));
        await ReceivedOneCallAsync(inner, operation);
    }

    [Fact]
    public async Task GetCompaniesAsync_TwoCompanies_LogsTheCountAndNoCompanyId_D37()
    {
        // Arrange
        var inner = ADirectory(error: null);
        await using var provider = BuildWith(inner);
        await using var scope = provider.CreateAsyncScope();
        CompanyId[] companies = [new(_companyId), new("200")];

        // Act
        await scope.ServiceProvider.GetRequiredKeyedService<IRecipientDirectory>(_t1).GetCompaniesAsync(companies, Ct);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal(
            (1116, "1", "2", (string?)null),
            (record.Id.Id, record.GetStructuredStateValue("ProfileCount"), record.GetStructuredStateValue("CompanyCount"),
                record.GetStructuredStateValue("CompanyId")));
        await inner.Received(1).GetCompaniesAsync(companies, Ct);
    }

    [Fact]
    public async Task GetUsersAsync_DirectoryOfNoTenant_LogsNoTenant()
    {
        // Arrange
        const string operation = "GetUsers";
        var inner = ADirectory(error: null);
        await using var provider = BuildWith(inner);
        await using var scope = provider.CreateAsyncScope();

        // Act
        await CallAsync(scope.ServiceProvider.GetRequiredService<IRecipientDirectory>(), operation);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal(((string?)null, 1112), (record.GetStructuredStateValue("Tenant"), record.Id.Id));
        await ReceivedOneCallAsync(inner, operation);
    }

    [Fact]
    public async Task UseRecipientDirectory_EnableLoggingFalse_RegistersNoLoggingWrapper()
    {
        // Arrange
        var inner = ADirectory(error: null);
        await using var provider = BuildWith(inner, enableLogging: false);
        await using var scope = provider.CreateAsyncScope();

        // Act
        var directory = scope.ServiceProvider.GetRequiredKeyedService<IRecipientDirectory>(_t1);

        // Assert
        Assert.Same(inner, directory);
    }

    private static FailureType FailureTypeOf(int code) =>
        new[] { FailureTypes.Unavailable, FailureTypes.NotFound, FailureTypes.OperationCancelled }.Single(type => type.Code == code);

    private static IRecipientDirectory ADirectory(Failure? error)
    {
        var directory = Substitute.For<IRecipientDirectory>();
        directory.GetUsersAsync(default!, default)
            .ReturnsForAnyArgs(error is null ? FailureOr<IReadOnlyList<UserProfile>>.ForValue(_users) : error);
        directory.GetCompanyUsersAsync(default, default)
            .ReturnsForAnyArgs(error is null ? FailureOr<IReadOnlyList<UserProfile>>.ForValue(_users) : error);
        directory.GetCompaniesAsync(default!, default).ReturnsForAnyArgs(error is null ? FailureOr<IReadOnlyList<CompanyProfile>>.ForValue(_companies) : error);
        return directory;
    }

    private static async Task<(object? Value, Failure? Failure)> CallAsync(IRecipientDirectory directory, string operation) =>
        operation switch
        {
            "GetUsers" => Of(await directory.GetUsersAsync(_userIds, Ct)),
            "GetCompanyUsers" => Of(await directory.GetCompanyUsersAsync(new CompanyId(_companyId), Ct)),
            _ => Of(await directory.GetCompaniesAsync([new CompanyId(_companyId)], Ct)),
        };

    private static async Task ReceivedOneCallAsync(IRecipientDirectory inner, string operation)
    {
        switch (operation)
        {
            case "GetUsers":
                await inner.Received(1).GetUsersAsync(_userIds, Ct);
                break;
            case "GetCompanyUsers":
                await inner.Received(1).GetCompanyUsersAsync(new CompanyId(_companyId), Ct);
                break;
            default:
                await inner.Received(1).GetCompaniesAsync(Arg.Is<IReadOnlyList<CompanyId>>(static companies => companies.SequenceEqual(new[] { new CompanyId(_companyId) })), Ct);
                break;
        }
    }

    private static (object? Value, Failure? Failure) Of<T>(FailureOr<T> result) => result.IsFailure ? (null, result.Failure) : (result.Value, null);

    private static ServiceProvider BuildWith(IRecipientDirectory inner, bool enableLogging = true)
    {
        var services = TestHost.CreateServices();
        services.AddMsgHatch(o => o.EnableLogging = enableLogging).UseRecipientDirectory((_, _) => inner);
        return services.Build();
    }
}
