using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MsgHatch.Data.EFCore.DependencyInjection;
using MsgHatch.Data.EFCore.SqlServer.Tests.Integration.TestTypes;
using MsgHatch.Data.EFCore.Tests.Integration.TestTypes;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Persistence;
using MsgHatch.Domain.Tests.Unit.TestTypes;

namespace MsgHatch.Data.EFCore.SqlServer.Tests.Integration.DependencyInjection;

/// <summary>
/// <c>UseEntityFrameworkSqlServerStores</c> and the migration step on SQL Server (D318, D320): the migrations of the
/// package create the schema of the options, the model has no pending change against them, and the script and a migration
/// with its own provider setup give the same schema. Each test has its own database.
/// </summary>
public sealed class EntityFrameworkSqlServerStoreExtensionsIntegTests(SqlServerFixture server)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task MigrateMsgHatchAsync_EmptyDatabaseAndASchemaOfTheOption_CreatesTheTablesAndTheHistoryTableInThatSchema()
    {
        // Arrange
        const string schema = "other";
        var database = server.Database("schema");
        await using var provider = MigratedStores.Build(database.ConnectionString, static o => o.Schema = schema);

        // Act
        await provider.MigrateMsgHatchAsync(ct: Ct);

        // Assert
        Assert.Equal(
            [[schema, "__StoreMigrations"], [schema, "ChannelEntry"], [schema, "ChannelState"], [schema, "Inbox"],
                [schema, "MessageTypeEntry"], [schema, "Outbox"], [schema, "TenantEntry"]],
            await database.RowsAsync("SELECT TABLE_SCHEMA, TABLE_NAME FROM INFORMATION_SCHEMA.TABLES ORDER BY TABLE_SCHEMA, TABLE_NAME", Ct));
    }

    [Fact]
    public async Task MigrateMsgHatchAsync_SecondCall_ChangesNothing()
    {
        // Arrange
        var database = server.Database("twice");
        await using var provider = MigratedStores.Build(database.ConnectionString);
        await provider.MigrateMsgHatchAsync(ct: Ct);
        var schema = await SchemaOfAsync(database);

        // Act
        await provider.MigrateMsgHatchAsync(ct: Ct);

        // Assert
        Assert.Equal(schema, await SchemaOfAsync(database));
    }

    [Fact]
    public async Task MigrateMsgHatchAsync_OwnProviderSetup_MigratesItsOwnDatabaseAndTheStoresKeepTheirs()
    {
        // Arrange
        var stores = server.Database("own_stores");
        var migration = server.Database("own_migration");
        await stores.CreateEmptyAsync(Ct);
        await using var provider = MigratedStores.Build(stores.ConnectionString);

        // Act
        await provider.MigrateMsgHatchAsync(o => o.UseSqlServer(migration.ConnectionString), Ct);

        // Assert
        await using var context = await provider.GetRequiredService<IDbContextFactory<MsgHatchDbContext>>().CreateDbContextAsync(Ct);
        Assert.Equal(
            (6, 0, new SqlConnectionStringBuilder(stores.ConnectionString).InitialCatalog),
            ((await migration.RowsAsync("SELECT TABLE_NAME FROM INFORMATION_SCHEMA.TABLES", Ct)).Count,
                (await stores.RowsAsync("SELECT TABLE_NAME FROM INFORMATION_SCHEMA.TABLES", Ct)).Count, context.Database.GetDbConnection().Database));
    }

    [Fact]
    public async Task ScriptMsgHatchMigrations_EmptyDatabase_CreatesTheSchemaOfTheMigrationsAndASecondRunChangesNothing()
    {
        // Arrange
        var scripted = server.Database("script");
        var migrated = server.Database("script_migrated");
        await scripted.CreateEmptyAsync(Ct);
        await using var provider = MigratedStores.Build(scripted.ConnectionString);
        await using (var migrating = MigratedStores.Build(migrated.ConnectionString))
        {
            await migrating.MigrateMsgHatchAsync(ct: Ct);
        }

        var script = provider.ScriptMsgHatchMigrations();

        // Act
        await SqlServerSchema.RunScriptAsync(scripted, script, Ct);
        var afterFirstRun = await SchemaOfAsync(scripted);
        await SqlServerSchema.RunScriptAsync(scripted, script, Ct);

        // Assert
        Assert.Equal(await SchemaOfAsync(migrated), afterFirstRun);
        Assert.Equal(afterFirstRun, await SchemaOfAsync(scripted));
    }

    [Fact]
    public async Task RequireCurrentSchema_EachMigrationApplied_PassesTheStartup()
    {
        // Arrange
        var database = server.Database("require_applied");
        await using var provider = MigratedStores.Build(database.ConnectionString, static o => o.RequireCurrentSchema = true);
        await provider.MigrateMsgHatchAsync(ct: Ct);

        // Act
        var exception = Record.Exception(provider.GetRequiredService<IStartupValidator>().Validate);

        // Assert
        Assert.Null(exception);
    }

    [Fact]
    public async Task MigrateMsgHatchAsync_CaseSensitiveCollationOfTheOption_KeepsTwoTenantsThatDifferOnlyInCaseApart()
    {
        // Arrange
        const string collation = "Latin1_General_100_CS_AS";
        const string lowerTenant = "t1";
        const string upperTenant = "T1";
        var database = server.Database("collation");
        await using var provider = MigratedStores.Build(database.ConnectionString, static o => o.TextCollation = collation);
        await provider.MigrateMsgHatchAsync(ct: Ct);
        var store = new EntityFrameworkInboxStore(
            provider.GetRequiredService<IDbContextFactory<MsgHatchDbContext>>(), new MsgHatchJson(TestContentTypes.ARegistry()));
        var lower = TestMessages.AReceivedMessage(new TestEvent("text"), new TenantId(lowerTenant));
        var upper = TestMessages.AReceivedMessage(new TestEvent("text"), new TenantId(upperTenant), delivery: lower.Delivery);

        // Act
        await store.For(TenantKey.For(lower.Tenant)).AddAsync(lower, Ct);
        await store.For(TenantKey.For(upper.Tenant)).AddAsync(upper, Ct);

        // Assert
        Assert.Equal(
            [[lowerTenant, collation], [upperTenant, collation]],
            await database.RowsAsync(
                """
                SELECT TenantId, (SELECT COLLATION_NAME FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_NAME = 'Inbox' AND COLUMN_NAME = 'TenantId')
                FROM [msghatch].[Inbox] ORDER BY Sequence
                """,
                Ct));
    }

    [Theory]
    [InlineData(null, "nvarchar")]
    [InlineData("json", "json")]
    public async Task MigrateMsgHatchAsync_JsonColumnTypeOfTheOption_IsTheTypeOfEachJsonColumnWithNoPendingModelChange(string? option, string expected)
    {
        // Arrange
        var database = server.Database($"json_{expected}");
        await using var provider = MigratedStores.Build(database.ConnectionString, o => o.JsonColumnType = option);
        await using var context = await provider.GetRequiredService<IDbContextFactory<MsgHatchDbContext>>().CreateDbContextAsync(Ct);

        // Act
        await provider.MigrateMsgHatchAsync(ct: Ct);

        // Assert
        Assert.Equal(
            [["Inbox.Content", expected], ["Inbox.LastError", "nvarchar"],
                ["MessageTypeEntry.DisabledChannels", expected], ["Outbox.Content", expected], ["Outbox.LastError", "nvarchar"], ["Outbox.Trace", expected],
                ["Outbox.Tries", expected]],
            await database.RowsAsync(
                """
                SELECT TABLE_NAME + '.' + COLUMN_NAME, DATA_TYPE FROM INFORMATION_SCHEMA.COLUMNS
                WHERE TABLE_SCHEMA = 'msghatch' AND COLUMN_NAME IN ('Content', 'Trace', 'Tries', 'DisabledChannels', 'LastError')
                ORDER BY TABLE_NAME + '.' + COLUMN_NAME COLLATE Latin1_General_100_BIN2
                """,
                Ct));
        Assert.False(context.Database.HasPendingModelChanges());
    }

    [Fact]
    public async Task AddAsync_TargetIdLongerThanItsColumn_GivesValidationFailed()
    {
        // Arrange
        var database = MigratedStores.Of(server, "truncation");
        await database.ResetAsync(Ct);
        var store = new EntityFrameworkOutboxStore(MigratedStores.ContextsOf(database), new MsgHatchJson(TestContentTypes.ARegistry()));
        var message = TestMessages.AnOutgoingMessage(targetId: new string('u', 300));

        // Act
        var error = await store.For(TenantKey.None).AddAsync([message], Ct);

        // Assert
        Assert.Equal(Errors.ValidationFailed, error?.Type);
    }

    [Fact]
    public async Task MigrateAsync_FlagsAsNumberDownAndUpWithANormalAndATestMessage_KeepsTheTestFlagOfEachMessage_D375()
    {
        // Arrange
        const string flags = "SELECT 'Inbox', Flags FROM [msghatch].[Inbox] UNION ALL SELECT 'Outbox', Flags FROM [msghatch].[Outbox] ORDER BY 1, 2";
        var database = server.Database("flags_as_number");
        await using var provider = MigratedStores.Build(database.ConnectionString);
        await provider.MigrateMsgHatchAsync(ct: Ct);
        await FlagsMigrationData.AddANormalAndATestMessageAsync(provider, Ct);
        await using var context = await provider.GetRequiredService<IDbContextFactory<MsgHatchDbContext>>().CreateDbContextAsync(Ct);

        // Act: down to the flags as text
        await context.Database.MigrateAsync("QueryIndexes", Ct);

        // Assert: down to the flags as text
        Assert.Equal([["Inbox", "None"], ["Inbox", "Test"], ["Outbox", "None"], ["Outbox", "Test"]], await database.RowsAsync(flags, Ct));

        // Act: up to the flags as a number
        await context.Database.MigrateAsync("FlagsAsNumber", Ct);

        // Assert: up to the flags as a number
        Assert.Equal([["Inbox", "0"], ["Inbox", "1"], ["Outbox", "0"], ["Outbox", "1"]], await database.RowsAsync(flags, Ct));
    }

    [Fact]
    public async Task MigrateMsgHatchAsync_EmptyDatabase_CreatesTheIndexesOfTheModelAndNoOther_D375()
    {
        // Arrange
        const string indexes = """
            SELECT i.name FROM sys.indexes AS i JOIN sys.tables AS t ON t.object_id = i.object_id
            WHERE SCHEMA_NAME(t.schema_id) = 'msghatch' AND (i.name LIKE 'IX[_]%' OR i.name LIKE 'UX[_]%')
            """;
        var database = server.Database("indexes");
        await using var provider = MigratedStores.Build(database.ConnectionString);
        var expected = await ModelIndexes.OfModelAsync(provider, Ct);

        // Act
        await provider.MigrateMsgHatchAsync(ct: Ct);

        // Assert
        Assert.Equal(expected, ModelIndexes.Names(await database.RowsAsync(indexes, Ct)));
    }

    private static Task<List<string?[]>> SchemaOfAsync(TestDatabase database) =>
        SqlServerSchema.OfAsync(database, Ct, "[msghatch].[__StoreMigrations]");
}
