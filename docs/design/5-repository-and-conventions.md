Part of the [MsgHatch design](../design.md).

# 5. Repository and conventions

## 5.1 Layout

```
/
├── README.md
├── CHANGELOG.md
├── AGENTS.md
├── LICENSE
├── .gitignore
├── .editorconfig
├── global.json
├── Directory.Build.props
├── Directory.Packages.props
├── BannedSymbols.txt
├── nuget.config
├── dotnet-tools.json
├── coverage.ps1
├── coverage.runsettings
├── pack.ps1
├── MsgHatch.slnx
├── .github/
│   └── workflows/
│       └── build.yml
├── docs/
│   ├── architecture.md
│   ├── design.md
│   ├── design/                                         (the section files of the design)
│   ├── decisions/                                      (the decision log)
│   ├── history-0.x.md                                  (the archive of the 0.x versions)
│   ├── roadmap.md
│   ├── signalr-client.md
│   ├── subscription-domain.md
│   ├── stores.md
│   └── stores/                                         (the files of the store guide)
├── src/
│   ├── GeneratedCodeSuppressions.cs
│   ├── Shared/                                         (internal sources that several projects compile)
│   │   ├── FileNames.cs
│   │   ├── AttachmentKeys.cs                           (D605)
│   │   ├── ApiResults.cs                               (D236)
│   │   ├── ErrorProblems.cs                            (D233)
│   │   ├── ErrorProblems.Responses.cs                  (D233)
│   │   ├── RegistryApiRoutes.cs                        (D270)
│   │   ├── SubscriptionApiRoutes.cs                    (D228)
│   │   └── TemplateApiRoutes.cs                        (D228)
│   ├── MsgHatch/
│   ├── MsgHatch.SourceGeneration/
│   ├── MsgHatch.SourceGeneration.Http/
│   ├── MsgHatch.Channels.Email/
│   ├── MsgHatch.Channels.Email.AmazonSes/
│   ├── MsgHatch.Channels.Email.Resend/
│   ├── MsgHatch.Channels.Email.Smtp/
│   ├── MsgHatch.Channels.SignalR/
│   ├── MsgHatch.Channels.Broker/
│   ├── MsgHatch.Channels.Broker.Wolverine/
│   ├── MsgHatch.Data.FileSystem/
│   ├── MsgHatch.Data.Sqlite/
│   ├── MsgHatch.Subscriptions/
│   ├── MsgHatch.Subscriptions.Data.FileSystem/
│   ├── MsgHatch.Subscriptions.Data.Sqlite/
│   ├── MsgHatch.Subscriptions.Caching.Hybrid/
│   ├── MsgHatch.Subscriptions.Caching.FusionCache/
│   ├── MsgHatch.Subscriptions.AspNetCore/
│   ├── MsgHatch.AspNetCore/
│   ├── MsgHatch.Data.EFCore/
│   ├── MsgHatch.Subscriptions.Data.EFCore/
│   ├── MsgHatch.Data.EFCore.SqlServer/
│   ├── MsgHatch.Data.EFCore.PostgreSql/
│   ├── MsgHatch.Data.EFCore.MySql/
│   ├── MsgHatch.Subscriptions.Data.EFCore.SqlServer/
│   ├── MsgHatch.Subscriptions.Data.EFCore.PostgreSql/
│   ├── MsgHatch.Subscriptions.Data.EFCore.MySql/
│   ├── MsgHatch.Data.MongoDb/
│   ├── MsgHatch.Subscriptions.Data.MongoDb/
│   ├── MsgHatch.Dispatch.NamedPipes/
│   ├── MsgHatch.Inbound.MassTransit/
│   ├── MsgHatch.Templates/
│   ├── MsgHatch.Templates.Liquid/
│   ├── MsgHatch.Templates.AspNetCore/
│   ├── MsgHatch.Api.Contracts/
│   ├── MsgHatch.Subscriptions.Api.Contracts/
│   ├── MsgHatch.Templates.Api.Contracts/
│   ├── MsgHatch.Templates.Api.Client/
│   ├── MsgHatch.Subscriptions.Api.Client/
│   ├── MsgHatch.Api.Client/                            (D271)
│   ├── MsgHatch.AdminUI.Blazor/
│   ├── MsgHatch.Templates.AdminUI.Blazor/
│   ├── MsgHatch.Templates.Liquid.AdminUI.Blazor/
│   └── MsgHatch.Subscriptions.AdminUI.Blazor/
├── tests/                                                                   (section 5.5)
│   ├── Shared/ReadmeCheck.cs                                                 (D311)
│   ├── MsgHatch.Tests.Unit/
│   ├── MsgHatch.SourceGeneration.Tests.Unit/
│   ├── MsgHatch.SourceGeneration.Http.Tests.Unit/
│   ├── MsgHatch.Channels.Email.Tests.Unit/
│   ├── MsgHatch.Channels.Email.AmazonSes.Tests.Unit/
│   ├── MsgHatch.Channels.Email.AmazonSes.Tests.Integration/
│   ├── MsgHatch.Channels.Email.Resend.Tests.Unit/
│   ├── MsgHatch.Channels.Email.Resend.Tests.Integration/
│   ├── MsgHatch.Channels.Email.Smtp.Tests.Unit/
│   ├── MsgHatch.Channels.Email.Smtp.Tests.Integration/
│   ├── MsgHatch.Channels.SignalR.Tests.Unit/
│   ├── MsgHatch.Channels.Broker.Tests.Unit/
│   ├── MsgHatch.Channels.Broker.Wolverine.Tests.Unit/
│   ├── MsgHatch.Channels.Broker.Wolverine.Tests.Integration/
│   ├── MsgHatch.Data.FileSystem.Tests.Unit/
│   ├── MsgHatch.Data.Sqlite.Tests.Unit/
│   ├── MsgHatch.Subscriptions.Tests.Unit/
│   ├── MsgHatch.Subscriptions.Data.FileSystem.Tests.Unit/
│   ├── MsgHatch.Subscriptions.Data.Sqlite.Tests.Unit/
│   ├── MsgHatch.Subscriptions.Caching.Hybrid.Tests.Unit/
│   ├── MsgHatch.Subscriptions.Caching.FusionCache.Tests.Unit/
│   ├── MsgHatch.Subscriptions.AspNetCore.Tests.Unit/
│   ├── ExampleApp.Tests.Unit/
│   ├── MsgHatch.Tests.Performance/
│   ├── MsgHatch.Channels.Email.Tests.Performance/
│   ├── MsgHatch.Subscriptions.Tests.Performance/
│   ├── MsgHatch.Templates.Liquid.Tests.Performance/
│   ├── MsgHatch.AspNetCore.Tests.Unit/
│   ├── MsgHatch.Data.EFCore.Tests.Integration/
│   ├── MsgHatch.Subscriptions.Data.EFCore.Tests.Integration/
│   ├── MsgHatch.Data.EFCore.Tests.Unit/
│   ├── MsgHatch.Subscriptions.Data.EFCore.Tests.Unit/
│   ├── MsgHatch.Data.EFCore.SqlServer.Tests.Integration/
│   ├── MsgHatch.Data.EFCore.PostgreSql.Tests.Integration/
│   ├── MsgHatch.Data.EFCore.MySql.Tests.Integration/
│   ├── MsgHatch.Subscriptions.Data.EFCore.SqlServer.Tests.Integration/
│   ├── MsgHatch.Subscriptions.Data.EFCore.PostgreSql.Tests.Integration/
│   ├── MsgHatch.Subscriptions.Data.EFCore.MySql.Tests.Integration/
│   ├── SchemaMigrator.Tests.Integration/
│   ├── MsgHatch.Data.MongoDb.Tests.Integration/
│   ├── MsgHatch.Subscriptions.Data.MongoDb.Tests.Integration/
│   ├── MsgHatch.Dispatch.NamedPipes.Tests.Unit/
│   ├── MsgHatch.Inbound.MassTransit.Tests.Unit/
│   ├── MsgHatch.Inbound.MassTransit.Tests.Integration/
│   ├── WolverineExample.Consumer.Tests.Unit/
│   ├── WolverineExample.UserSimulator.Tests.Unit/
│   ├── MsgHatch.Templates.Tests.Unit/
│   ├── MsgHatch.Templates.Liquid.Tests.Unit/
│   ├── MsgHatch.Templates.AspNetCore.Tests.Unit/
│   ├── MsgHatch.Api.Contracts.Tests.Unit/                                   (with the two files of src/Shared/ErrorProblems)
│   ├── MsgHatch.Subscriptions.Api.Contracts.Tests.Unit/
│   ├── MsgHatch.Templates.Api.Contracts.Tests.Unit/
│   ├── MsgHatch.Templates.Api.Client.Tests.Unit/
│   ├── MsgHatch.Subscriptions.Api.Client.Tests.Unit/
│   ├── MsgHatch.Api.Client.Tests.Unit/
│   ├── MsgHatch.AdminUI.Blazor.Tests.Unit/
│   ├── MsgHatch.Templates.AdminUI.Blazor.Tests.Unit/
│   ├── MsgHatch.Templates.Liquid.AdminUI.Blazor.Tests.Unit/
│   ├── MsgHatch.Subscriptions.AdminUI.Blazor.Tests.Unit/
│   ├── AdminUiExample.Tests.Unit/
│   └── SignalRDemo.Tests.Unit/
└── examples/
    ├── ExampleApp/
    ├── WolverineExample.Contracts/
    ├── WolverineExample.Publisher/
    ├── WolverineExample.Consumer/
    ├── WolverineExample.UserSimulator/
    ├── AdminUiExample/
    ├── SignalRDemo/
    └── SchemaMigrator/
```

A project comes into the repository only with its first code. Each project is added to `MsgHatch.slnx` with `dotnet sln add`.

