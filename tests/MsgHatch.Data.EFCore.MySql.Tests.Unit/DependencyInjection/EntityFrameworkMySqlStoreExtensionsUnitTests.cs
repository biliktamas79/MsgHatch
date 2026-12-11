using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MsgHatch.Data.EFCore.MySql.Tests.Unit.TestTypes;
using MsgHatch.Data.EFCore.Tests.Unit.TestTypes;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Persistence;
using MsgHatch.Tests.Unit.TestTypes;
using MySqlConnector;

namespace MsgHatch.Data.EFCore.MySql.Tests.Unit.DependencyInjection;

/// <summary>
/// <c>UseEntityFrameworkMySqlStores</c> with no database (D318, D320, D322): the startup validation, the model has no
/// pending change against the migrations of the package, the startup check of <c>RequireCurrentSchema</c> with a doubled
/// history of the migrations, and the error of a missing table with a doubled connection. No test opens a connection, so
/// the connection string names a closed port.
/// </summary>
public sealed partial class EntityFrameworkMySqlStoreExtensionsUnitTests
{
    private const string _connectionString = "Server=127.0.0.1;Port=1;Database=setup";

    public static TheoryData<string?, string?> ModelRows => new()
    {
        { null, null },
        { "utf8mb4_0900_as_cs", null },
        { null, "json" },
    };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task UseEntityFrameworkMySqlStores_Alone_PassesTheStartupValidation()
    {
        // Arrange
        await using var provider = MigratedStores.Build(_connectionString);

        // Act
        var exception = Record.Exception(provider.GetRequiredService<IStartupValidator>().Validate);

        // Assert
        Assert.Null(exception);
    }

    [Fact]
    public async Task UseEntityFrameworkMySqlStores_SchemaThatIsNotTheDefault_FailsTheStartupValidation()
    {
        // Arrange
        await using var provider = MigratedStores.Build(_connectionString, static o => o.Schema = "other");

        // Act
        var exception = Record.Exception(provider.GetRequiredService<IStartupValidator>().Validate);

        // Assert
        Assert.Contains("Schema", Assert.Single(Assert.IsType<OptionsValidationException>(exception).Failures), StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(ModelRows))]
    public async Task HasPendingModelChanges_CollationAndJsonTypeOfTheOptions_HasNoChangeAgainstTheMigrationsOfThePackage(string? collation, string? json)
    {
        // Arrange
        await using var provider = MigratedStores.Build(
            _connectionString, o => (o.TextCollation, o.JsonColumnType) = (collation, json));
        await using var context = await provider.GetRequiredService<IDbContextFactory<MsgHatchDbContext>>().CreateDbContextAsync(Ct);

        // Act
        var hasChanges = context.Database.HasPendingModelChanges();

        // Assert
        Assert.False(hasChanges);
    }

    [Fact]
    public async Task GetMigrations_OfThePackage_IsOnlyInitial()
    {
        // Arrange
        await using var provider = MigratedStores.Build(_connectionString);
        await using var context = await provider.GetRequiredService<IDbContextFactory<MsgHatchDbContext>>().CreateDbContextAsync(Ct);

        // Act
        string[] names = [.. context.Database.GetMigrations().Select(static id => id[(id.IndexOf('_') + 1)..])];

        // Assert
        Assert.Equal(["Initial"], names);
    }

    [Fact]
    public async Task RequireCurrentSchema_MigrationThatIsNotApplied_FailsTheStartupWithTheContextAndTheMigration()
    {
        // Arrange
        await using var provider = MigratedStores.BuildWithDoubles(
            _connectionString, static o => o.ReplaceService<IHistoryRepository, NoAppliedMigrations>(), static o => o.RequireCurrentSchema = true);

        // Act
        var exception = Record.Exception(provider.GetRequiredService<IStartupValidator>().Validate);

        // Assert
        var failure = Assert.Single(Assert.IsType<OptionsValidationException>(exception).Failures);
        Assert.Equal(
            (true, true),
            (failure.Contains(nameof(MsgHatchDbContext), StringComparison.Ordinal), failure.Contains("_Initial", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Stores_DatabaseWithNoMigrations_GiveValidationFailed()
    {
        // Arrange
        var missingTable = new FailingConnectionInterceptor(TestMySqlExceptions.AMySqlException(MySqlErrorCode.NoSuchTable));
        await using var provider = MigratedStores.BuildWithDoubles(_connectionString, o => o.AddInterceptors(missingTable));
        var contexts = provider.GetRequiredService<IDbContextFactory<MsgHatchDbContext>>();
        var json = new MsgHatchJson(TestContentTypes.ARegistry());
        var now = TestHost.Start.UtcDateTime;

        // Act
        var inbox = await new EntityFrameworkInboxStore(contexts, json).ClaimDueAsync(10, now, TimeSpan.FromSeconds(30), Ct);
        var outbox = await new EntityFrameworkOutboxStore(contexts, json).ClaimDueAsync(TestChannel.Id, 10, now, TimeSpan.FromSeconds(30), Ct);
        var registry = await new EntityFrameworkRegistrySettingsStore(contexts).GetEntriesAsync(Ct);

        // Assert
        Assert.Equal(
            (FailureTypes.ValidationFailed, FailureTypes.ValidationFailed, FailureTypes.ValidationFailed, 3),
            (inbox.Failure?.Type, outbox.Failure?.Type, registry.Failure?.Type, missingTable.Opens));
    }

    [Fact]
    public async Task Stores_ProviderExceptionWithAMarkerInTheText_GiveTheTypeNameAndTheCodeAsTheMessage_D490()
    {
        // Arrange
        var failure = TestMySqlExceptions.AMySqlException(MySqlErrorCode.NoSuchTable, "The table marker-7f3a does not exist.");
        await using var provider = MigratedStores.BuildWithDoubles(_connectionString, o => o.AddInterceptors(new FailingConnectionInterceptor(failure)));
        var contexts = provider.GetRequiredService<IDbContextFactory<MsgHatchDbContext>>();
        var json = new MsgHatchJson(TestContentTypes.ARegistry());

        // Act
        var inbox = await new EntityFrameworkInboxStore(contexts, json).ClaimDueAsync(10, TestHost.Start.UtcDateTime, TimeSpan.FromSeconds(30), Ct);

        // Assert
        Assert.Equal(("MySqlException (1146)", (Exception)failure), (inbox.Failure?.Message, inbox.Failure?.Exception));
    }
}
