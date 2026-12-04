using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MsgHatch.Data.EFCore.DependencyInjection;
using MsgHatch.Data.EFCore.PostgreSql.Tests.Integration.TestTypes;
using MsgHatch.Data.EFCore.Tests.Integration.TestTypes;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Persistence;
using MsgHatch.Domain.Tests.Unit.TestTypes;
using Npgsql;

namespace MsgHatch.Data.EFCore.PostgreSql.Tests.Integration.DependencyInjection;

/// <summary>
/// <c>UseEntityFrameworkPostgreSqlStores</c> and the migration step on PostgreSQL (D318, D320): the migrations of the
/// package create the schema of the options, the model has no pending change against them, and the script and a migration
/// with its own provider setup give the same schema. Each test has its own database.
/// </summary>
public sealed class EntityFrameworkPostgreSqlStoreExtensionsIntegTests(PostgreSqlFixture server)
{
    private const string _history = "\"msghatch\".\"__StoreMigrations\"";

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
            [[schema, "ChannelEntry"], [schema, "ChannelState"], [schema, "Inbox"], [schema, "MessageTypeEntry"],
                [schema, "Outbox"], [schema, "TenantEntry"], [schema, "__StoreMigrations"]],
            await PostgreSqlSchema.TablesOfAsync(database, Ct));
    }

    [Fact]
    public async Task MigrateMsgHatchAsync_SecondCall_ChangesNothing()
    {
        // Arrange
        var database = server.Database("twice");
        await using var provider = MigratedStores.Build(database.ConnectionString);
        await provider.MigrateMsgHatchAsync(ct: Ct);
        var schema = await PostgreSqlSchema.OfAsync(database, Ct, _history);

        // Act
        await provider.MigrateMsgHatchAsync(ct: Ct);

        // Assert
        Assert.Equal(schema, await PostgreSqlSchema.OfAsync(database, Ct, _history));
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
        await provider.MigrateMsgHatchAsync(o => o.UseNpgsql(migration.ConnectionString), Ct);

        // Assert
        await using var context = await provider.GetRequiredService<IDbContextFactory<MsgHatchDbContext>>().CreateDbContextAsync(Ct);
        Assert.Equal(
            (6, 0, new NpgsqlConnectionStringBuilder(stores.ConnectionString).Database),
            ((await PostgreSqlSchema.TablesOfAsync(migration, Ct)).Count, (await PostgreSqlSchema.TablesOfAsync(stores, Ct)).Count,
                context.Database.GetDbConnection().Database));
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
        await scripted.ExecuteAsync(script, Ct);
        var afterFirstRun = await PostgreSqlSchema.OfAsync(scripted, Ct, _history);
        await scripted.ExecuteAsync(script, Ct);

        // Assert
        Assert.Equal(await PostgreSqlSchema.OfAsync(migrated, Ct, _history), afterFirstRun);
        Assert.Equal(afterFirstRun, await PostgreSqlSchema.OfAsync(scripted, Ct, _history));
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

    [Theory]
    [InlineData(null, "json")]
    [InlineData("jsonb", "jsonb")]
    public async Task MigrateMsgHatchAsync_JsonColumnTypeOfTheDialectOrTheOption_IsTheTypeOfEachJsonColumnWithNoPendingModelChange(
        string? option, string expected)
    {
        // Arrange
        var database = server.Database($"json_{expected}");
        await using var provider = MigratedStores.Build(database.ConnectionString, o => o.JsonColumnType = option);
        await using var context = await provider.GetRequiredService<IDbContextFactory<MsgHatchDbContext>>().CreateDbContextAsync(Ct);

        // Act
        await provider.MigrateMsgHatchAsync(ct: Ct);

        // Assert
        Assert.Equal(
            [["Inbox.Content", expected], ["Inbox.LastError", "text"], ["MessageTypeEntry.DisabledChannels", expected],
                ["Outbox.Content", expected], ["Outbox.LastError", "text"], ["Outbox.Trace", expected], ["Outbox.Tries", expected]],
            await database.RowsAsync(
                """
                SELECT table_name || '.' || column_name, data_type FROM information_schema.columns
                WHERE table_schema = 'msghatch' AND column_name IN ('Content', 'Trace', 'Tries', 'DisabledChannels', 'LastError')
                ORDER BY table_name || '.' || column_name COLLATE "C"
                """,
                Ct));
        Assert.False(context.Database.HasPendingModelChanges());
    }

    [Fact]
    public async Task ExecuteAsync_InvalidJsonInTheContentOfTheDialect_FailsWithTheStateOfInvalidText()
    {
        // Arrange
        var database = MigratedStores.Of(server, "json_invalid");
        await database.ResetAsync(Ct);
        var store = new EntityFrameworkInboxStore(MigratedStores.ContextsOf(database), new MsgHatchJson(TestContentTypes.ARegistry()));
        var message = TestMessages.AReceivedMessage(new TestEvent("text"));
        await store.For(TenantKey.None).AddAsync(message, Ct);

        // Act
        var exception = await Record.ExceptionAsync(
            () => database.ExecuteAsync($$"""UPDATE "msghatch"."Inbox" SET "Content" = '{ not json' WHERE "Id" = '{{message.Delivery.Id:D}}'""", Ct));

        // Assert
        Assert.Equal(PostgresErrorCodes.InvalidTextRepresentation, Assert.IsType<PostgresException>(exception).SqlState);
    }

    [Fact]
    public async Task MigrateMsgHatchAsync_CollationOfTheDialect_KeepsTwoTenantsThatDifferOnlyInCaseApart()
    {
        // Arrange
        var database = server.Database("collation");
        await using var provider = MigratedStores.Build(database.ConnectionString);
        await provider.MigrateMsgHatchAsync(ct: Ct);
        var store = new EntityFrameworkInboxStore(
            provider.GetRequiredService<IDbContextFactory<MsgHatchDbContext>>(), new MsgHatchJson(TestContentTypes.ARegistry()));
        var lower = TestMessages.AReceivedMessage(new TestEvent("text"), new TenantId("t1"));
        var upper = TestMessages.AReceivedMessage(new TestEvent("text"), new TenantId("T1"), delivery: lower.Delivery);

        // Act
        await store.For(TenantKey.For(lower.Tenant)).AddAsync(lower, Ct);
        await store.For(TenantKey.For(upper.Tenant)).AddAsync(upper, Ct);

        // Assert
        Assert.Equal(
            [["t1", "C"], ["T1", "C"]],
            await database.RowsAsync(
                """
                SELECT "TenantId", (SELECT collation_name FROM information_schema.columns WHERE table_name = 'Inbox' AND column_name = 'TenantId')
                FROM "msghatch"."Inbox" ORDER BY "Sequence"
                """,
                Ct));
    }

    [Fact]
    public async Task MigrateAsync_FlagsAsNumberDownAndUpWithANormalAndATestMessage_KeepsTheTestFlagOfEachMessage_D375()
    {
        // Arrange
        const string flags = """
            SELECT 'Inbox', "Flags" FROM "msghatch"."Inbox" UNION ALL SELECT 'Outbox', "Flags" FROM "msghatch"."Outbox" ORDER BY 1, 2
            """;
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
            SELECT indexname FROM pg_indexes WHERE schemaname = 'msghatch' AND (indexname LIKE 'IX\_%' OR indexname LIKE 'UX\_%')
            """;
        var database = server.Database("indexes");
        await using var provider = MigratedStores.Build(database.ConnectionString);
        var expected = await ModelIndexes.OfModelAsync(provider, Ct);

        // Act
        await provider.MigrateMsgHatchAsync(ct: Ct);

        // Assert
        Assert.Equal(expected, ModelIndexes.Names(await database.RowsAsync(indexes, Ct)));
    }
}