Feature folders of `MsgHatch` (D50): `Failures`, `Identity`, `Routing`, `Delivery`, `Persistence`, `Pipeline`, `Inbox`, `Outbox`, `Dispatch`, `Management`, `Attachments`, `Telemetry`, `Time`, and `DependencyInjection`. Feature folders of `MsgHatch.Channels.Email`: the root for the channel types, and `DependencyInjection`. Feature folders of `MsgHatch.Templates`: the root for the template types and stores, `Placeholders`, `Management`, and `DependencyInjection`. Feature folders of `MsgHatch.Subscriptions`: the root for the subscription types, `Resolution`, `Management`, `Caching`, `Verification`, and `DependencyInjection`. Feature folders of `MsgHatch.Data.EFCore`: the root for the stores, the options, and the context, `DependencyInjection`, `Messages`, `Registry`, `Model`, `Providers`, and `Migrations`. The other store packages have 4 to 12 files, so they stay flat.

## 5.2 Build files

### `global.json`

```json
{
  "sdk": { "version": "10.0.100", "rollForward": "latestFeature" }
}
```

### `Directory.Build.props`

`Directory.Build.props` sets these properties for all projects:
- `TargetFramework` `net10.0`. `MsgHatch.SourceGeneration` sets `netstandard2.0` in its own project file.
- `LangVersion` `latest`, `Nullable` `enable`, `ImplicitUsings` `enable`.
- `AnalysisLevel` `latest-recommended`.
- `VersionPrefix`, the one version of all projects (D307, section 5.6).
- `EnforceCodeStyleInBuild` `true`, so that the rules of `.editorconfig` stop the build.
- A `PackageReference` to `Microsoft.CodeAnalysis.BannedApiAnalyzers` with `PrivateAssets="all"`, and `<AdditionalFiles Include="$(MSBuildThisFileDirectory)BannedSymbols.txt" />` (D32 and D63).
- For the projects under `src/`:
  - `TreatWarningsAsErrors` `true` (D51).
  - `GenerateDocumentationFile` `true`.
  - `EnableConfigurationBindingGenerator` `true` (D65).
- The AOT packages set `IsAotCompatible` `true` in their own project files, 34 packages in all (D237, D399, D442, D443):
  - The packages of the API boundary: `MsgHatch`, `MsgHatch.Subscriptions`, `MsgHatch.Templates`, `MsgHatch.Api.Contracts`, `MsgHatch.Subscriptions.Api.Contracts`, `MsgHatch.Templates.Api.Contracts`, `MsgHatch.Subscriptions.AspNetCore`, `MsgHatch.Templates.AspNetCore`, the three client packages, and the four admin UI packages.
  - `MsgHatch.Channels.Email.Smtp` from its first version (D411).
  - `MsgHatch.AspNetCore`, `MsgHatch.Caching.FusionCache`, `MsgHatch.Caching.Hybrid`, `MsgHatch.Channels.Broker`, `MsgHatch.Channels.Broker.AmazonSns`, `MsgHatch.Channels.Broker.Wolverine`, `MsgHatch.Channels.Email`, `MsgHatch.Channels.Email.AmazonSes`, `MsgHatch.Channels.Email.Resend`, `MsgHatch.Channels.SignalR`, `MsgHatch.Data.FileSystem`, `MsgHatch.Data.Sqlite`, `MsgHatch.Dispatch.NamedPipes`, `MsgHatch.Dispatch.RabbitMq`, `MsgHatch.Subscriptions.Caching.FusionCache`, `MsgHatch.Subscriptions.Caching.Hybrid`, `MsgHatch.Subscriptions.Data.FileSystem`, and `MsgHatch.Subscriptions.Data.Sqlite`.
  - So the trim, AOT, and single-file analyzers run in each build, and `TreatWarningsAsErrors` turns each warning into an error. The three `.AspNetCore` packages also set `EnableRequestDelegateGenerator` `true`, so each minimal API endpoint needs no code generation at run time. Section 5.3 lists the other packages with their causes, and `aot-check.ps1` keeps the list (section 5.6).
  - A compile link to `src/GeneratedCodeSuppressions.cs` (D32).
  - `IsPackable` `true`. `MsgHatch.SourceGeneration` sets `IsPackable` `false` in its own project file (D308).
  - The package metadata (D308, section 5.6): `Authors` `Tamás Bilik`, `Copyright` `Copyright 2025-2026 Tamás Bilik`, `RepositoryUrl` and `PackageProjectUrl` `https://github.com/biliktamas79/MsgHatch`, `PackageLicenseExpression` `Apache-2.0`, `IncludeSymbols` `true` with `SymbolPackageFormat` `snupkg`, `EnablePackageValidation` `true` with `PackageValidationBaselineVersion` `1.0.0`, and `ContinuousIntegrationBuild` `true` when `GITHUB_ACTIONS` is `true`. Each project file sets its own `Description` and `PackageTags`. `PackageReadmeFile` `README.md` packs the `README.md` of the project into the root of the package (D310).
- For each project whose name ends with `.Tests.Unit`, `.Tests.Integration`, or `.Tests.Performance`:
  - `OutputType` `Exe`, and `IsTestingPlatformApplication` `false` (D52).
  - `NoWarn` for `CA1707`, because the test names have underscores.
  - `NoWarn` for `CA2012`, because the setup of a substitute calls a method that returns a `ValueTask` and does not await it.
- The unit test projects set `ConcurrentGarbageCollection` `false`, so the counter of the allocation tests stays exact (D620, section 4.11).
- The unit and integration test projects also get the test packages of section 5.5, `RunSettingsFilePath` `coverage.runsettings` (D70), and the compile link of `tests/Shared/ReadmeCheck.cs` with the assembly metadata `MsgHatch.TestProjectDirectory` (D311). The EF Core test projects also get `tests/Shared/EntityFrameworkTestHost.cs`, and the projects of `MsgHatch.Data.EFCore` and its provider packages get `tests/Shared/EntityFrameworkHostContext.cs` with the context of a host and the inbox store that saves it (D331).
- For all other projects, `IsPackable` `false`.

### `Directory.Packages.props`

`Directory.Packages.props` sets `ManagePackageVersionsCentrally` `true` (D48) and `CentralPackageFloatingVersionsEnabled` `true` (D317). It lists one `PackageVersion` for each package in section 4.2. Each version floats within its major, for example `10.*`, so each restore takes the latest stable version of the major. A version with the major 0 floats within its minor, for example `0.15.*`. `dotnet pack` writes the resolved version as the lowest version of a dependency. `Microsoft.CodeAnalysis.BannedApiAnalyzers` has `3.*`, which gives 3.3.4, because the versions 4.14.0 to 5.6.0 do not report a banned indexer (D32). These packages keep an exact version, with the reason in the label of their item group:
- `Microsoft.CodeAnalysis.CSharp` 5.0.0 and `Microsoft.CodeAnalysis.Analyzers` 3.11.0 of the source generator. Roslyn 5.0.0 is the compiler of SDK 10.0.100, which is the minimum SDK in `global.json`. A compiler does not load a generator that references a newer Roslyn version.
- `RabbitMQ.Client` 7.2.2, the version that `WolverineFx.RabbitMQ` 6.65.1 needs. So `MsgHatch.Dispatch.RabbitMq` does not raise the client version of a host with Wolverine. `7.*` gives 7.3.0.

`MassTransit` has the range `[8.*, 9.0.0)`, which floats within the major 8 and gives the nuspec of `MsgHatch.Inbound.MassTransit` the upper bound `9.0.0`, with the reason in the label of its item group (D589).

The last item group of `Directory.Packages.props` has the condition `MsgHatchDependencies` `Lowest`, and an `Update` line for each runtime package of a project under `src/`, each compile-time package, and each test-only package of the .NET 10 platform (D590). The property has the default `Latest`, which keeps the floating versions above. A host of a build sets `Lowest` as an environment variable or with `-p:`.

Each analyzer package at the latest version of its major references Roslyn 5.0.0 or older, so it loads on the compiler of SDK 10.0.100 (checked facts). A change that adds a project also adds its packages. A new major or a change of an exact version is a commit of its own.

### `nuget.config`

`nuget.config` clears the package sources and adds only nuget.org. So each machine restores from the same source, and a machine with more sources gives no warning `NU1507`.

### `tests/PackageSmoke`

`tests/PackageSmoke` is outside `MsgHatch.slnx`. Its own `Directory.Build.props` and `Directory.Packages.props`, with no property and no item, stop the search of MSBuild and NuGet, so no build file of this section changes its build, as for a host (D591). The repository has no `Directory.Build.targets`. The rules of `.editorconfig` with the severity `error` stop no build of the project, because it sets no `EnforceCodeStyleInBuild` and references no analyzer package. `pack.ps1` restores it with a `nuget.config` of its run (section 5.6).

### `BannedSymbols.txt`

```
P:System.DateTime.Now;Use TimeProvider
P:System.DateTime.UtcNow;Use TimeProvider
P:System.DateTime.Today;Use TimeProvider
P:System.DateTimeOffset.Now;Use TimeProvider
P:System.DateTimeOffset.UtcNow;Use TimeProvider
M:System.Threading.Tasks.Task.Delay(System.Int32);Use Task.Delay with a TimeProvider
M:System.Threading.Tasks.Task.Delay(System.TimeSpan);Use Task.Delay with a TimeProvider
M:System.Threading.Tasks.Task.Delay(System.Int32,System.Threading.CancellationToken);Use Task.Delay with a TimeProvider
M:System.Threading.Tasks.Task.Delay(System.TimeSpan,System.Threading.CancellationToken);Use Task.Delay with a TimeProvider
T:System.Diagnostics.Stopwatch;Use TimeProvider.GetTimestamp
P:System.Environment.TickCount64;Use TimeProvider.GetTimestamp
M:System.Threading.CancellationTokenSource.#ctor(System.Int32);Use the constructor with a TimeProvider
M:System.Threading.CancellationTokenSource.#ctor(System.TimeSpan);Use the constructor with a TimeProvider
M:System.Threading.CancellationTokenSource.CancelAfter(System.Int32);Use a CancellationTokenSource with a TimeProvider
M:System.Threading.CancellationTokenSource.CancelAfter(System.TimeSpan);Use a CancellationTokenSource with a TimeProvider
M:System.Threading.PeriodicTimer.#ctor(System.TimeSpan);Use the constructor with a TimeProvider
M:System.Threading.Tasks.Task.WaitAsync(System.TimeSpan);Use WaitAsync with a TimeProvider
M:System.Threading.Tasks.Task.WaitAsync(System.TimeSpan,System.Threading.CancellationToken);Use WaitAsync with a TimeProvider
M:System.Guid.CreateVersion7;Use Guid.CreateVersion7 with the time from TimeProvider
P:Microsoft.Extensions.Configuration.IConfiguration.Item(System.String);Use a typed options class
```

