using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;
using MsgHatch.Domain.Persistence;
using MsgHatch.Tests.Unit.TestTypes;
using NSubstitute;

namespace MsgHatch.Tests.Unit.Management;

/// <summary>The logging wrappers of the tenant queries and commands (events 2925 to 2930, D394), with the tenant of the key.</summary>
public sealed class TenantLoggingWrappersUnitTests
{
    private static readonly TenantEntry _entry = new()
    {
        Tenant = new TenantId("north"),
        DisplayName = "North shops",
        Description = "Secret plan",
        Revision = 2,
        LastModifiedAtUtc = TestHost.Start.UtcDateTime,
    };

    public static TheoryData<string, bool, int, LogLevel> CallRows => new()
    {
        { nameof(ITenantQueries.GetTenantsAsync), true, 2925, LogLevel.Debug },
        { nameof(ITenantQueries.GetTenantsAsync), false, 2926, LogLevel.Warning },
        { nameof(ITenantQueries.GetTenantAsync), true, 2927, LogLevel.Debug },
        { nameof(ITenantQueries.GetTenantAsync), false, 2928, LogLevel.Warning },
        { nameof(ITenantCommands.SaveTenantAsync), true, 2929, LogLevel.Information },
        { nameof(ITenantCommands.SaveTenantAsync), false, 2930, LogLevel.Warning },
        { nameof(ITenantCommands.DeleteTenantAsync), true, 2929, LogLevel.Information },
        { nameof(ITenantCommands.DeleteTenantAsync), false, 2930, LogLevel.Warning },
    };

    [Theory]
    [MemberData(nameof(CallRows))]
    public async Task Member_SuccessOrTransientError_LogsItsEventWithTheTenantOfTheKeyAndNoDisplayName(string member, bool success, int eventId, LogLevel level)
    {
        // Arrange
        var error = success ? null : new Failure(FailureTypes.Unavailable, "The store is not available.");
        await using var provider = BuildWith(AQueries(error), ACommands(error));
        await using var scope = provider.CreateAsyncScope();

        // Act
        await CallAsync(scope.ServiceProvider, member);

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal(
            (eventId, level, "t1", false, false),
            (record.Id.Id, record.Level, record.GetStructuredStateValue("Tenant"), record.ContainsText(_entry.DisplayName!), record.ContainsText(_entry.Description!)));
    }

    [Fact]
    public async Task SaveTenantAsync_Success_LogsTheTenantIdAndTheNewRevision()
    {
        // Arrange
        await using var provider = BuildWith(AQueries(error: null), ACommands(error: null));
        await using var scope = provider.CreateAsyncScope();

        // Act
        await CallAsync(scope.ServiceProvider, nameof(ITenantCommands.SaveTenantAsync));

        // Assert
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal(("north", "3"), (record.GetStructuredStateValue("Entry"), record.GetStructuredStateValue("Revision")));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task CallAsync(IServiceProvider services, string member)
    {
        var queries = services.GetRequiredKeyedService<ITenantQueries>(TenantTestHost.T1);
        var commands = services.GetRequiredKeyedService<ITenantCommands>(TenantTestHost.T1);
        _ = member switch
        {
            nameof(ITenantQueries.GetTenantsAsync) => (await queries.GetTenantsAsync(new TenantQuery {  }, Ct)).IsFailure,
            nameof(ITenantQueries.GetTenantAsync) => (await queries.GetTenantAsync(_entry.Tenant, Ct)).IsFailure,
            nameof(ITenantCommands.SaveTenantAsync) => (await commands.SaveTenantAsync(_entry, Ct)).IsFailure,
            _ => await commands.DeleteTenantAsync(_entry.Tenant, Ct) is not null,
        };
    }

    private static ITenantQueries AQueries(Failure? error)
    {
        var queries = Substitute.For<ITenantQueries>();
        queries.GetTenantsAsync(default!, default).ReturnsForAnyArgs(ValueTask.FromResult(
            error is null ? FailureOr<TenantPage>.ForValue(new TenantPage([_entry], Next: null)) : FailureOr<TenantPage>.ForFailure(error)));
        queries.GetTenantAsync(default, default).ReturnsForAnyArgs(ValueTask.FromResult(
            error is null ? FailureOr<TenantEntry>.ForValue(_entry) : FailureOr<TenantEntry>.ForFailure(error)));
        return queries;
    }

    private static ITenantCommands ACommands(Failure? error)
    {
        var commands = Substitute.For<ITenantCommands>();
        commands.SaveTenantAsync(default!, default).ReturnsForAnyArgs(ValueTask.FromResult(
            error is null ? FailureOr<TenantEntry>.ForValue(_entry with { Revision = 3 }) : FailureOr<TenantEntry>.ForFailure(error)));
        commands.DeleteTenantAsync(default, default).ReturnsForAnyArgs(ValueTask.FromResult(error));
        return commands;
    }

    private static ServiceProvider BuildWith(ITenantQueries queries, ITenantCommands commands)
    {
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseTenantQueries((_, _) => queries).UseTenantCommands((_, _) => commands);
        return services.Build();
    }
}
