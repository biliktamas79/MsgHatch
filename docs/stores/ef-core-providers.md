Part of the [MsgHatch store guide](../stores.md).

# EF Core dialects and schema migrations

This file explains what a provider package of the EF Core stores implements, and how the migrations of these packages change the schema. The stores are in [EF Core stores](ef-core.md).

## 4.8 Dialect contract

A provider package implements `IEntityFrameworkStoreDialect` of the namespace `MsgHatch.Data.EFCore.Providers`, and gives it to the contexts with `UseEntityFrameworkStoreDialect` in the provider setup of its setup method (D318):

- `ProviderName`: the name of the EF Core provider that it serves, for example `Microsoft.EntityFrameworkCore.SqlServer`, `Npgsql.EntityFrameworkCore.PostgreSQL`, or `Microting.EntityFrameworkCore.MySql`. The startup validation fails when the provider of a context has another name.
- `TextCollation`: the default collation of the text columns, or null. The option `TextCollation` wins over it.
- `ClaimStatement(ClaimStatementNames names)`: the claim statement of one message table, or null for the claim of the base package. `ClaimStatementNames` has the table with its schema, the columns, and the placeholders of the parameters, each quoted with the names of the EF Core model and `ISqlGenerationHelper`. The base package gives each parameter the type of its column, and runs the statement with `FromSqlRaw`. The statement sets the same columns as the claim of the base package, and returns each column of each claimed row with its values after the claim. From phase 80, `ClaimStatementNames` has the required member `ClaimCount`, and the statement adds 1 to that column (D515). A dialect of a host that does not add the column to its statement still compiles and still claims, but each of its messages keeps the count 0, so its messages get no claim limit (D514).
- `JsonColumnType`: the type of each JSON column, or null for the text type of the provider. The option `JsonColumnType` wins over it (D323). It is a default property that gives null, so the dialect of a host still compiles.
- `ErrorCodeOf(DbException exception)`: the code of a database exception of the provider for the message of a store error, or null for no code (D490, [section 1.6](rules.md#16-time-errors-and-test-data)). It is a default method that gives `DbException.SqlState`, so the dialect of a host still compiles. The SQL Server dialect gives the error number, because SqlClient gives no SQLSTATE, and the MySQL dialect gives the number of `MySqlException.ErrorCode`. The PostgreSQL dialect keeps the default. An empty code counts as no code. `SqlException` does not override `SqlState`, and gives null. `PostgresException` and `MySqlException` override it (checked facts of phase 79).
- `FailureTypeOf(DbException exception)`: the error type of a database exception of the provider, or null for the built-in mapping (D322). It is a default method that gives null. The store gives it the `DbException` also when EF Core wraps it, for example in `DbUpdateException`.
- `HasSchemas`: false for a database with no schemas inside it, for example MySQL. Then each table and each history table of both contexts gets the prefix `MsgHatch` and no schema, and the startup validation fails when the option `Schema` is not the default `msghatch` (D326). It is a default property that gives true, and a part of the model cache key.

The contract does not expose the row types of the stores. The dialect object travels in the options of each context, so the stores and the subscription store of one host can use two providers.

## 4.9 Schema migrations

Only `MigrateMsgHatchAsync` of the base package changes the schema (D320). It applies the migrations of each registered MsgHatch context, `MsgHatchDbContext` and `MsgHatchSubscriptionDbContext`:

- Each context has a history table of its own in the schema of the options, `__StoreMigrations` and `__SubscriptionMigrations`, so the history of the host does not change. With no schemas, the history tables are `__MsgHatchStoreMigrations` and `__MsgHatchSubscriptionMigrations` in the database of the connection (D326). A history table that the host set in the provider setup stays.
- Run the migrations in one step before the hosts start, for example in a job of the CI/CD pipeline or with the example `examples/SchemaMigrator` (E-17 of D385). EF Core 10 locks the database during `MigrateAsync`, but on PostgreSQL the migration can create the schema before EF Core takes the lock, so two parallel migrations can fail. This is not tested. A call after a whole migration changes nothing. On MySQL, the provider takes the lock with `GET_LOCK('__{database}_EFMigrationsLock')`, and MySQL refuses a lock name with more than 64 characters. So the name of the database has at most 45 characters (checked fact of phase 52).
- An optional `Action<DbContextOptionsBuilder>` runs on top of the setup of the stores, for example `o => o.UseSqlServer(migrationConnectionString)`. The migration then uses that connection, and the stores keep theirs. On MySQL, the provider setup also needs the server version, for example `o => o.UseMySql(migrationConnectionString, ServerVersion.Parse("8.4.0-mysql"))`. MsgHatch never logs a connection string.
- `ScriptMsgHatchMigrations` gives an idempotent script of the migrations of each context. EF Core writes no idempotent script for SQLite. The script of PostgreSQL has no batch separator, and one command runs it. The script of MySQL runs each migration in a procedure between `DELIMITER` lines, so it needs the `mysql` client or another client that knows `DELIMITER`, and the right to create a procedure.
- With `RequireCurrentSchema`, the startup validation reads the history tables, and fails for the first migration that is not applied, with the names of the context and the migration. From phase 64, the option is true by default (D385). So a host calls `MigrateMsgHatchAsync` before the start of the host, and a tool that applies the migrations sets the option to false.

A provider package ships one migration of its context, `Initial`, which the EF Core tools generate (D510, D526). It creates each table and each index of the model, and has no hand-written SQL. A database that a version before 0.29.0 migrated with a core provider package, or before 0.27.0 with a subscription provider package, is not compatible, because its history table names migrations that this version does not have, and the new `Initial` fails on its tables (D601). The owner drops such a database, and `MigrateMsgHatchAsync` creates it again. A test never drops another database than its own test databases. The package depends on the package of its model with the exact range (D527, D543), because the model is in the base package and its only migration is in the provider package. A migration takes the schema and the collation of the options at run time:

- The migrations derive from `EntityFrameworkStoreMigration`, and the snapshot from `EntityFrameworkStoreModelSnapshot`, of the namespace `MsgHatch.Data.EFCore.Migrations`. Their code has `Schema`, `TextCollation`, and `JsonColumnType` in place of the schema, the collation, and the JSON type of the design time, and their classes are internal.
- The base package replaces `IMigrationsAssembly` of each context. It finds the migrations and the snapshot of the context in the migrations assembly, and gives them the schema, the collation, and the JSON type of the options. With no JSON type in the options or the dialect, the migrations get the type of a `string` with no length of the provider. So a context with another schema, collation, or JSON type has no pending model change, and `MigrateAsync` of EF Core 10 does not refuse it.
- The generator `StoreMigrationsCodeGenerator` of `tests/MsgHatch.Data.EFCore.Tests.Integration` writes this code. The test project of each provider package is the startup project of the EF Core tools, with an `IDesignTimeDbContextFactory` and a `DesignTimeServicesReference` to the generator. A new migration of the SQL Server package:

```powershell
dotnet ef migrations add Name --context MsgHatchDbContext --project src/MsgHatch.Data.EFCore.SqlServer --startup-project tests/MsgHatch.Data.EFCore.SqlServer.Tests.Integration --output-dir Migrations
dotnet ef migrations add Name --context MsgHatchSubscriptionDbContext --project src/MsgHatch.Subscriptions.Data.EFCore.SqlServer --startup-project tests/MsgHatch.Subscriptions.Data.EFCore.SqlServer.Tests.Integration --output-dir Migrations
```

A new migration of the PostgreSQL packages:

```powershell
dotnet ef migrations add Name --context MsgHatchDbContext --project src/MsgHatch.Data.EFCore.PostgreSql --startup-project tests/MsgHatch.Data.EFCore.PostgreSql.Tests.Integration --output-dir Migrations
dotnet ef migrations add Name --context MsgHatchSubscriptionDbContext --project src/MsgHatch.Subscriptions.Data.EFCore.PostgreSql --startup-project tests/MsgHatch.Subscriptions.Data.EFCore.PostgreSql.Tests.Integration --output-dir Migrations
```

A new migration of the MySQL packages. The design-time contexts give the server version, so the tools open no connection:

```powershell
dotnet ef migrations add Name --context MsgHatchDbContext --project src/MsgHatch.Data.EFCore.MySql --startup-project tests/MsgHatch.Data.EFCore.MySql.Tests.Integration --output-dir Migrations
dotnet ef migrations add Name --context MsgHatchSubscriptionDbContext --project src/MsgHatch.Subscriptions.Data.EFCore.MySql --startup-project tests/MsgHatch.Subscriptions.Data.EFCore.MySql.Tests.Integration --output-dir Migrations
```

The generator replaces each text literal of a dialect collation, `"Latin1_General_100_BIN2"`, `"C"`, and `"utf8mb4_bin"`, with `TextCollation`. A generated migration has no other literal with one of these texts. The design-time contexts set the option `JsonColumnType` to `json`, and the generator replaces the literal `"json"` with `JsonColumnType`. No other column has this type, so the literal marks only the JSON columns.

- A file `.editorconfig` with `generated_code = true` in each folder `Migrations` stops the analyzers on the generated code.
- The test "no pending model change" of each package fails when the model changes with no new migration. The test `GetMigrations_OfThePackage_IsOnlyInitial` of each provider unit test project fails when the package has another migration than `Initial`.
- The MySQL package replaces `IModelCustomizer` of its contexts. The customizer sets the character set `utf8mb4` on each table, because by default the provider writes `ALTER DATABASE` with the character set in each migration. It also makes each fixed-length text column `varchar`, because the provider maps the store type `char(36)` to `Guid`, and the snapshot model of the migrations then fails (checked facts of phase 52).

For a provider with no MsgHatch package, the host generates the migrations of the MsgHatch contexts in its own assembly, for example with `o => o.UseSqlite(connectionString, sqlite => sqlite.MigrationsAssembly("MyHost"))`, and `MigrateMsgHatchAsync` applies them unchanged. `tests/MsgHatch.Data.EFCore.Tests.Unit` keeps such migrations on SQLite in its folder `SqliteMigrations`.