### `.editorconfig`

`.editorconfig` sets these rules as errors for C# files:
- `csharp_style_namespace_declarations = file_scoped`.
- A naming rule for private fields: `_camelCase`.
- A naming rule for interfaces: the prefix `I`.
- A naming rule for type parameters: the prefix `T`.
- `dotnet_diagnostic.CA2007.severity = none`, because the library code never waits synchronously on an asynchronous call, so it makes no deadlock of its own. A host that blocks on a call of the library from a thread with a synchronization context, for example with `.Result` or `.Wait()`, can deadlock, because the continuations of the library go back to that context. A host with a synchronization context, for example a Blazor Server circuit that gives the admin pages the query and command interfaces of the process, pays one post to that context for each await of the library code (D561). The section `[src/*.Api.Client/**.cs]` sets it to `error`, because a client package can run in a desktop app with a synchronization context (D385). The HTTP API client generator writes `ConfigureAwait(false)` on each await of the code that it generates, because the rule does not check generated code.
- `dotnet_diagnostic.RS0030.severity = error`, so that a banned API stops the build in each project, also where warnings are not errors.
- `dotnet_diagnostic.IDE0305.severity = error`, so that a LINQ `ToArray()` or `ToList()` that a collection expression can replace stops the build.

## 5.3 Naming and code conventions

These conventions apply to all code:
- Projects and namespaces are `MsgHatch.<Area>[.<Provider>]`, for example `MsgHatch.Templates.Liquid`. The folder path is the namespace (D50).
- A channel package is `MsgHatch.Channels.<Channel>[.<Provider>]`, for example `MsgHatch.Channels.Email.AmazonSes`. A provider name is PascalCase, also for an acronym: `AmazonSes`, `AmazonSns`, `RabbitMq`, `MongoDb`, and `PostgreSql` (D324).
- A storage implementation is `MsgHatch.Data.<Technology>`. A package of the subscription router starts with `MsgHatch.Subscriptions`, for example `MsgHatch.Subscriptions.Data.<Technology>` or the cache backend `MsgHatch.Subscriptions.Caching.<Technology>` (D58, D97).
- A `MsgHatch.Data.<Technology>` package references only `MsgHatch`. A `MsgHatch.Subscriptions.Data.<Technology>` package references `MsgHatch.Subscriptions` and its core package `MsgHatch.Data.<Technology>`. A cache backend references only `MsgHatch.Subscriptions` (D59).
- Each implementation package has its setup methods in its `DependencyInjection` folder. Their names start with `Use`. One call registers all parts of the package for one layout. A second layout, for example one storage for each tenant, has its own `Use…` method (D60 and D61).
- A tenant service has no tenant parameter. It gets its tenant from its key (D126).
- Each file has one public type, and the file name is the type name. A generic type with the same name as a non-generic type is in a file with the suffix `OfT`, for example `ReceivedMessageOfT.cs`.
- Namespaces are file-scoped.
- A type is `sealed` unless it is designed for inheritance. Data types are records. Small values are `readonly record struct`.
- Type parameters name their role: `TEvent`, `TPayload`, `TEnvelope`, `TStore`, `TLoader`, `TComposer`, `TEngine`.
- An async method ends with `Async`, returns `ValueTask` or `ValueTask<T>`, and takes `CancellationToken ct` as its last parameter.
- Private fields are `_camelCase`, also for static fields.
- A UTC time property or parameter ends with `Utc`. A point in time ends with `AtUtc`, for example `CreatedAtUtc` and `LastTryAtUtc`. A bound of a range or of a state ends with `FromUtc`, `ToUtc`, `UntilUtc`, `SinceUtc`, or `BeforeUtc`, for example `CreatedFromUtc`, `LeaseUntilUtc`, `SinceUtc`, and `finishedBeforeUtc`.
- Error types are `static readonly FailureType` fields of `FailureTypes`, in the namespace `MsgHatch.Domain.Failures`.
- Each error text, exception text, and options or setup failure states the rule that the value breaks, or the cause of the failure, with the data that a person or an agent needs to find the fault and fix it (D397). A broken rule is "{subject} must {rule}." with the actual length, count, or value and the limit, a failure names its cause and the id or name of the thing, and a text names the fix when one fix is clear. A text never holds an address, a payload value, rendered text, a secret, a token, or a connection string.
- Wrappers are `<Service>LoggingWrapper` and `<Service>CachingWrapper`.
- A log method is a source-generated `[LoggerMessage]` extension method of `ILogger` in a static partial class, so a caller writes `logger.SendFailed(...)` and does not pass the logger.
- A sequence becomes an array or a list through a collection expression, for example `[.. items.Select(...)]`, not through a LINQ `ToArray()` or `ToList()`. The `ToArray()` of a span, a memory, a list, or a stream is not LINQ, and stays.
- Options classes end with `Options` (D49). Each setting is a property of an options class, with data validation attributes, a source-generated validator, and a configuration section (D63 to D65). No code reads an `IConfiguration` value through an indexer.
- The public API has XML documentation. Other comments are only for facts about an external system that the code cannot express, for example an SDK limit. Intent goes into small functions with clear names. A `ponytail:` comment marks a deliberate limit and its upgrade path.
- All text in the code is English.
- Each new test fails first. For a new feature, the test runs one time before the implementation exists. For a change, the test runs one time with the implementation broken on purpose.
- The 12 packages that a dependency blocks from AOT set no `IsAotCompatible` (D400, D423). Each public method of their setup classes has `[RequiresUnreferencedCode]` and `[RequiresDynamicCode]` with a text of the internal class `NotTrimSafe` of `src/Shared/NotTrimSafe.cs`, which names the dependency and the cause. A host that runs the trim and AOT analyzers gets IL2026 and IL3050 at its call. A unit test of each package checks that each public method of its setup classes has both attributes. The causes, from the probe of D399:
  - The 8 EF Core packages: `MsgHatch.Data.EFCore`, `MsgHatch.Data.EFCore.SqlServer`, `MsgHatch.Data.EFCore.PostgreSql`, `MsgHatch.Data.EFCore.MySql`, and the 4 packages `MsgHatch.Subscriptions.Data.EFCore` with the same providers. EF Core is not trim-safe. A build with the flag gives 21 warnings in `MsgHatch.Data.EFCore` and 2 in `MsgHatch.Subscriptions.Data.EFCore`. The trimmed publish gives IL2104 for `Microsoft.EntityFrameworkCore`, `Microsoft.EntityFrameworkCore.Relational`, `Microsoft.EntityFrameworkCore.SqlServer`, `Microsoft.Data.SqlClient`, `System.Configuration.ConfigurationManager`, `Npgsql.EntityFrameworkCore.PostgreSQL`, and `Microting.EntityFrameworkCore.MySql`.
  - The 2 MongoDB packages: `MsgHatch.Data.MongoDb` and `MsgHatch.Subscriptions.Data.MongoDb`. The MongoDB driver is not trim-safe. A build with the flag gives 1 warning in `MsgHatch.Data.MongoDb`, and the trimmed publish gives IL2104 for `MongoDB.Driver` and `MongoDB.Bson`.
  - `MsgHatch.Templates.Liquid`. The Liquid engine Fluid is not trim-safe. A build with the flag gives 4 warnings, and the trimmed publish gives IL2104 for `Fluid` and `Parlot`.
  - `MsgHatch.Inbound.MassTransit` (D423, checked). MassTransit 8 is not trim-safe: it serializes with reflection, and `MassTransit.dll` uses `DefineDynamicAssembly` of Reflection.Emit. Its assemblies have no metadata `IsTrimmable` or `IsAotCompatible` and no trim attributes, so a build of the package with the flag gives no warning.

## 5.4 Git workflow

- `main` is the only long-lived branch.
- `AGENTS.md` at the repository root holds the rules for coding agents. Each change of a command or a rule updates it.
- The work comes in milestones of the roadmap. A milestone is one group of commits, with one commit for each concern. A commit contains the code of its concern and the tests of that code.
- A commit message has an imperative subject of at most 72 characters, an empty line, and a body that tells why.
- At the end of a milestone: `dotnet build MsgHatch.slnx` has no errors and no warnings, `dotnet test MsgHatch.slnx` passes, the commits are pushed to `origin/main`, and an annotated tag `phase-N` marks the milestone.
- Nothing is committed or pushed without the owner's request.

## 5.5 Test projects and test design

The tests follow the test guide `.claude/skills/writing-tests/SKILL.md`.

### Test projects (D66)

One test project exists for each production project and each level. A test project comes with the first test of its production project.

| Test project | Level | Real dependency |
|---|---|---|
| `MsgHatch.Tests.Unit` | Unit | none |
| `MsgHatch.SourceGeneration.Tests.Unit` | Unit | none |
| `MsgHatch.SourceGeneration.Http.Tests.Unit` | Unit | none |
| `MsgHatch.Channels.Email.Tests.Unit` | Unit | none |
| `MsgHatch.Templates.Tests.Unit` | Unit | A temporary folder for the file template store |
| `MsgHatch.Channels.Email.AmazonSes.Tests.Unit` | Unit | none. The AWS client is a substitute, or a real SDK client with no retry of its own on a fake HTTP handler that answers each request with an error and its headers. |
| `MsgHatch.Templates.Liquid.Tests.Unit` | Unit | none. The template store is a substitute or the embedded templates of the test project. |
| `MsgHatch.Channels.Email.AmazonSes.Tests.Integration` | Integration | An Amazon SES account, with the settings of `appsettings.Local.json`, which git ignores. The default recipient is the SES mailbox simulator. Each test is skipped with no account (D124). |
| `MsgHatch.Channels.Email.Resend.Tests.Unit` | Unit | none. A fake HTTP handler is the Resend API. |
| `MsgHatch.Channels.Email.Resend.Tests.Integration` | Integration | A Resend account, with the API key in `appsettings.Local.json`, which git ignores. The default sender is `onboarding@resend.dev`, and the default recipient is the Resend test address `delivered@resend.dev`. Each test is skipped with no API key (D124). |
| `MsgHatch.Channels.Email.Smtp.Tests.Unit` | Unit | none. `FakeSmtpServer` is a scripted SMTP server on a TCP listener of the loopback address in the test process (D330). |
| `MsgHatch.Channels.Email.Smtp.Tests.Integration` | Integration | Mailpit: for the plain tests, the Mailpit of `MailpitIntegration:SmtpPort` and `MailpitIntegration:ApiAddress` in `appsettings.Local.json`, or else a container of `axllent/mailpit:v1.34.1` through Testcontainers. The tests of TLS, of the login, and of Chaos always start their own container (D410). |
| `MsgHatch.Channels.SignalR.Tests.Unit` | Unit | none. The hub context is a substitute. |
| `MsgHatch.Channels.Broker.Tests.Unit` | Unit | none. The broker client is a substitute. |
| `MsgHatch.Channels.Broker.Wolverine.Tests.Unit` | Unit | none. The Wolverine message bus is a substitute, or a real Wolverine runtime in process with a fake transport in memory. |
| `MsgHatch.Channels.Broker.Wolverine.Tests.Integration` | Integration | A RabbitMQ broker, for example a local container, with its URI in `appsettings.Local.json`, which git ignores, or else RabbitMQ in a container through Testcontainers (D592). The tests declare only exclusive queues (D140). |
| `MsgHatch.Channels.Broker.AmazonSns.Tests.Unit` | Unit | none. The SNS client of the AWS SDK is a substitute, or a real SDK client on a fake HTTP handler that answers each request with an error and its headers. The process has no AWS credentials. |
| `MsgHatch.Channels.Broker.AmazonSns.Tests.Integration` | Integration | An SNS topic and an SQS queue with a raw message delivery subscription to the topic, with the settings of `appsettings.Local.json`, which git ignores. The tests create no AWS resource, and delete each message that they receive. Each test is skipped with no settings. |
| `MsgHatch.Data.FileSystem.Tests.Unit` | Unit | A temporary folder that the test creates and deletes |
| `MsgHatch.Data.Sqlite.Tests.Unit` | Unit | SQLite in process, with a database file in a temporary folder that the test creates and deletes (D71) |
| `MsgHatch.Subscriptions.Tests.Unit` | Unit | none |
| `MsgHatch.Subscriptions.Data.FileSystem.Tests.Unit` | Unit | A temporary folder that the test creates and deletes |
| `MsgHatch.Subscriptions.Data.Sqlite.Tests.Unit` | Unit | SQLite in process, with a database file in a temporary folder that the test creates and deletes (D71) |
| `MsgHatch.Subscriptions.Caching.Hybrid.Tests.Unit` | Unit | none. HybridCache runs as a real in-memory cache. |
| `MsgHatch.Subscriptions.Caching.FusionCache.Tests.Unit` | Unit | none. FusionCache runs as a real in-memory cache. |
| `MsgHatch.Subscriptions.AspNetCore.Tests.Unit` | Unit | none. A `TestServer` runs the endpoints in memory, with doubles. |
| `ExampleApp.Tests.Unit` | Unit | SQLite in process, with a database file in a temporary folder (D71) |
| `MsgHatch.Tests.Performance` | Performance | none |
| `MsgHatch.Channels.Email.Tests.Performance` | Performance | none |
| `MsgHatch.Subscriptions.Tests.Performance` | Performance | none |
| `MsgHatch.Templates.Liquid.Tests.Performance` | Performance | none |
| `MsgHatch.AspNetCore.Tests.Unit` | Unit | none. A `TestServer` runs the endpoints in memory, with doubles. |
| `MsgHatch.Data.EFCore.Tests.Integration` | Integration | The SQL Server, the PostgreSQL, and the MySQL of `appsettings.Local.json`, which git ignores, or else each server in a container through Testcontainers (D124, D180). The folders `PostgreSql` and `MySql` run the contracts on PostgreSQL and on MySQL with no dialect. |
| `MsgHatch.Subscriptions.Data.EFCore.Tests.Integration` | Integration | The SQL Server, the PostgreSQL, and the MySQL of `appsettings.Local.json`, which git ignores, or else each server in a container through Testcontainers (D124, D180). The folders `PostgreSql` and `MySql` run the contract on PostgreSQL and on MySQL with no dialect. |
| `MsgHatch.Data.EFCore.Tests.Unit` | Unit | The EF Core SQLite provider in process, with a database file in a temporary folder (D71), and the EF Core in-memory provider as a provider that is not relational |
| `MsgHatch.Subscriptions.Data.EFCore.Tests.Unit` | Unit | The EF Core SQLite provider in process, with a database file in a temporary folder (D71) |
| `MsgHatch.Data.EFCore.SqlServer.Tests.Integration` | Integration | The SQL Server of `MsgHatch.Data.EFCore.Tests.Integration`, with a database of the migrations of the package (D180, D320) |
| `MsgHatch.Data.EFCore.SqlServer.Tests.Unit` | Unit | none. The connection string names a closed port, and no test opens a connection (D330). |
| `MsgHatch.Subscriptions.Data.EFCore.SqlServer.Tests.Integration` | Integration | The SQL Server of `MsgHatch.Data.EFCore.Tests.Integration`, with a database of the migrations of both SQL Server packages (D180, D320) |
| `MsgHatch.Subscriptions.Data.EFCore.SqlServer.Tests.Unit` | Unit | none. The connection string names a closed port, and no test opens a connection (D330). |
| `MsgHatch.Data.EFCore.PostgreSql.Tests.Integration` | Integration | The PostgreSQL of `MsgHatch.Data.EFCore.Tests.Integration`, with a database of the migrations of the package (D180, D320). Each test of the dispatch signal has its own empty database, because PostgreSQL gives a notification to each listener of the same database. |
| `MsgHatch.Data.EFCore.PostgreSql.Tests.Unit` | Unit | none. The connection string names a closed port, and no test opens a connection to a server (D330). The tests of the dispatch signal use a TCP listener in the test process that closes each connection or never answers, and `FakeTimeProvider` ends the pause. |
| `MsgHatch.Subscriptions.Data.EFCore.PostgreSql.Tests.Integration` | Integration | The PostgreSQL of `MsgHatch.Data.EFCore.Tests.Integration`, with a database of the migrations of both PostgreSQL packages (D180, D320) |
| `MsgHatch.Subscriptions.Data.EFCore.PostgreSql.Tests.Unit` | Unit | none. The connection string names a closed port, and no test opens a connection (D330). |
| `MsgHatch.Data.EFCore.MySql.Tests.Integration` | Integration | The MySQL of `MsgHatch.Data.EFCore.Tests.Integration`, with a database of the migrations of the package (D180, D320) |
| `MsgHatch.Data.EFCore.MySql.Tests.Unit` | Unit | none. The connection string names a closed port, and no test opens a connection (D330). |
| `MsgHatch.Subscriptions.Data.EFCore.MySql.Tests.Integration` | Integration | The MySQL of `MsgHatch.Data.EFCore.Tests.Integration`, with a database of the migrations of both MySQL packages (D180, D320) |
| `MsgHatch.Subscriptions.Data.EFCore.MySql.Tests.Unit` | Unit | none. The connection string names a closed port, and no test opens a connection (D330). |
| `SchemaMigrator.Tests.Integration` | Integration | The SQL Server, the PostgreSQL, and the MySQL of `MsgHatch.Data.EFCore.Tests.Integration` (D180, D320) |
| `SchemaMigrator.Tests.Unit` | Unit | none. The connection strings name a closed port, and no test opens a connection. The tests set the environment variables of the process, so they run one by one (D330). |
| `MsgHatch.Data.MongoDb.Tests.Integration` | Integration | The MongoDB of `appsettings.Local.json`, which git ignores, or else MongoDB in a container through Testcontainers (D124, D183) |
| `MsgHatch.Data.MongoDb.Tests.Unit` | Unit | none. No test sends a command to a server (D330). A client that a test builds starts the background monitor of the driver, which no test waits for. |
| `MsgHatch.Subscriptions.Data.MongoDb.Tests.Integration` | Integration | The MongoDB of `appsettings.Local.json`, which git ignores, or else MongoDB in a container through Testcontainers (D124, D183) |
| `MsgHatch.Subscriptions.Data.MongoDb.Tests.Unit` | Unit | none. No test sends a command to a server (D330). |
| `MsgHatch.Dispatch.NamedPipes.Tests.Unit` | Unit | The named pipes of the operating system, between DI containers in the test process |
| `MsgHatch.Dispatch.RabbitMq.Tests.Unit` | Unit | none. A TCP listener in the test process closes each connection, so each connect fails, and `FakeTimeProvider` ends the pause. |
| `MsgHatch.Dispatch.RabbitMq.Tests.Integration` | Integration | A RabbitMQ broker, for example a local container, with its URI in `appsettings.Local.json`, which git ignores. Each test uses its own auto-delete exchange, and the signals declare only exclusive queues. A TCP forwarder in the test process closes the connections for the tests of a lost connection, which are skipped with the scheme `amqps`. With no URI, the tests use RabbitMQ in a container through Testcontainers (D592). |
| `MsgHatch.Inbound.MassTransit.Tests.Unit` | Unit | none. A MassTransit bus on its in-memory transport in the test process, with a substitute of `INotificationService`, or with the real pipeline on the in-memory stores (D424). |
| `MsgHatch.Inbound.MassTransit.Tests.Integration` | Integration | A RabbitMQ broker, for example a local container, with its URI in `RabbitMqIntegration:Uri` of `appsettings.Local.json`, which git ignores. The name of each queue and exchange of a test starts with the name of the project and a run id, and each test deletes them through `RabbitMQ.Client`, also the error queue (D424). With no URI, the tests use RabbitMQ in a container through Testcontainers (D592). |
| `MsgHatch.Templates.AspNetCore.Tests.Unit` | Unit | none. A `TestServer` runs the endpoints in memory, with a manager substitute for each key. |
| `MsgHatch.AdminUI.Blazor.Tests.Unit` | Unit | none. bUnit renders the components in memory. |
| `MsgHatch.Templates.AdminUI.Blazor.Tests.Unit` | Unit | none. bUnit renders the pages in memory, with substitutes of the query and command interfaces. |
| `MsgHatch.Templates.Liquid.AdminUI.Blazor.Tests.Unit` | Unit | none. bUnit renders the editor in memory, with a substitute of the template queries, `FakeTimeProvider`, and the loose JavaScript interop of bUnit. |
| `MsgHatch.Subscriptions.AdminUI.Blazor.Tests.Unit` | Unit | none. bUnit renders the pages in memory, with substitutes of the query and command interfaces, the verifier, and the content type registry. |
| `AdminUiExample.Tests.Unit` | Unit | none. A `TestServer` runs the host, and a fake primary HTTP handler is the API of `ExampleApp`. |

### Packages

- `Directory.Build.props` gives each project whose name ends with `.Tests.Unit`, `.Tests.Integration`, or `.Tests.Performance` the property `OutputType` `Exe`. It gives each unit and integration test project references to `xunit.v3`, `Microsoft.NET.Test.Sdk`, `xunit.runner.visualstudio`, `NSubstitute`, `NSubstitute.Analyzers.CSharp`, `Microsoft.Extensions.TimeProvider.Testing`, `Microsoft.Extensions.Diagnostics.Testing`, and `coverlet.collector` (D70).
- `MsgHatch.Tests.Unit` also references `Microsoft.Extensions.DependencyInjection` and `Microsoft.Extensions.Configuration`, for the DI container and the in-memory configuration of its tests. `MsgHatch.SourceGeneration.Tests.Unit` also references `Microsoft.CodeAnalysis.CSharp`. `ExampleApp.Tests.Unit` also references `OpenTelemetry.Exporter.InMemory`, and `Microsoft.AspNetCore.SignalR.Client` for the clients of the traffic hub. `MsgHatch.Channels.Email.AmazonSes.Tests.Unit`, `MsgHatch.Channels.Email.Resend.Tests.Unit`, `MsgHatch.Templates.Tests.Unit`, and `MsgHatch.Templates.Liquid.Tests.Unit` also reference `Microsoft.Extensions.DependencyInjection` and `Microsoft.Extensions.Configuration`. `MsgHatch.Channels.Email.Tests.Unit` also references `MsgHatch.Templates.Tests.Unit`, for its test types and its template files. `MsgHatch.Channels.Email.AmazonSes.Tests.Integration` and `MsgHatch.Channels.Email.Resend.Tests.Integration` also reference `Microsoft.Extensions.DependencyInjection` and `Microsoft.Extensions.Configuration.Json`, for the DI container and the appsettings files. The EF Core integration test projects also reference `Testcontainers.MsSql`, `Testcontainers.PostgreSql`, `Microsoft.EntityFrameworkCore.SqlServer`, `Microsoft.Data.SqlClient` 6.1.8 (the version with no known vulnerability of its dependencies), `Microsoft.Extensions.DependencyInjection`, and `Microsoft.Extensions.Configuration`, and `MsgHatch.Data.EFCore.Tests.Integration` also references `Microsoft.EntityFrameworkCore.Sqlite` for the SQLite examples of the README, and `Microsoft.EntityFrameworkCore.Design` for the generator of the migrations of the provider packages (D320). The other EF Core integration projects and `SchemaMigrator.Tests.Integration` reference `MsgHatch.Data.EFCore.Tests.Integration` for its fixture of the server, and its appsettings files reach their output. The EF Core unit test projects reference `Microsoft.EntityFrameworkCore.Sqlite`, `Microsoft.EntityFrameworkCore.InMemory`, and `MsgHatch.Data.EFCore.Tests.Unit` also `Microsoft.EntityFrameworkCore.Design` for the migrations of a host on SQLite. The MongoDB integration test projects reference `Testcontainers.MongoDb`, `Microsoft.Extensions.DependencyInjection`, `Microsoft.Extensions.Configuration`, and `Microsoft.Extensions.Configuration.Json`, and `MsgHatch.Subscriptions.Data.MongoDb.Tests.Integration` also references `MsgHatch.Data.MongoDb.Tests.Integration` for its fixture of the server. `MsgHatch.AspNetCore.Tests.Unit` and `MsgHatch.Subscriptions.AspNetCore.Tests.Unit` also reference `Microsoft.AspNetCore.TestHost`. The test projects of the four admin UI packages reference `bunit` 2.15.2 (MIT), and `AdminUiExample.Tests.Unit` references `Microsoft.AspNetCore.TestHost`. The performance projects reference `BenchmarkDotNet`.
- Each test project references the production project under test. A project with subclasses of a contract base class also references the test project that holds the base class.
- Before a package comes into the repository, the license of its pinned version is read from the package metadata. Only MIT, Apache-2.0, BSD-2-Clause, BSD-3-Clause, and ISC are allowed. A dual license is allowed when one of its licenses is allowed. No license is taken from memory. One exception: a transitive package of the database provider that a test project uses may have the license of the vendor of that provider, when no `src` package references it (D179).
- Assertions use the `Assert` class of xUnit. Fakes of the clock and the logger come from the Microsoft testing packages: `FakeTimeProvider` and `FakeLogger`. All other doubles are NSubstitute substitutes (D14). The exceptions are the fake HTTP handlers of the Resend tests and of `AdminUiExample.Tests.Unit`, because NSubstitute cannot configure the protected `SendAsync` of `HttpMessageHandler`, and the recording client proxy of the traffic hub in `ExampleApp.Tests.Unit`, which keeps the windows of each group.

### Stages

Each level runs in its own stage, and one glob on the path selects it:

| Level | Glob | Stage |
|---|---|---|
| Unit | `**/*.Tests.Unit/*` | The validation of each pull request |
| Integration | `**/*.Tests.Integration/*` | After the merge. The SES and Resend integration tests need an account in `appsettings.Local.json`. The EF Core integration tests and the tests of `SchemaMigrator` need the SQL Server of `SqlServerIntegration:ConnectionString` and the PostgreSQL of `PostgreSqlIntegration:ConnectionString` in `appsettings.Local.json`, or an agent with a container runtime (D180). The MongoDB integration tests need the MongoDB of `MongoDbIntegration:ConnectionString` in `appsettings.Local.json`, or an agent with a container runtime (D183). The SMTP integration tests need the Mailpit of `MailpitIntegration` in `appsettings.Local.json`, or an agent with a container runtime (D410). Testcontainers also starts its Ryuk container, which removes the containers of a crashed run. A machine with no Ryuk image sets `TESTCONTAINERS_RYUK_DISABLED=true` for its own run (D177). |
| Performance | `**/*.Tests.Performance/*` | A manual or nightly run on a dedicated machine |

The pipeline itself is out of scope. A unit test never needs a database server or a service, so the unit stage needs no infrastructure. Each test that needs no server is a unit test (D330), so the integration stage holds only the tests that need a server, and the unit stage checks each snippet of each README. The coverage of the unit stage leaves out the EF Core migrations that the tools write, because the integration stage runs them on real servers (D70). The SQLite tests need only the native SQLite library, which the `Microsoft.Data.Sqlite` package contains, and a temporary folder (D71).

### Names

- A test class is `{Sut}UnitTests`, `{Sut}IntegTests`, or `{Sut}PerfTests`, with the exact name of the system under test. For an interface with many implementations, the class names the implementation, for example `SqliteOutboxStoreUnitTests`.
- A test method is `Method_Condition_ExpectedResult`, for example `ClaimDueAsync_LeaseEnded_ReturnsMessageAgain`.
- A large test class is split into files with a suffix, for example `OutboxStoreTestsBase.ClaimDueAsync.cs`, and keeps one class name.
- The rename of a production type or member also renames its test classes, test methods, and files, in a separate commit.

### Contract base classes (D67)

Each domain interface whose implementations must behave alike has one abstract generic base class. The base class holds all use-case tests of the interface:

| Base class | Test project, folder `Contracts/` | Test data abstraction | Subclasses |
|---|---|---|---|
| `OutboxStoreTestsBase<TStore>` | `MsgHatch.Tests.Unit` | `IOutboxStoreTestData` | `InMemoryOutboxStoreUnitTests`, `FileSystemOutboxStoreUnitTests`, `SqliteOutboxStoreUnitTests`, `TenantOutboxDispatchStoreUnitTests`, `EntityFrameworkOutboxStoreIntegTests`, `MongoDbOutboxStoreIntegTests` |
| `InboxStoreTestsBase<TStore>` | `MsgHatch.Tests.Unit` | `IInboxStoreTestData` | `InMemoryInboxStoreUnitTests`, `FileSystemInboxStoreUnitTests`, `SqliteInboxStoreUnitTests`, `TenantInboxDispatchStoreUnitTests`, `EntityFrameworkInboxStoreIntegTests`, `MongoDbInboxStoreIntegTests` |
| `DispatchSignalTestsBase<TSignal>` | `MsgHatch.Tests.Unit` | none | `InProcessDispatchSignalUnitTests` |
| `AttachmentStoreTestsBase<TStore>` | `MsgHatch.Tests.Unit`, with its rows in `AttachmentStoreTestRows` | none: a subclass gives its storage, which the base deletes after each test | `InMemoryAttachmentStoreUnitTests`, `FileSystemAttachmentStoreUnitTests` |
| `TransportTestsBase<TTransport>` | `MsgHatch.Tests.Unit` | `ITransportTestDriver` | `EmailTransportUnitTests`, `SignalRTransportUnitTests`, `BrokerTransportUnitTests` |
| `BrokerClientTestsBase<TClient>` | `MsgHatch.Channels.Broker.Tests.Unit` | `IBrokerClientTestDriver` | `WolverineBrokerClientUnitTests`, `AmazonSnsBrokerClientUnitTests` |
| `RegistrySettingsStoreTestsBase<TStore>` | `MsgHatch.Tests.Unit` | `IRegistrySettingsStoreTestData` | `InMemoryRegistrySettingsStoreUnitTests`, `FileSystemRegistrySettingsStoreUnitTests`, `SqliteRegistrySettingsStoreUnitTests`, `EntityFrameworkRegistrySettingsStoreIntegTests`, `MongoDbRegistrySettingsStoreIntegTests` |
| `TemplateStoreTestsBase<TStore>` | `MsgHatch.Templates.Tests.Unit` | `ITemplateStoreTestData` | `FileSystemTemplateStoreUnitTests`, `EmbeddedResourceTemplateStoreUnitTests` |
| `TemplateEngineTestsBase<TEngine>` | `MsgHatch.Templates.Tests.Unit` | `ITemplateTestData` | `PlaceholderTemplateEngineUnitTests`, `LiquidTemplateEngineUnitTests` |
| `TemplateWriterTestsBase<TStore>` | `MsgHatch.Templates.Tests.Unit` | none: each test method uses a message type of its own | `FileSystemTemplateStoreWriterUnitTests` |
| `EmailClientTestsBase<TClient>` | `MsgHatch.Channels.Email.Tests.Unit` | `IEmailClientTestDriver` | `AmazonSimpleEmailServiceClientUnitTests` |
| `SubscriptionStoreTestsBase<TStore>` | `MsgHatch.Subscriptions.Tests.Unit` | `ISubscriptionStoreTestData` | `InMemorySubscriptionStoreUnitTests`, `FileSystemSubscriptionStoreUnitTests`, `SqliteSubscriptionStoreUnitTests`, `EntityFrameworkSubscriptionStoreIntegTests`, `MongoDbSubscriptionStoreIntegTests` |
| `SubscriptionCacheBackendTestsBase<TBackend>` | `MsgHatch.Subscriptions.Tests.Unit` | `ISubscriptionCacheBackendTestData` | `HybridCacheSubscriptionBackendUnitTests`, `FusionCacheSubscriptionBackendUnitTests` |
| `RecipientDirectoryTestsBase<TDirectory>` | `MsgHatch.Subscriptions.Tests.Unit` | `IRecipientDirectoryTestData` | `ExampleRecipientDirectoryUnitTests` |
| `SubscriptionQueriesTestsBase<T>`, `SubscriptionCommandsTestsBase<T>`, `RoutingVerifierTestsBase<T>` | `MsgHatch.Subscriptions.Tests.Unit` | `IManagementTestHost<T>`, which the subclass starts on the services of each test | `SubscriptionManagerQueriesUnitTests`, `SubscriptionManagerCommandsUnitTests`, `RoutingVerifierUnitTests`, and for the HTTP client `HttpSubscriptionQueriesUnitTests`, `HttpSubscriptionCommandsUnitTests`, and `HttpRoutingVerifierUnitTests` |
| `TemplateQueriesTestsBase<T>`, `TemplateCommandsTestsBase<T>` | `MsgHatch.Templates.Tests.Unit` | `IManagementTestHost<T>`; each test method uses a message type of its own | `TemplateManagerQueriesUnitTests`, `TemplateManagerCommandsUnitTests`, and for the HTTP client `HttpTemplateQueriesUnitTests` and `HttpTemplateCommandsUnitTests` |

#### Rules for a base class

1. The type parameter is constrained to the interface, for example `where TStore : class, IOutboxDispatchStore`. A store base class also takes a function that gives the tenant store of a key, so that it tests both parts of the store (D127). The subclass of a store base class gives each role of the store to the base, for example with `StoreRoles.OfOutbox(store)`, so the tenant composite, which a test resolves from the container, runs the same tests (D551).
2. The constructor takes the implementation under test and its test data abstraction. The base class never names a concrete type.
3. The test data abstraction does what the interface cannot do. It resets the storage, seeds a scenario, and reads the stored state back, for example the publish tries of a message. A driver abstraction makes the provider behind a client or a transport succeed, fail, or wait.
4. A real difference between implementations is a constructor parameter, not a reason to copy the tests.
5. The base class is `partial`, with one file for each operation of the interface.
6. The base class owns a `FakeTimeProvider` that starts at `2030-01-01T00:00:00Z`, and gives each time to the store (section 4.14).
7. The base class holds the shared factories and assertions as protected members. Each test method passes in each value that it asserts.
8. The base class resets the data through `IAsyncLifetime`: before and after each test for a test that writes, and one time for a group that only reads one seeded scenario. In `SubscriptionStoreTestsBase<TStore>`, the read group reads from the class fixture `AcmeAndGlobexScenario`, which seeds the scenario one time on storage of its own (D151).

#### Rules for a subclass

1. A subclass has a class declaration and one constructor. The constructor builds the implementation and its test data abstraction, and gives them to the base class.
2. A subclass adds a test method only for a behavior that is unique to its implementation, for example the version from the last write time of a template file.
3. A subclass that needs an xUnit fixture declares it with `IClassFixture<T>` or `[Collection]`. Without the declaration, xUnit cannot construct the subclass.
4. A store outside this repository, for example a SQL Server store of a consumer, gets the same coverage with one subclass. A package that publishes the base classes is out of scope.

#### Use cases of the store base classes

The roadmap lists the use cases of the other base classes.

- `AddAsync`: an empty batch, one message, several messages, a duplicate id inside one batch, and an id that is already stored. A duplicate id is stored one time.
- The tenants (D126, D127): the tenant store of one key does not see the messages of another key, and a message with another tenant gives `FailureTypes.ValidationFailed`. For the inbox, the same id with two tenants gives two messages, also when the two tenant ids differ only in case, and a change of one of them does not change the other. A tenant id with special characters goes through an add, a claim, and a completion unchanged.
- `ClaimDueAsync`: `maxCount` 0 gives `FailureTypes.ValidationFailed`. With `maxCount` 1 and 2, the claim returns at most that number. Of two due messages, the first added is due later: with `maxCount` 1, the claim takes the message that is due first, and with `maxCount` 2, it returns the two in the order of their due time (D144). A message that is not due yet is not claimed. The lease boundary has three rows: a claim at T + 29, T + 30, and T + 31 seconds after a claim with a lease of 30 seconds.
- `ClaimDueAsync` returns each message as its registered closed type, with its tenant, and without its tries. It claims the messages of all tenants. Two parallel claims get different messages.
- `ClaimDueAsync` gives `NextDueAtUtc`: null with no pending message, and else the earliest `NextTryAtUtc` of the pending messages after the claim, which includes the lease end of a claimed message. For the outbox, a message of another channel does not count.
- `IOutboxDispatchStore.ClaimDueAsync` claims only messages of its channel.
- After its lease, a finished message is not claimed again: a completed or permanently failed received message, and an outgoing message after a try with each final outcome. A message with a next try time is claimed only from that time, with three rows at the limit.
- The down state of a channel (D106). `SetChannelDownAsync` with the reason `Errors` writes one time, and a second call returns false and keeps the first state. The reason `Operator` replaces it. `SetChannelUpAsync` with the reason `Errors` does not end the reason `Operator`, and with no reason it ends each reason. Of two parallel `TryStartChannelCheckAsync` calls, exactly one returns true. A claim of a down channel returns no message, and returns the down state.
- The state rows (D277): the version, `PreviousKind`, and `PreviousDuration` of each row, no row for a call that does not change the state, the rows of `GetChannelStatesAsync` with the row current at `fromUtc`, rows older than 30 days, and one row with no error from two parallel changes.
- The management members (section 4.19): each filter of `QueryAsync` and a combination of filters, the order newest first, a cursor over three pages while a message changes its status, `IncludeTest`, `DueBeforeUtc`, the counts of `CountAsync` with `OldestDueAtUtc`, `GetAsync` with all tries in order, and the rules of `RetryAsync` and `CancelAsync` for each status, for an active lease, and for an expired message. `CountAsync` of a tenant store counts only its tenant, and of the outbox dispatch store all tenants. `PurgeAsync` deletes only finished messages before the given time, at most `maxCount`, and keeps each pending message. A cancelled received message with no try is purged by its `CreatedAtUtc`.
- `RecordTryAsync`: each `PublishOutcome` gives the status of section 4.6. All tries stay in order, and a try number that is not the stored `TryCount` plus 1 changes nothing.
- Each stored text round-trips unchanged, also with accented characters, for example Hungarian `ő` and `ű`, and with special characters, for example `"`, `\`, `<`, and `&`.
- `MessageFlags` round-trip unchanged. `DeleteTestDataAsync` deletes the test messages of all tenants and their tries, keeps each message without the flag, and returns the number of deleted messages. A second call returns 0.

### Test design rules

- A unit test is preferred. An integration test exists only for a real out-of-process dependency: Amazon SES, Resend, and an SMTP server (Mailpit) for their email clients, SQL Server and PostgreSQL for the EF Core stores and their migrations, and MongoDB for the MongoDB stores (D124). The contract tests of the EF Core stores also run on the EF Core SQLite provider as unit tests (D318). A secret of an integration test goes only into `appsettings.Local.json`, which git ignores, never into a file in the repository. SQLite runs in process, so its tests are unit tests (D71).
- Tests reach the code only through its public API (D68). An internal type, for example the dispatch loop, the pipeline, `RetrySchedule`, the template selector, or the template parser, is tested through the public interface that uses it.
- A test that needs a DI container builds it with the setup methods of a host: `AddMsgHatch()` and the `Use…` methods. After the setup, it replaces only the doubles, through the factory overloads. No test copies the body of a setup method.
- Each test has `// Arrange`, `// Act`, and `// Assert` comments, one behavior, and no `if`, loop, or `try` in its body.
- A data-driven test is a `[Theory]` with typed `TheoryData<…>` rows, one named row for each case. Each limit gets three rows: one value below it, one at it, and one above it. The limit values are literals in the rows, never the constants of the production code.
- Each validated input gets the cases of its type. A string gets null, empty, only whitespace, and accented or special characters. A number gets zero, a positive value, and a negative value. A collection gets null, empty, one item, several items, and a duplicate item.
- Each options class gets one data-driven test for its attributes and its rules across properties, with the limits of section 4.4. A failure row asserts the name of the failed property. It does not assert the rest of the message.
- A failure test asserts a stable identifier: the `FailureType` code, the log event id, the HTTP status code, the exception type, or the name of the failed property. It never asserts the text of a message.
- A test asserts a collection whole, with at least two elements.
- A factory gives a valid object by default (D69). A value that an assertion reads is bound to a local variable, and the Act and the Assert read that variable.
- Each async test passes `TestContext.Current.CancellationToken` to each call that takes a token.
- Each SQLite test uses its own database file in the shared temporary folder `msghatch-tests`, so the SQLite tests can run in parallel with the other unit tests. The test deletes its database file and the WAL files of it at the end. The store does not create a folder, and the base classes reset the storage before and after each test, so a folder for each test cannot be deleted at a reset. The connection string comes from a configuration layer of the test, bound to `SqliteStoreOptions` (D65), not from code. A file, not an in-memory database, is necessary, because the tests open two connections and two store instances on the same database.
- A run that reports 0 tests is a failure. VSTest can report an empty xUnit v3 run as a pass, so each run's test count is read.
- A test that waits on purpose for more than 20 seconds of real time has `[Trait("Category", "Slow")]`, and `--filter "Category!=Slow"` leaves it out (D336).
- The test classes that listen to the spans of MsgHatch are in the one xUnit collection `Telemetry`, so they never run in parallel. An `ActivityListener` is global, and a span changes the trace context of the messages.
- The README tests (D311): `Directory.Build.props` links `tests/Shared/ReadmeCheck.cs` into each unit and integration test project, with the folder of the project as assembly metadata. The test project of each package has `ReadmeUnitTests`, or `ReadmeIntegTests` for the 4 EF Core and MongoDB store packages, which open no connection. Each class runs:
  - `ReadmeCheck.AssertSnippets()`: each C# block of the README equals a region `#region readme:name` of a test file of the project, with the indent removed. Each JSON or Razor block equals the file `Readme/name.json` or `Readme/name.razor`. A marker with no source, a source with no marker, and a C# or JSON block with no marker fail.
  - `ReadmeCheck.AssertOptionsTables(types)`: the README has one options table for each given options type, and no other. Each table names each public property that the configuration binder can fill, a property with a public setter or a get-only collection, and no other name.
  - One test for each region, which runs the example. A setup test builds the services and resolves the main service, and reads the options of `Readme/options.json` through `ReadmeCheck.ReadSettings`, so the JSON example binds and passes the options validation. A table whose options only code can set, for example a function, has no JSON example: a sentence before the table says that its options are code only, and a C# region of the same README sets each of its options.
- `ReadmeCheckUnitTests` in `MsgHatch.Tests.Unit` tests the check itself on a README in the test.
- Each new test fails first (section 5.3).

## 5.6 Versions and packages

### Versions (D307, D335)

- `Directory.Build.props` sets one `VersionPrefix` for each project. A build with no suffix gives this version, and the workflow adds the suffix `ci.<run number>` to each build with no version tag.
- A milestone that changes a library project under `src/` raises the version one time: the patch for fixes only, the minor for a new feature, and the major for a breaking change. A change of only tests, examples, docs, or READMEs raises nothing. `AGENTS.md` has the same rule.

### Compatibility promise (D335)

SemVer covers the public API, the configuration keys, the HTTP routes and bodies, and the stored data:
- A breaking change of one of them raises the major. A removed or renamed configuration key, HTTP route, or member of an HTTP body is a breaking change.
- A new member of a public interface that a host or a package can implement, for example a transport, a template engine, a dispatch signal, or a subscription store, gets a default implementation when a correct default exists. With no correct default, the member waits for the next major version.
- A role interface of a dispatch store (D551) gets no new member in 1.x. A new role is a new interface (D552).
- Each 1.x version reads the data that each earlier 1.x version wrote (`docs/stores.md`). A schema change comes with a migration in the provider packages.
- `PublicAPI.Shipped.txt` of each package lists its published members, and a line of it changes only in a new major version (D544).

### Packages (D308)

- Each project under `src/` except `MsgHatch.SourceGeneration` and `MsgHatch.SourceGeneration.Http` is a package, 46 packages in all. The package id is the project name. The examples and the test projects are not packages.
- A pack turns each project reference into a package dependency with the version of the pack. For example, `MsgHatch.Channels.Email.AmazonSes` 0.1.0 depends on `MsgHatch.Channels.Email` 0.1.0 or later. A project reference with the metadata `ExactVersion="true"` gives the exact range `[0.1.0]` (D372). The 7 subscription data packages set it on the reference of the base data package that gives them internals, and the 6 EF Core provider packages set it on the reference of the package of their model (D527), so 13 pairs have an exact range. An analyzer reference with `ReferenceOutputAssembly="false"` gives no dependency.
- `MsgHatch.Templates` carries the generator assembly in `analyzers/dotnet/cs`, so the placeholder payload generator runs in each consumer. The assembly also holds the HTTP client generator, which adds its internal attributes of the namespace `MsgHatch.Http` to each consumer compilation. A consumer does not use them, and an internal type of one assembly does not conflict with another assembly.
- The SDK adds Source Link, so the nuspec of each package holds the repository URL and the commit. Each package has a symbol package `.snupkg`.
- Each package has the icon `icon.png` in its root as `PackageIcon`. `Directory.Build.props` packs it from `assets/icon.png`: a 128 × 128 PNG, which is transparent outside the rounded tile. nuget.org takes a PNG or a JPEG of at most 1 MB, and recommends 128 × 128. `assets/icon.svg` is the source of the PNG.

### `pack.ps1`

`pwsh ./pack.ps1 [-VersionSuffix <suffix>]` packs the solution in Release into `artifacts/packages`. It fails when:
- A package has another version, no license expression `Apache-2.0`, another copyright than `Copyright 2025-2026 Tamás Bilik` (D385), no description, no tags, no repository commit, or no symbol package.
- A package breaks the public API of its baseline package, the published version of `PackageValidationBaselineVersion` (D335). The package validation of the SDK compares them, for example with the error CP0002 for a removed member. The restore of each package project downloads the baseline package from nuget.org into the NuGet package folder. A new library project has no published package, so its project file sets an empty `PackageValidationBaselineVersion` until its first publish. Else its restore fails.
- A package has no icon `icon.png`, or its icon is not a 128 × 128 PNG of at most 1 MB.
- A package depends on `MsgHatch.SourceGeneration` or `MsgHatch.SourceGeneration.Http`, or on a MsgHatch package of another version.
- A package has no exact range on a base package that gives it internals (7 pairs, D372), no exact range on the package of its model when it has a migration `Initial` (6 pairs, D527), or an exact range on another MsgHatch package, so 13 pairs have an exact range. `Get-CoupledBaseIds` finds the 7 pairs from `InternalsVisibleTo`, and the 6 pairs from the files `Migrations/*_Initial.cs`, with the id of the model package as the id of the project less its last segment (D543). The failure text names the cause of each pair.
- A dependency on a package of the list `$requiredUpperBounds` of the script has no upper bound or another one. The list gives the reason of each bound, and the failure text names it. Today the list has one entry: `MassTransit` below `9.0.0`, because MassTransit 9 and later need a commercial license (D589). The list is in the script, so a change of `Directory.Packages.props` that drops the bound fails the pack.
- With the environment variable `MsgHatchDependencies` `Lowest`, a dependency on a package that is not a MsgHatch package has no `Update` line in the item group of the lowest versions of `Directory.Packages.props`, or does not start with its lower bound (D590). A value of the variable other than `Latest` or `Lowest` also fails the script. Its last line names the value.
- A packable project under `src/` has no package, or a package has no packable project under `src/`.
- `MsgHatch.Templates` has another analyzer than `MsgHatch.SourceGeneration.dll`, or its generator holds the HTTP API client generator (D385), or a package does not hold a file of the `wwwroot` folder of its project or the bundle of its scoped CSS.
- The restore or the publish of the host `tests/PackageSmoke` against the packages fails, or the publish output has no file under `wwwroot/_content/MsgHatch.AdminUI.Blazor` (D591). A build alone does not fail for a missing static web asset. The project references `MsgHatch.Channels.Email` (the generator of `MsgHatch.Templates` through a dependency), `MsgHatch.Subscriptions.Data.Sqlite` and `MsgHatch.Data.EFCore.SqlServer` (2 exact pairs), and `MsgHatch.AdminUI.Blazor` (the static web assets), each with the version of the pack in the property `MsgHatchVersion`. The script writes `artifacts/package-smoke/nuget.config` for each run: the ids `MsgHatch` and `MsgHatch.*` come only from `artifacts/packages`, and each other id from nuget.org, or from each source of the environment variable `RestoreSources` when the machine sets it. `dotnet restore --configfile` runs with no `RestoreSources` in its environment, because the property replaces the sources of a `nuget.config` (NU1100), and with the folder of packages `artifacts/package-smoke/packages`. Each run first deletes the folder `artifacts/package-smoke`, so no stale package or publish output of the same version stays. Then `dotnet publish --no-restore` publishes the project into `artifacts/package-smoke/publish`. This check is the last one, and it also runs when a check of a package fails, so one run gives each failure, and a failure of the host shows apart from a failure of the package checks.

### `aot-check.ps1`

`pwsh ./aot-check.ps1` checks the AOT packages (D402). It fails when:
- A package of its list does not set `IsAotCompatible` `true`, or a project under `src/` outside the list sets it. It reads the property with `dotnet msbuild -getProperty`.
- The project references or the `TrimmerRootAssembly` items of `tests/AotProbe` differ from the list.
- The trimmed, self-contained publish of `tests/AotProbe` for the runtime identifier of the machine fails, gives an IL warning that the list of allowed warnings does not have, or does not give an allowed warning (D444).

The publish downloads only the runtime packs of the frameworks that the probe app references. A normal build of the probe app trims nothing, and downloads no runtime pack (D445). `tests/AotProbe` is in `MsgHatch.slnx`, is not packable, and has no test.

### `release-tag.ps1`

`pwsh ./release-tag.ps1 -Tag <tag> -Commit <commit>` checks a release tag (D596). A release tag is `v` and the `VersionPrefix` of `Directory.Build.props`, for example `v1.0.0`, with an optional suffix `-` and a prerelease of SemVer 2.0, for example `v1.0.0-rc.1`: parts of `[0-9A-Za-z-]+`, separated by `.`. The full tag must agree with this rule. The script reads no tag of git. It fails when the tag has another form, for example `v1.0.0-`, `v1.0.0-rc..1`, or `v1.0.0+build`, when `-Commit` is not a commit, or when `origin/main` does not hold the commit. Else it writes the suffix, for example `rc.1`, or an empty text for a tag with no suffix. When the environment variable `GITHUB_OUTPUT` is set, it also writes the line `suffix=` and the suffix to that file, only after each check passes.

### The GitHub workflow `.github/workflows/build.yml` (D309)

- On each push of a branch and each pull request, its job `build` installs the SDK of `global.json` on a Linux runner, runs `pwsh ./coverage.ps1`, `pwsh ./pack.ps1 -VersionSuffix ci.<run number>`, and `pwsh ./aot-check.ps1`, and keeps the packages as the artifact `packages`. The pack step also publishes `tests/PackageSmoke`, with the packages that are not MsgHatch packages from nuget.org (D591). It runs no integration test.
- On each push of `main` and each tag `v*`, its job `integration` installs the SDK of `global.json` on `ubuntu-22.04` (D600), and runs `pwsh ./coverage.ps1 -IncludeContainerIntegration -MinimumAssemblyLineCoverage 80` with `MsgHatchDependencies` `Lowest` (D590, D592, D593). So the unit test projects and the 15 integration test projects with no `IntegrationNeedsAccount` run, and each integration project starts its servers in containers through Testcontainers, from the images of its fixtures with their tags and digests. The report fails when an assembly has less than 80 % line coverage. After a failure, the job uploads the deadlock graphs that the SQL Server fixture saved from its own containers, as the artifact `deadlock-graphs` (D622). The SES, Resend, and SNS projects set `IntegrationNeedsAccount`, and run only on the machine of the owner. A pull request does not run the job until the owner asks.
- The job `build` runs on `ubuntu-latest` (D313). 4 unit tests are skipped there, and run on a Windows machine of a developer: 2 tests of `MsgHatch.Templates.Tests.Unit` check that a reader that holds a template file open blocks a save and a delete, which is a file lock of Windows, 1 test of `MsgHatch.Templates.Tests.Unit` denies the listing of a folder with a Windows access rule, and 1 test of `MsgHatch.Data.FileSystem.Tests.Unit` holds a state file with delete access, as a rename of Windows holds it.
- On a tag `v*`, the checkout of the job `build` fetches the whole history, so the check has `origin/main`. Each other run fetches one commit. The expression of the fetch depth gives the text `'0'` and not the number 0, because the number 0 is false in an expression of GitHub. The step after the setup of the SDK runs `release-tag.ps1` with the tag from the environment variable `GITHUB_REF_NAME` and the commit from `GITHUB_SHA` (D596). The tag never goes into the text of a script, because a tag name can hold `'` and `;`. A failed check fails the job. The job sets `MsgHatchDependencies` to `Lowest` for the whole job, so the unit tests and the pack use the lowest versions (D590). The step of the release pack gets the suffix from `GITHUB_OUTPUT` through its environment variable `VERSION_SUFFIX`, and runs `pack.ps1 -VersionSuffix` with it: the tag `v1.0.0-rc.1` gives the packages `1.0.0-rc.1`, and the tag `v1.0.0` gives the packages `1.0.0` with no suffix. Each other run keeps `Latest`. Then its job `publish`, which needs the jobs `build` and `integration`, in the environment `nuget` gets a temporary API key through trusted publishing: `NuGet/login` sends the OIDC token of GitHub and the nuget.org user name of the secret `NUGET_USER`. `dotnet nuget push` sends the packages and the symbol packages of the same folder, and `--skip-duplicate` makes a second run safe.
- A tag `phase-N` starts no run.

### Package READMEs (D310, D311, D471)

- Each project under `src/` has a `README.md`, and each package carries it as `PackageReadmeFile` in its root. `pack.ps1` fails for a package with no README.
- A package README has these parts, in this order (D595): the title and what the package does, `## Install`, `## Quick start`, the sections of its topics, `## Options` or one sentence that the package has no options, and `## Links`. `## Links` links to the root README, to the design, and to the related packages, with absolute GitHub URLs. The README of a project that is no package, for example a source generator, needs no such order.
- No README under `src/` has a decision id or a review id: a sentence states the rule in its own words, or links to the design. A review id has 1 or 2 capital letters, a dash, and a number, for example `I-10` (D603). The unit test `ReadmeStructureUnitTests` of `tests/MsgHatch.Tests.Unit` fails for a decision id, for a review id, for a section `Version history`, and for a package README with no `Install`, `Quick start`, and `Links` headings in this order, with `Links` as the last heading.
- A README has no version history and no release notes (D471). `CHANGELOG.md` at the root of the repository starts at the first published version. It has one entry for each version, newest first: the version, the date of the commit that sets the version, and the changes. A breaking change starts with "Breaking:". No project file sets `PackageReleaseNotes`. `docs/history-0.x.md` is the archive of the entries of the 0.x versions, and no change edits it.
- nuget.org renders CommonMark through Markdig, with tables and code blocks, but no HTML and no image or link with a relative path. So a README links with absolute GitHub URLs, and its markers are link reference definitions, which no renderer shows: `[//]: # (snippet: name)` before a code block, and `[//]: # (options: Type)` before an options table.
- A change of a library project keeps its README in sync in the same commit (`AGENTS.md`).

### Release steps (D335, D596)

The owner does each push, each tag `v*`, and each approval of the job `publish`. No session pushes a tag `v*`. nuget.org never deletes a version, so the release 1.0.0 publishes `1.0.0-rc.1` first.

#### Setup before the first publish

- A trusted publishing policy on nuget.org for the repository, the workflow file `build.yml`, and the environment `nuget`, with the scope "Push new packages and package versions" and the glob `MsgHatch*`. The glob `MsgHatch.*` is not enough, because no document of nuget.org says that it matches the root package `MsgHatch`, whose id has no dot.
- The policy is active. A new policy, usually of a private repository, is active for 7 days, and becomes inactive with no publish in that time. The owner can start that time again on nuget.org.
- The nuget.org user name is the repository secret `NUGET_USER`, and the environment `nuget` has a required reviewer.
- The private vulnerability reporting of the GitHub repository is on, because `SECURITY.md` sends each report to it.

#### Before a tag

- The CI run of the commit passes, with the jobs `build` and `integration`.
- Each integration project of `AGENTS.md` passes on the local servers and accounts of the owner.

#### Release candidate

1. The owner pushes `main` with the commit that sets the version, because `release-tag.ps1` takes only a commit of `origin/main`.
2. The owner pushes the tag, for example `v1.0.0-rc.1`, on that commit, and approves the job `publish`.
3. The owner checks the page of each package on nuget.org.
4. The owner builds `tests/PackageSmoke` from nuget.org, with the `nuget.config` of the root of the repository and `-p:MsgHatchVersion=1.0.0-rc.1` (D591).

#### Release

1. The owner pushes `main` and the tag, for example `v1.0.0`, and approves the job `publish`.
2. The owner checks the page of each package on nuget.org: the README, the icon, the dependencies, and the symbols.
3. `PackageValidationBaselineVersion` in `Directory.Build.props` becomes the published version, for example `1.0.0`. So each pack compares the public API with the last published version. The project file of a package that this release published for the first time loses its empty `PackageValidationBaselineVersion`.

#### Fallback for a refused package id

When nuget.org refuses a new package id with 403, the owner creates a scoped API key with the scope "Push new packages and package versions", the glob `MsgHatch*`, and an expiry of 1 day. With this key, the owner pushes the packages of the artifact `packages` of the run. `--skip-duplicate` makes a push after a partial push safe.
