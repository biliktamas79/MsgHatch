# AGENTS.md

This file provides guidance to coding agents when they work with code in this repository.

## State of the repository

MsgHatch is a .NET 10 library for message routing, message templates, and delivery through an inbox and an outbox. The optional package `MsgHatch.Subscriptions` adds managed subscriptions. The code arrives in phases, as `docs/roadmap.md` describes. Each phase ends in a tested and working state. Phases 0 to 56, 58 to 85, and 79b are done: the core, the channels, the file and SQLite stores, the subscription router with its stores, cache, and HTTP endpoints, the example app, the benchmarks, the routing verification, the delivery management, the registry administration, a store for each tenant, the EF Core stores on SQL Server, the MongoDB stores, the Amazon SES client against a real account, the dispatch signal between the processes of one machine, the company folders of the template stores, the Liquid email templates, the template library that knows no channel, the HTTP API of the templates, the query and command interfaces of the management APIs with their contracts packages, the HTTP clients of the management APIs with their source generator, the admin UIs of the subscriptions and the templates with the Liquid editor, the template preview with sample payloads, one layout of the admin pages, the registry queries with their HTTP client and the read-only pages of the channels and the message types, the state history of the channels with the new order of the admin pages, the channel check, the removal of the open allocations of the hot path, the registry commands with the edit pages of the channels and the message types, the query and command interfaces of the delivery with their HTTP client, the delivery pages with the pause and the resume of a channel, the Amazon SNS broker client, the MongoDB change stream signal, the RabbitMQ dispatch signal, the versions and the NuGet packages, the package READMEs, and the atomic state rows of the file store with the build on Linux, one bind of the core options in `AddMsgHatch`, the tenant-wide SignalR messages, the SignalR demo dashboard, the package versions that float within their major, the EF Core stores on each relational provider with the SQL Server packages and the schema migrations, and the PostgreSQL packages of the EF Core stores, the EF Core tables in their schema with no prefix, with the exception classifiers and the JSON type of the EF Core stores, the channel packages under `MsgHatch.Channels`, the MySQL packages of the EF Core stores, the package icon, and the root of the configuration sections with the move of the tests that need no server to the unit test projects, the inbox in the transaction of the host, the PostgreSQL dispatch signal, and the traffic monitoring in the library with its hub, its client, and its admin page. Phase 58 added the live traffic example of `ExampleApp` and `AdminUiExample`, and changed no package. Phase 59 moved the traffic monitoring of the example into the packages, as version 0.11.0. Phase 60 fixed the blockers of the pre-publish review, as version 0.12.0: the dots in the file names of ids, a failed add of a file store, the claim loop after an exception, the default JSON of the cached subscriptions, the `/me` routes as their own group, the policy of the admin pages, and the output limit of a Liquid render with the trust in template authors (D357 to D361). Phase 61 added the email address lists, as version 0.13.0: `EmailMessage.To` as a list with `ReplyTo`, the display names with the address rules of D355, `EmailSenderOptions` for each email registration, the address target, and the subscriptions for addresses (D351 to D356). Phase 62 added the partials of the Liquid engine, as version 0.14.0: `Fluid.Core` 3 with an own member access of the payload, the reserved message type `Partials` of the template store, the tag `render` with the fallback of the store of the tenant, the company folder, and the default language, no tag `include`, the check and the save of a partial with the Liquid engine, and a layout partial in the email F of `ExampleApp` (D362 to D366, D390). Phase 63 fixed the urgent findings of the pre-publish review, as version 0.15.0: one `Problem(Failure)` of the three `.AspNetCore` packages with a fixed detail of a server error, the name of the exception type as the message of an exception of host code with the log event 1401, no payload value in the BSON number error, `CanAccess` of the management routes before a `tenantId`, the check of `ITenantSource` before a keyed resolve, and the whole key of a message file of the file store (D367 to D371). Phase 64 froze the API before the release 1.0.0, as version 0.16.0: the exact versions of the coupled packages, the claim check in the complete and the fail of an inbox message, the version of a template as a JSON string, the flags as a 64-bit number and the version of the stored formats, the subscriptions in pages, the awaited traffic access rule, the UTC names of the API, the internal types that only the setup methods build, the pinned actions of the workflow, the checks of the input, the HTTP contract and the client addresses, the indexes and the escaped names of the stored formats, the contracts of the stores and the setup, the cached subscriptions in a distributed cache, the limits of a Liquid render, a typed email address, and the error texts that state the rule and its data (D372 to D381, D385 to D389, D397). Phase 65 fixed the quality findings of the pre-publish review, as version 0.16.1, with no change of the public API: the hot paths and the caches, the token of the SQLite stores, the record of a send after a stop, the disposal of the dispatch signals, the calls and the loads of the admin pages, the findings of the dispatch, the setup, the subscription caches, each store, the channels, the generators, the templates, and the clients, a modal `AdminDialog` with Escape, CA2007 for the client packages, and the copyright 2025-2026 (D382 to D385). Phase 66 added the tenant registry, as version 0.17.0: the selection of the tenant source with `UseTenantSource`, `UseConfiguredTenants`, or `UseStoredTenants`, the tenant registry store in each store package with a migration for each EF Core provider, the cache of the stored tenants, the tenant queries and commands with their HTTP routes and client, and the tenant pages of the admin UI (D391 to D396, D412). Phase 69 added the context ids of the log events, as version 0.17.1: each event holds the meaningless ids of its fact, the tenant, the company, the user, the subscription, the message, the message type, and the channel, and each log call stays free of allocations (D37). Phase 70 turned off the retries of the AWS SDK in the SNS client, as the SES client does, as version 0.17.2 (D414). Phase 67 added the SMTP email client, as version 0.18.0: the package `MsgHatch.Channels.Email.Smtp` on MailKit 5 with three TLS modes and no fallback to plain text, a pin of the server certificate, a login with a password or with an OAuth2 access token of the host, a pool of the connections, the error mapping, the tests against Mailpit, and the reply of the provider with each publish try (D403 to D411), and the error types `Unauthenticated` and `CredentialsUnavailable` of the domain (D440). Phase 68 made 19 more packages AOT-compatible, as version 0.19.0, so 34 packages set `IsAotCompatible`: the channel packages, the file and SQLite store packages, the dispatch signals, the 4 cache packages, and `MsgHatch.AspNetCore` with the request delegate generator. The 8 EF Core packages, the 2 MongoDB packages, and `MsgHatch.Templates.Liquid` mark their setup methods with `RequiresUnreferencedCode` and `RequiresDynamicCode`, and `aot-check.ps1` checks the flags and a trimmed publish of the AOT packages in the workflow (D399, D400, D402, D442 to D445). Phase 73 gave the SES, Resend, and SNS clients the error types of the credentials, as version 0.20.0: `Unauthenticated` for the codes of a refused AWS credential and for an error of the Resend API key, with a Critical event of a send, `CredentialsUnavailable` and a Critical event when the AWS SDK has no credentials, and `Unavailable` with the Critical event of the account or the topic for each other AWS error with the status 401 or 403 (D446 to D451). Phase 71 added the inbound MassTransit adapter, as version 0.21.0: the package `MsgHatch.Inbound.MassTransit` on MassTransit 8, with `UseMassTransitInbound`, the endpoint method `MsgHatchConsumer<TEvent>` in place of a hand-written consumer, the modes `Process` and `Accept`, the message id, the tenant, and the test flag of a MassTransit message, an exception for each error so that MassTransit retries or moves the message, and the tests on the in-memory transport and on RabbitMQ (D415 to D424). Phase 72 added the health checks, as version 0.22.0: `WithDispatchHealthCheck`, `WithInboxStoreHealthCheck`, `WithOutboxStoreHealthCheck`, `WithOutboxBacklogHealthCheck`, and `WithChannelHealthCheck` for `Microsoft.Extensions.Diagnostics.HealthChecks`, with the short forms of the channel packages, `CheckHealthAsync` of each dispatch store, a result cache that reads the claims of the loops first, a check of the provider of an idle channel in the background, and the routes `/health`, `/health/live`, and `/health/ready` of `ExampleApp` (D430 to D439, D441). Phase 74 added the parent mode of the inbox span and the linked trace id in the logs, as version 0.23.0: `ConfigureTelemetry` and the option `MsgHatch:Telemetry:InboxTrace` with the modes `Link` and `Parent`, the process span of a first try as a child of the stored trace context in the parent mode, the stored trace context for the outgoing messages of an inbox message with no span, and the logger scope `LinkedTraceId` of each inbox message and each send with a stored trace context (D452 to D456). Phase 75 added the release of the claimed messages that did not start at a stop of the host, as version 0.24.0: `ReleaseAsync` of each dispatch store with no default implementation, the release in one call after the workers of a loop end, the release of the positions of a batch that did not start before a cancel, the notify of the topic, the events 1406 and 1407, and one update for each lease end in the SQLite and EF Core stores (D457 to D460, D462). Phase 76 fixed the stop of the host, as version 0.24.1: the release of the claimed messages at once at the stop, while the workers end, the release in the store of each tenant at the same time, the kept messages of a cancelled tenant claim, the event 1408 of a failed notify after a release, the QUIT of the idle SMTP connections at the same time within 2 seconds, the write of the waiting notifications of the signals at their dispose, the close of the cursor of the MongoDB watch in the background, and the grace period of the container in the README of `MsgHatch.Domain` (D463 to D468). Phase 77 logged a failed notify after a stored change, as version 0.24.2: the Warning event 1805 of a resume or a retry of the delivery commands, the Warning event 1409 of a channel check that marks a channel up, and the exception of the event 2700 of the inbox wake after the commit of the host, with no exception that leaves the command, the check, or the save of the host (D469, D470). Phase 78 fixed the 2 blockers of the library review, as version 0.24.3: the check of the name of the server certificate in the RabbitMQ dispatch signal with the scheme `amqps`, and the read of a verification row with a tenant or an address target with no id (D472, D473). Phase 79 made the routes and the pages fail closed, and gave each input a limit, as version 0.25.0: authorization on each route group, the delivery routes that act on all tenants in their own group, a current tenant for the `/me` routes of a host with tenants, the policy check of each admin page before its first read, one filter of the JSON content type for each route group, the refusal of a request body with an unknown member, a body limit for each route group and a limit for the count of a purge, the fixed detail of each error with a status of 500 or more, the reads of the test scopes in a routing verification, which ends at the first error of the store, the protected administrator routes of the subscriptions in the example, the exception type and the provider code as the text of a store error, a parse cache with a size limit for each template store, the check of the tenant of an event against the tenant source, and the escape of the Windows device names in the file names (D474 to D496). Phase 79b closed the open points of the reviews of phase 79, as version 0.26.0: the exception of a store error in the log, the name of the type and the position as the text of a JSON error, the path inside the store in the messages of the file stores, both fixes in the message of a name or a path that is too long, the limit of a parse cache from the configuration, a new load of an admin page when the policy refuses the new authentication state, and the check of the tenant of the `/me` routes against the tenant source (D496 to D504). Phase 80 fixed the delivery guarantee, and gave each stored format its last change before the freeze, as version 0.27.0: no send to a claim whose lease ended, the outbox keeps the routes of an event that succeeded when another route has a transient error, the end of a message after 5 claims with no recorded try (the claim count of each dispatch store, the error type `TooManyClaims`, and the events 1410 to 1412), a route with a target that is not valid fails alone, the finish of an add of the file store that a stop of the process cut, the purge of the MongoDB stores and of the EF Core stores through an index, the owner index in the SQLite lookup of the user subscriptions, a wait before a new try of a subscription write with one try at a time, a time limit of a MongoDB write with the give-back of a failed claim, the MySQL server version from an option, and one `Initial` migration for each provider package with an exact range on the package of its model (D505 to D543). The MariaDB probe of the phase failed (D541), so the 2 MySQL packages do not support MariaDB until a phase after the release 1.0.0 (D542). Phase 81 froze the API a second time, as version 0.28.0: a file `PublicAPI.Unshipped.txt` in each package that lists each public member, the id `MsgHatch` of the root package, the suffix `.Blazor` of the 4 admin UI packages, the failure types `Failure`, `FailureOr<T>`, and `FailureType`, init properties for the records that a host or a store builds, tolerant responses with body records for the delivery and traffic APIs, the dispatch stores split by role, the batch reads of the cache, the directory, and the traffic resolver, internal types and constructors that no host uses, a timeout of the Resend client, one bind of the tenant cache options, the read of the subscription store below the cache in the manager, and the filters of the subscription list in the store (D544 to D569). Phase 82 fixed the quality findings with no change of the public API, as version 0.28.2: the cache entries removed after each started change, the stop of a cache batch at the first failed batch, the traffic monitor, the health checks, and the RabbitMQ signal that stay alive after a fault, one rule of a known language, the fixes of a wrong sender, an expired connection, a host client, and a server with no login in the channels, the subscription router that is linear in the size of the scope, the work of the user that the admin pages keep, and the allocation gate of the benchmarks (D570 to D588). Phase 83 made the release path and the documents, as version 0.28.3: the upper bound of MassTransit, the lowest versions of a release, the build of a host against the packed packages, the integration job with containers and a floor for each assembly, a release candidate from a tag with a suffix, the security policy, one structure of the package READMEs with no decision id, the root README with a first delivered message, the traffic monitor with no closure, the spelling of a culture in the error text, the background close of the SMTP pool, the dispose through each wrapper of an object of the host, and the lock count of the parse caches, with the job `integration` on `ubuntu-22.04` (D589 to D600). Phase 84 refused a language with an underscore and an empty language, as version 0.28.4: in ICU mode, .NET names the culture of `en_US` as `en_us`, so the rule of a known language now also needs no underscore, and the error text proposes `en-US`, and the email composer refuses an empty language of the directory (D576). Phase 85 made the last changes of the stored formats and the READMEs before 1.0.0, as version 0.29.0: `TraceParent` with the length of a name and `ClaimCount` with no default in the EF Core model, with a new `Initial` migration for each core provider package (D601), each stored format at the version 1, with no upgrade loop of the SQLite schema and a required `claimCount` in each read (D602), and no review id in a README under `src/` (D603).

The plan has two documents:

- The design is the single source for the requirements, terms, decisions (D1 to D618), architecture, and conventions. It has three parts:
  - `docs/design.md` is the overview: the requirements, the terms, the key decisions, the flow and components, the scope, and a map of the other parts.
  - The decision log `docs/decisions/` holds each decision, with 100 decisions in each file. A new decision goes into the last file. A decision that changes a key decision also changes its line in section 3.1 of the overview.
  - `docs/design/` holds one file for each of the sections 4.2 to 4.27, and one file each for sections 5 and 6.
- `docs/roadmap.md` is the single source for the order of the phases, and for the items, tests, and commits of each phase.

Read the current phase in the roadmap, and the design sections that it refers to, before you write code.

`docs/subscription-domain.md` describes the subscription domain of `MsgHatch.Subscriptions`: the three owner levels, the recipients, the merge rules, the resolution trace, the domain actions, and the numbered examples (for example `R7`, `M15`, or `T3`). A test of the subscription domain takes its rows from these examples, and names the example in each row.

`docs/stores.md` explains the formats, the publish tries, the claims, the tenant field, and the versioning of the file, SQLite, EF Core, and MongoDB stores, a storage for each tenant, and what a store for another storage must do. Read it before you change a store or add one.

`examples/ExampleApp` is the subscription example of section 1.1 of the design as a web app, with its use cases in the folders `Notices`, `PasswordResets`, `Recipients`, `Channels`, `Startup`, and `Traffic`. `tests/ExampleApp.Tests.Unit` tests it on SQLite files.

`docs/architecture.md` draws the stages of a message through the inbox and the outbox, and the live traffic of the example, as Mermaid flowcharts. Keep its diagrams in sync with a change of the flow.

## Projects

| Area | Projects in `src/` |
|---|---|
| Core | `MsgHatch`, `MsgHatch.SourceGeneration`, `MsgHatch.SourceGeneration.Http`, `MsgHatch.AspNetCore` |
| Templates | `MsgHatch.Templates`, `MsgHatch.Templates.Liquid`, `MsgHatch.Templates.AspNetCore` |
| Channels | `MsgHatch.Channels.Email`, `MsgHatch.Channels.Email.AmazonSes`, `MsgHatch.Channels.Email.Resend`, `MsgHatch.Channels.Email.Smtp`, `MsgHatch.Channels.SignalR`, `MsgHatch.Channels.Broker`, `MsgHatch.Channels.Broker.Wolverine`, `MsgHatch.Channels.Broker.AmazonSns` |
| Stores | `MsgHatch.Data.FileSystem`, `MsgHatch.Data.Sqlite`, `MsgHatch.Data.EFCore`, `MsgHatch.Data.EFCore.SqlServer`, `MsgHatch.Data.EFCore.PostgreSql`, `MsgHatch.Data.EFCore.MySql`, `MsgHatch.Data.MongoDb` |
| Caching | `MsgHatch.Caching.Hybrid`, `MsgHatch.Caching.FusionCache` |
| Subscriptions | `MsgHatch.Subscriptions`, `MsgHatch.Subscriptions.Data.FileSystem`, `MsgHatch.Subscriptions.Data.Sqlite`, `MsgHatch.Subscriptions.Data.EFCore`, `MsgHatch.Subscriptions.Data.EFCore.SqlServer`, `MsgHatch.Subscriptions.Data.EFCore.PostgreSql`, `MsgHatch.Subscriptions.Data.EFCore.MySql`, `MsgHatch.Subscriptions.Data.MongoDb`, `MsgHatch.Subscriptions.Caching.Hybrid`, `MsgHatch.Subscriptions.Caching.FusionCache`, `MsgHatch.Subscriptions.AspNetCore` |
| Dispatch signal | `MsgHatch.Dispatch.NamedPipes`, `MsgHatch.Dispatch.RabbitMq` |
| Inbound | `MsgHatch.Inbound.MassTransit` |
| API contracts | `MsgHatch.Api.Contracts`, `MsgHatch.Subscriptions.Api.Contracts`, `MsgHatch.Templates.Api.Contracts` |
| API clients | `MsgHatch.Api.Client`, `MsgHatch.Subscriptions.Api.Client`, `MsgHatch.Templates.Api.Client` |
| Admin UIs | `MsgHatch.AdminUI.Blazor`, `MsgHatch.Subscriptions.AdminUI.Blazor`, `MsgHatch.Templates.AdminUI.Blazor`, `MsgHatch.Templates.Liquid.AdminUI.Blazor` |

The release 1.0.0 has a detailed plan with no phase number, and waits for the approval of the owner. It gets the next free number when it starts (D398). Its plan had the number 57, so no phase has the number 57, and the texts of phases 58 and 59 call it phase 57. Phases 58 and 59 came before it: phase 58 changed no package, and phase 59 added the traffic monitoring, so the release 1.0.0 has it. Phase 60, the fixes of the pre-publish review, is done. Phase 61, the email address lists, is done. Phase 62, the partials of the Liquid engine, is done. Phase 63, the urgent fixes of the pre-publish review, is done. Phase 64, the API freeze, is done. Phase 65, the quality fixes of the pre-publish review, is done. Phases 61 to 65 come before the release (D356, D366, D371, D382), and the owner can add more phases before the publish. Phase 66, the tenant registry, is done. Phase 69, the context ids of the log events, is done, before phases 67 and 68. Phase 70, the SNS client with no retry of the AWS SDK, is done, before phases 67 and 68. Phase 67, the SMTP email client, is done (D398, D403 to D411, D440). Phase 68, AOT for the other packages, is done (D399 to D402, D442 to D445). Phase 73, the error types of the credentials for the SES, Resend, and SNS clients, is done, before the release (D440, D446 to D451). Phase 71, the inbound MassTransit adapter, is done, after phase 73 (D415 to D424). Phase 72, the health checks, is done, after phase 71 (D430 to D439, D441). Phase 74, the parent mode of the inbox span and the linked trace id in the logs, is done, after phase 72 (D452 to D456). Phase 75, the give-back of the claimed messages that did not start at a stop of the host, is done, after phase 74 (D457 to D460, D462). Phase 76, the stop of the host, is done, after phase 75 (D463 to D468). Phase 77, the notify after a stored change, is done, after phase 76 (D469, D470). Phase 78, the blockers of the library review, is done, after phase 77 (D472, D473). Phase 79, the security findings of the library review, is done, after phase 78 (D474 to D496). Phase 79b, the open points of the reviews of phase 79, is done, after phase 79 (D496 to D504). Phase 80, the delivery guarantee and the stored formats, is done, after phase 79b (D505 to D543). Phase 81, the API freeze part 2, is done, after phase 80 (D544 to D569). Phase 82, the quality fixes with no change of the public API, is done, after phase 81 (D570 to D588). Phase 83, the packages, the release path, the workflow tests, and the documents, is done, after phase 82 (D589 to D600). Phase 84, a known language with no underscore and no empty name, is done, after phase 83 (D576). Phase 85, the last changes of the stored formats and the READMEs before 1.0.0, is done, after phase 84 (D601 to D603). Phases 86 to 88, the email attachments, come before the release (D618), so the release 1.0.0 gets the number 89. The section "Later phases" of the roadmap lists the next items.

## Commands

From phase 1 on:

```bash
dotnet build MsgHatch.slnx
dotnet test MsgHatch.slnx
dotnet test tests/MsgHatch.Tests.Unit --filter "FullyQualifiedName~FailureOrUnitTests"
```

The coverage report of the unit tests (PowerShell 7). It builds `MsgHatch.slnx` one time, and then runs each test project with `--no-build`, so each project builds only one time. It writes `artifacts/coverage/index.html`, and fails when the line coverage of the production code is less than 90 %:

```bash
pwsh ./coverage.ps1
```

With the switch `-IncludeIntegration`, the script also runs each integration test project with a server set: its folder, or the folder of an integration test project that it references, has `appsettings.Local.json` (D70). It prints the names of these projects first, and merges their coverage into the same report and the same limit. Such a project runs as `dotnet test` runs it, so the SES and Resend projects send real emails. A missing key of a settings file starts a Testcontainers server. The job `build` of the workflow uses no switch. Run the switch only when the owner asks:

```bash
pwsh ./coverage.ps1 -IncludeIntegration
```

From phase 83 on, the switch `-IncludeContainerIntegration` runs each integration test project whose project file does not set `IntegrationNeedsAccount` to `true`: the 15 projects with a store, a broker, or Mailpit (D592). The SES, Resend, and SNS projects set it, so the switch never runs them, and a new integration project that needs an account sets it too. A project with a server set uses its server, and a project with no server set starts its container with Testcontainers, from the image of its fixture with its tag and its digest. Testcontainers pulls an image only when it is missing, and a pull is a download, so it needs the owner's yes. The option `-MinimumAssemblyLineCoverage`, 0 by default, fails the script when an assembly of the report has less line coverage, and names each such assembly with its figure (D593). The job `integration` of the workflow runs this command on `ubuntu-22.04` with `MsgHatchDependencies=Lowest` on each push of `main` and each tag `v*`, because MongoDB 8.3.7 of the fixture exits at its start on the kernel of the newer runners (D600):

```bash
pwsh ./coverage.ps1 -IncludeContainerIntegration -MinimumAssemblyLineCoverage 80
```

To run several integration test projects, build the solution one time, and then run each project one at a time with `--no-build`. Each shared project then builds only one time:

```bash
dotnet build MsgHatch.slnx
dotnet test tests/MsgHatch.Data.EFCore.Tests.Integration --no-build
```

From phase 41 on, the pack check (PowerShell 7). It packs the 46 packages in Release into `artifacts/packages`, and fails when a package has a wrong version, wrong metadata, missing content, or a dependency with no upper bound of its list `$requiredUpperBounds`, for example `MassTransit` below `9.0.0` (section 5.6 of the design, D589). From phase 83 on, it then restores and publishes the host `tests/PackageSmoke`, which is outside `MsgHatch.slnx`, against these packages, and fails when the restore or the publish fails, or when the publish output has no static web asset of `MsgHatch.AdminUI.Blazor` (D591). This restore takes the MsgHatch packages only from `artifacts/packages`, and each other package from nuget.org, or from the `RestoreSources` of the machine. The GitHub workflow `.github/workflows/build.yml` runs `coverage.ps1` and `pack.ps1 -VersionSuffix ci.<run number>` on `ubuntu-latest` on each push of a branch and each pull request, and publishes to nuget.org only on a tag `v` and the `VersionPrefix`, with an optional prerelease suffix, for example `v1.0.0-rc.1`. From phase 83 on, `release-tag.ps1` checks the tag and that `origin/main` holds its commit, and gives the suffix to `pack.ps1` (D596). Never push a tag `v*` unless the owner asks:

```bash
pwsh ./pack.ps1
```

From phase 83 on, the lowest versions of a release (D590). The environment variable `MsgHatchDependencies` has the values `Latest`, the default, and `Lowest`. `Lowest` gives each package of the item group of the lowest versions at the end of `Directory.Packages.props` the version of its `Update` line. So the build compiles, the tests run, and the pack writes the nuspecs with the lower bounds of a release. With `Lowest`, `pack.ps1` also fails when a dependency on a package that is not a MsgHatch package has no `Update` line, or another lower bound. The workflow sets `Lowest` for the job `build` of a tag `v*`. The next build or test with `Latest` restores again, but a command with `--no-restore` or `--no-build` uses the restore of the last run:

```bash
MsgHatchDependencies=Lowest pwsh ./coverage.ps1
MsgHatchDependencies=Lowest pwsh ./pack.ps1
```

From phase 68 on, the AOT check (PowerShell 7). It fails when a package of its list of 34 AOT packages has no `IsAotCompatible` `true`, when a package outside the list sets it, or when the references of `tests/AotProbe` differ from the list (D402). It then publishes `tests/AotProbe` trimmed and self-contained, and fails on each IL warning outside its list of allowed warnings (D444). The publish needs the runtime packs of the SDK for the runtime identifier of the machine, so a run on a machine with no such packs downloads them, and needs the owner's yes. The workflow runs the script after `pack.ps1`:

```bash
pwsh ./aot-check.ps1
```

From phase 4 on, the SES integration tests need an Amazon SES account. Put its settings into `tests/MsgHatch.Channels.Email.AmazonSes.Tests.Integration/appsettings.Local.json`, which git ignores. `appsettings.json` next to it describes each key. With no account, each test is skipped:

```bash
dotnet test tests/MsgHatch.Channels.Email.AmazonSes.Tests.Integration
```

The Resend integration tests need a Resend API key. Put it into `tests/MsgHatch.Channels.Email.Resend.Tests.Integration/appsettings.Local.json`, which git ignores. Each run sends 4 emails to the Resend test address `delivered@resend.dev`, one of them with labels after `+`. With no key, each test is skipped:

```bash
dotnet test tests/MsgHatch.Channels.Email.Resend.Tests.Integration
```

From phase 67 on, the SMTP integration tests send to Mailpit, and need no account and no secret. For the plain tests, put the SMTP port and the API address of a Mailpit with no TLS and no login, for example `1025` and `http://127.0.0.1:8025` of a local container, into `MailpitIntegration:SmtpPort` and `MailpitIntegration:ApiAddress` of `tests/MsgHatch.Channels.Email.Smtp.Tests.Integration/appsettings.Local.json`, which git ignores. With no settings, Testcontainers starts Mailpit from the image `axllent/mailpit:v1.34.1` with its digest (D592), and pulls the image only when it is missing. The tests of TLS, of the login, and of Chaos always start their own container (D410):

```bash
dotnet test tests/MsgHatch.Channels.Email.Smtp.Tests.Integration
```

From phase 6 on, the Wolverine integration tests need a RabbitMQ broker, for example a local container. Put its URI, for example `amqp://127.0.0.1:5672`, into `RabbitMqIntegration:Uri` of `tests/MsgHatch.Channels.Broker.Wolverine.Tests.Integration/appsettings.Local.json`, which git ignores. The tests declare only exclusive queues. From phase 83 on, with no URI, Testcontainers starts one RabbitMQ for the test project from the image `rabbitmq:4.3-management` with its digest (`tests/Shared/RabbitMqContainer.cs`, D592), and pulls the image only when it is missing:

```bash
dotnet test tests/MsgHatch.Channels.Broker.Wolverine.Tests.Integration
```

From phase 13 on, the benchmarks run in the Release configuration. Run one project at a time, because each run builds the project again. Section 4.11 of the design records the results:

```bash
dotnet run -c Release --project tests/MsgHatch.Tests.Performance
dotnet run -c Release --project tests/MsgHatch.Channels.Email.Tests.Performance
dotnet run -c Release --project tests/MsgHatch.Subscriptions.Tests.Performance
dotnet run -c Release --project tests/MsgHatch.Templates.Liquid.Tests.Performance
```

From phase 82 on, the allocation gate (PowerShell 7). It runs the 4 benchmark projects one at a time in Release with the short job of BenchmarkDotNet and its JSON export into `artifacts/allocation-gate`, and compares the allocated bytes of each benchmark with the limits of `tests/allocation-budget.json` (D583, D588). It fails when a run ends with an exit code that is not 0, when a row of the file has no result, when a figure is above its limit, or when a result has no row and no exclusion. So a new benchmark gets a row with its limit, or an exclusion with its reason. A run takes about 8 minutes. The workflow does not run it:

```bash
pwsh ./allocation-gate.ps1
```

From phase 59 on, a probe measures the bytes that the history of the traffic monitor keeps for an idle and for a busy tenant-second. BenchmarkDotNet counts allocated bytes and not kept bytes, so the probe runs apart from it:

```bash
dotnet run -c Release --project tests/MsgHatch.Tests.Performance -- --traffic-history
```

The example app needs no server, no cloud account, and no network. Its SQLite file `msghatch-example.db` is in the working folder of the app, and git ignores it. Its email templates are in the folder `Templates` of its build output (D221), so a write of the template endpoints never changes the files of the repository. A token for the user `"1"` comes from `dotnet user-jwts` (D158). The delivery endpoints need the roles `DeliveryAdmin` and `DeliveryContent` (D165), the registry endpoints need the role `RegistryAdmin` (D170), the template endpoints need the role `TemplateAdmin` (D225), and the administrator routes of the subscriptions need the role `SubscriptionAdmin`. The `/me` routes of the subscriptions need no role.

The admin UI example `examples/AdminUiExample` calls the subscription, template, registry, tenant, and delivery APIs of `ExampleApp` through the HTTP clients, so `ExampleApp` runs first (section 4.24). It reads its token from the option `AdminUiExample:ApiToken` in its user secrets, which git ignores. The token needs the roles `TemplateAdmin`, `RegistryAdmin`, `TenantRegistryAdmin`, `DeliveryAdmin`, `DeliveryContent`, and `SubscriptionAdmin`. A token with no role `SubscriptionAdmin` gives 403 on the subscription pages. A token with no role `RegistryAdmin` gives 403 on the pages Channels and Message types. A token with no role `TenantRegistryAdmin` gives 403 on the page Tenants. A token with no role `DeliveryAdmin` gives 403 on the pages Traffic, Outbox, and Inbox, and on the pending counts of the channel pages. A token with no role `DeliveryContent` gives 403 only on the content of a message page. Each admin page requires the policy `AdminUIPolicy.Name` (D358), and the example has no sign-in, so its policy admits each caller. Never write a token into a file of the repository. The host listens only on `http://localhost:5090`.

`examples/ExampleApp/README.md` has the steps that make the tokens and start both apps. `pwsh ./start-admin-ui.ps1` starts both apps in one terminal, and checks the roles of the token. The tests of both apps need no token and no setup:

```bash
dotnet test tests/ExampleApp.Tests.Unit
dotnet test tests/AdminUiExample.Tests.Unit
```

From phase 58 on, the launch profile `Traffic` starts `ExampleApp` with the traffic simulator, which sends a continuous mix of events to the tenants `north` and `south` (D340). From phase 59 on, the library counts the traffic: `ExampleApp` calls `UseTrafficMonitoring`, runs the monitor in `MsgHatchWorker`, and maps the traffic hub of `MsgHatch.AspNetCore` at `/hubs/traffic` (D349). The page Live traffic of `MsgHatch.AdminUI.Blazor` in `AdminUiExample` shows their traffic through the client of `UseTrafficApiClient` (D348). It reads the option `AdminUiExample:TrafficToken`, or else `ApiToken`, from the user secrets. A token with the role `DeliveryAdmin` also sets the simulated events of each second on the page Simulator of `AdminUiExample`. The roles `DeliveryAdmin`, `TenantAdmin` with the claim `tenant`, and `CompanyAdmin` with the claims `tenant` and `company` decide what a token may watch (D339). The monitor keeps the closed seconds of each tenant for `MsgHatch:Traffic:HistorySeconds`, and the page groups them into bars of its own interval. The seconds go only through the traffic hub, never through the inbox, the outbox, or a channel, and a closed second writes no log record (D343):

```bash
dotnet run --project examples/ExampleApp --launch-profile Traffic
```

From phase 46 on, the SignalR demo `examples/SignalRDemo` needs no setup, no token, and no network (D316). It listens only on `http://localhost:5091`. Its tests run the hub on a test server with SignalR clients:

```bash
dotnet run --project examples/SignalRDemo
dotnet test tests/SignalRDemo.Tests.Unit
```

From phase 18 on, the EF Core integration tests use the SQL Server of `SqlServerIntegration:ConnectionString` in `appsettings.Local.json` of each EF Core integration project, which git ignores, for example the local container dev-mssql. `appsettings.json` next to it describes the key. The tests drop and create only the databases whose names start with the name of their project, at the start and at the end of a run (D180). With no connection string, they need a container runtime, for example Docker: Testcontainers starts SQL Server from the image `mcr.microsoft.com/mssql/server:2025-CU7-ubuntu-24.04` with its digest (D592), and pulls the image only when it is missing. A machine with no image of the Ryuk container of Testcontainers sets `TESTCONTAINERS_RYUK_DISABLED=true` for its run (D177):

```bash
dotnet test tests/MsgHatch.Data.EFCore.Tests.Integration
dotnet test tests/MsgHatch.Subscriptions.Data.EFCore.Tests.Integration
```

From phase 48 on, the base EF Core stores also run on SQLite in the unit test projects, and the SQL Server packages, their migrations, and the example `examples/SchemaMigrator` have integration projects. These three projects have no appsettings files of their own: the files of `tests/MsgHatch.Data.EFCore.Tests.Integration` reach their output, so they use the same SQL Server. The migrations of a SQL Server package come from the EF Core tools, with the test project of the package as the startup project (`docs/stores.md` section 4.9). The tool `dotnet-ef` is a download, so it needs the owner's yes when it is missing:

```bash
dotnet test tests/MsgHatch.Data.EFCore.Tests.Unit
dotnet test tests/MsgHatch.Subscriptions.Data.EFCore.Tests.Unit
dotnet test tests/MsgHatch.Data.EFCore.SqlServer.Tests.Integration
dotnet test tests/MsgHatch.Subscriptions.Data.EFCore.SqlServer.Tests.Integration
dotnet test tests/SchemaMigrator.Tests.Integration
```

From phase 49 on, the EF Core integration projects also use the PostgreSQL of `PostgreSqlIntegration:ConnectionString` in `appsettings.Local.json` of `tests/MsgHatch.Data.EFCore.Tests.Integration` and of `tests/MsgHatch.Subscriptions.Data.EFCore.Tests.Integration`, for example the local container dev-postgres. The user needs the right to create databases, and the server needs the database `postgres`. PostgreSQL keeps at most 63 bytes of a database name, so the name of a test database starts with the name of the test project in lower case, with no `.Tests.Integration`, each `.` as `_`, and `__` (D180). The tests drop and create only these databases. Each test database has a pool of at most 10 connections, because PostgreSQL allows 100 connections by default. A pool closes a connection after 1 second with no use, so the connections of a test that ended do not stay open until the end of the run. With no connection string, Testcontainers starts PostgreSQL from the image `postgres:18.7` with its digest (D592), and pulls the image only when it is missing. The two base projects run the contracts on PostgreSQL with no dialect in their folder `PostgreSql`, and the PostgreSQL packages have their own projects. The migrations of a PostgreSQL package come from the EF Core tools, as the migrations of a SQL Server package do:

```bash
dotnet test tests/MsgHatch.Data.EFCore.PostgreSql.Tests.Integration
dotnet test tests/MsgHatch.Subscriptions.Data.EFCore.PostgreSql.Tests.Integration
```

From phase 50 on, the EF Core tables are in the schema of the options with no prefix `MsgHatch`, for example `msghatch.Outbox` and `msghatch.__StoreMigrations` (D321). The SQLite and MongoDB stores keep the prefix. The provider integration projects also run the contract bases with the option `JsonColumnType`: `jsonb` on PostgreSQL, and `json` on SQL Server, which needs SQL Server 2025 or Azure SQL (D323). Keep the name of a PostgreSQL test database short, for example `subs_jsonb`, because the prefix of the subscription project has 47 bytes. The design-time contexts of the EF Core tools set `JsonColumnType` to `json`, and the generator writes `JsonColumnType` in its place, as it does for the schema and the collation.

From phase 52 on, the EF Core integration projects also use the MySQL of `MySqlIntegration:ConnectionString` in `appsettings.Local.json` of `tests/MsgHatch.Data.EFCore.Tests.Integration` and of `tests/MsgHatch.Subscriptions.Data.EFCore.Tests.Integration`, for example the local container dev-mysql of `docker/mysql.compose.yml` with `Server=127.0.0.1;Port=3306;User ID=root;Password=...`. Use `127.0.0.1`, not `localhost`: the port listens only on IPv4, and Windows needs about 2 seconds to refuse `::1`. The user needs the right to create databases. On MySQL, the EF Core tables keep the prefix `MsgHatch` (D326). The provider locks the migrations with `GET_LOCK('__{database}_EFMigrationsLock')`, and MySQL allows at most 64 characters in a lock name. So the name of a MySQL test database has at most 45 characters: the prefix of the PostgreSQL rule with no `_data_efcore`, for example `msghatch_subscriptions_mysql__`, and then the name. The tests drop and create only these databases. Each test database has a pool of at most 10 connections, because MySQL allows 151 connections by default. A reset empties the tables with `TRUNCATE TABLE`, because two parallel inserts of a key that a `DELETE` removed deadlock in InnoDB. With no connection string, Testcontainers starts MySQL from the image `mysql:8.4` with its digest (D592), and pulls the image only when it is missing. The two base projects run the contracts on MySQL with no dialect in their folder `MySql`, and the MySQL packages have their own projects:

```bash
dotnet test tests/MsgHatch.Data.EFCore.MySql.Tests.Integration
dotnet test tests/MsgHatch.Subscriptions.Data.EFCore.MySql.Tests.Integration
```

From phase 19 on, the MongoDB integration tests use the MongoDB of `MongoDbIntegration:ConnectionString` in `appsettings.Local.json` of each MongoDB integration project, which git ignores, for example the local container dev-mongo with `mongodb://127.0.0.1:27017/?replicaSet=rs0`. `appsettings.json` next to it describes the key. The tests drop only the databases whose names start with the name of their project, at the start and at the end of a run (D183). MongoDB allows at most 63 characters in a database name, so the name of a test database adds at most 9 characters to the 54 of the subscription project. The server must be a replica set, because the tests of the MongoDB dispatch signal open a change stream. With no connection string, Testcontainers starts MongoDB from the image `mongo:8.3` with its digest (D592) as a replica set with one member:

```bash
dotnet test tests/MsgHatch.Data.MongoDb.Tests.Integration
dotnet test tests/MsgHatch.Subscriptions.Data.MongoDb.Tests.Integration
```

From phase 38 on, the SNS integration tests need a standard SNS topic and an SQS queue with a raw message delivery subscription to the topic. The owner creates them, because the tests create no AWS resource. Put the access key, the region, the topic ARN, and the queue URL into `tests/MsgHatch.Channels.Broker.AmazonSns.Tests.Integration/appsettings.Local.json`, which git ignores. `appsettings.json` next to it describes each key. The tests delete each message that they receive from the queue. With no settings, each test is skipped:

```bash
dotnet test tests/MsgHatch.Channels.Broker.AmazonSns.Tests.Integration
```

From phase 40 on, the RabbitMQ dispatch signal tests need a RabbitMQ broker, for example a local container. Put its URI, for example `amqp://127.0.0.1:5672`, into `RabbitMqIntegration:Uri` of `tests/MsgHatch.Dispatch.RabbitMq.Tests.Integration/appsettings.Local.json`, which git ignores. `appsettings.json` next to it describes the key. Each test uses its own auto-delete exchange, and the signals declare only exclusive queues. The tests of a lost connection need the scheme `amqp`, and are skipped with `amqps`. From phase 83 on, with no URI, Testcontainers starts one RabbitMQ for the test project, as for the Wolverine tests (D592):

```bash
dotnet test tests/MsgHatch.Dispatch.RabbitMq.Tests.Integration
```

From phase 71 on, the tests of the inbound MassTransit adapter need a RabbitMQ broker, for example a local container. Put its URI into `RabbitMqIntegration:Uri` of `tests/MsgHatch.Inbound.MassTransit.Tests.Integration/appsettings.Local.json`, which git ignores. `appsettings.json` next to it describes the key. The name of each queue and exchange of a test starts with the name of the project and a run id, and each test deletes them at its end, also the error queue of MassTransit (D424). From phase 83 on, with no URI, Testcontainers starts one RabbitMQ for the test project, as for the Wolverine tests (D592):

```bash
dotnet test tests/MsgHatch.Inbound.MassTransit.Tests.Integration
```

From phase 54 on, the tests that need no server are in unit test projects, also for the EF Core provider packages, the MongoDB packages, and the schema migrator (D330). They need no setup:

```bash
dotnet test tests/MsgHatch.Data.EFCore.SqlServer.Tests.Unit
dotnet test tests/MsgHatch.Data.MongoDb.Tests.Unit
dotnet test tests/SchemaMigrator.Tests.Unit
```

From phase 55 on, the integration projects of the 3 EF Core store providers also create the test database `host`: the migrations of the package create the MsgHatch tables, and `TestHostContext` of `tests/Shared/EntityFrameworkHostContext.cs` creates its table `Orders`. Its tests run the inbox in the transaction of the host (D331), on the same servers and with no new setting.

From phase 56 on, `tests/MsgHatch.Data.EFCore.PostgreSql.Tests.Integration` also tests the PostgreSQL dispatch signal (D334) on the same server, with no new setting. Each test of the signal creates its own empty database, because PostgreSQL gives a notification to each listener of the same database. The unit tests of the signal use a TCP listener in the test process, from `tests/Shared/TestListeners.cs`, as the unit tests of the RabbitMQ signal do. The test of the default keepalive counts the bytes of the listening connection through `tests/Shared/TcpForwarder.cs`, and waits 30 seconds, so it has the trait `Slow` (D336).

## Rules for each phase

- Build only what the current phase lists. Try not to add code that a later phase removes or renames. This is a suggestion, not a rule.
- Make one commit for each concern, with the code and its tests. Commit and push only when the owner asks. At the end of a phase, push `main` and add the annotated tag `phase-N`.
- From phase 41 on, each library project has the SemVer `VersionPrefix` of `Directory.Build.props`. A phase that changes a library project under `src/` raises it one time:
  - The patch for fixes only.
  - The minor for a new feature.
  - The major for a breaking change of the public API. Before 1.0.0, a breaking change raises the minor.
  - A change of only tests, examples, docs, or READMEs raises nothing.
- From phase 42 on, each library project has its own `README.md`. Keep it in sync with the code in the same commit as the code:
  - Change the setup, the options table, and the examples when the code changes them.
  - A README has no version history and no release notes (D471). The roadmap records the changes of a phase. `CHANGELOG.md` at the root of the repository starts at the first published version. `docs/history-0.x.md` is the archive of the entries of the 0.x versions, and no phase changes it.
  - A package README has this order (D595): the title and the purpose, `## Install`, `## Quick start`, the sections of its topics, `## Options` or one sentence that the package has no options, and `## Links` to the root README, the design, and the related packages, with absolute GitHub URLs.
  - No README under `src/` has a decision id or a review id, for example `D595` or `I-10`. State the rule in its own words, or link to the design.
  - The README tests fail when a code block or the options table differs from the code, and `ReadmeStructureUnitTests` fails for a decision id, for a review id, for a section `Version history`, and for a package README with no `Install`, `Quick start`, and `Links` in this order.
  - Each options table has a JSON example of its section right after it, with a snippet marker, and its file is in the folder `Readme` of a test project of the package. A README test binds the file through the setup method of the package.
- A phase that adds a library project adds its `README.md`, its `Description`, its `PackageTags`, and its README tests.
- Each document under `docs/` has a clear heading structure:
  - One level-1 heading, the title of the document.
  - Each topic gets its own heading, one level below its parent, with no skipped level.
  - A lead-in paragraph that names a topic, for example "Email (`MsgHatch.Channels.Email`):", is a heading with no colon.
- The overview `docs/design.md` and the files of `docs/design/` describe the library as it is. They name no phase and no history of a change. The roadmap records the phases, and the decision log records the decisions with their time.
- From phase 47 on, each package of `Directory.Packages.props` has the version `{major}.*`, for example `10.*`, or `0.{minor}.*` for the major 0 (D317). So each restore takes the latest stable version of the major. A package keeps an exact version or an upper bound only with the reason in the label of its item group, for example the Roslyn packages of the source generator, or `MassTransit` with `[8.*, 9.0.0)` (D589). An upper bound also goes into the list `$requiredUpperBounds` of `pack.ps1` with its reason.
- From phase 83 on, a new package of `Directory.Packages.props` that a project under `src/` or a test project references gets its `Update` line in the item group of the lowest versions in the same commit (D590): the lower bound of a runtime package, the exact version of a compile-time package, or the lowest version of the 10 line of a test-only package of the .NET 10 platform. A bound with an advisory of the NuGet audit rises to the first version with no advisory.
- Each public member is in `PublicAPI.Unshipped.txt` or `PublicAPI.Shipped.txt` of its project. A change of a public member changes the file in the same commit. A line of `PublicAPI.Shipped.txt` changes only in a new major version.
- Expected failures are `FailureOr<T>` or `Failure?` values. Do not add custom exception types.
- Write each error text, exception text, and options or setup failure as the rule or the cause, with its data (D397): "BaseAddress must be an absolute URI.", "maxCount must be 1 or more. It is 0.", or "The outbox has no outgoing message with the id {id}.". Give the limit and the actual length or count, and the fix when one fix is clear. Never put an address, a payload value, rendered text, a secret, a token, or a connection string into a text.
- Write each log method as a source-generated `[LoggerMessage]` extension method of `ILogger`, and call it as `logger.EventName(...)`.
- A new cache uses the pattern of the subscription cache and the tenant cache (D39, D412, the section "Caching" of `README.md`):
  - A caching wrapper of the store interface, inside its logging wrapper: logging, caching, store (section 4.15).
  - A backend contract in the core package, and the backends on HybridCache and FusionCache in their own packages, so the core package has no cache dependency. An in-process default backend only when the feature needs a cache with no package.
  - Reads go through the cache, and a miss reads the store and sets the entry. Writes go to the store, and then remove the entries that they change, also after an error and an exception.
  - A generation of each change, so a read that started before a change removes the entry that it set.
  - An error of the backend never fails a call: the wrapper reads the store, and logs a warning with the operation.
  - Options with `Expiration` and `KeyPrefix`, and a key that ends with the version of its stored format. A distributed level stores the UTF-8 JSON of a source-generated context, so the host needs no serializer.
  - A public invalidation service for a change outside the library, for example `ITenantCache.InvalidateAsync`.
  - The use cases of the backend in a contract base `{Interface}TestsBase<T>`, and a subclass for each backend.
- Turn a sequence into an array or a list with a collection expression, for example `[.. items]`, not with a LINQ `ToArray()` or `ToList()`. `.editorconfig` sets IDE0305 to error.
- Read the time only through `TimeProvider`. The analyzer rule `RS0030` blocks the direct clock APIs.
- Read each setting only through a typed options class with data validation attributes and a source-generated validator. The analyzer rule `RS0030` blocks the `IConfiguration` indexer.
- Only `AddMsgHatch` sets the root of the configuration sections, with `configSectionPath` (D328). Each other options class has a `const string SectionKey` under the root, and its setup method binds `builder.SectionPathOf(...)` with its own `BindConfiguration` call, with no path parameter (D329).
- A logging wrapper never logs a channel address, a payload value, rendered text, or a domain event. A span attribute or a metric tag never holds them either, and the metrics have no tenant tag. The one exception: a log event of an error of the 9 store wrappers has the exception of the error, and the exception of a store error can hold a stored value (D497).
- A log event holds the meaningless ids of the logged fact where the code has them, for example the tenant id, the user id, and the company id (D37). Such an id holds no personal data of its own, and an investigation needs it. A metric tag holds no id.
- Each dispatch store implements each role of its side (D551): `IInboxDispatchStore`, `IInboxHousekeepingStore`, and `IStoreHealthCheck`, or `IOutboxDispatchStore`, `IOutboxHousekeepingStore`, `IChannelStateStore`, and `IStoreHealthCheck`. Each consumer takes the role that it uses. A new role of 1.x is a new interface (D552). Each dispatch store implements `CheckHealthAsync` with a read of its storage that changes no message (D441). A result of a health check holds only names, states, error names, times, counts, and ages: no tenant id, no message id, no note of a pause, and no text of an exception (D433). A test of no provider check asserts right after the run, so it shows a break only when the background call comes first (section 4.27 of the design).
- `UserId`, `CompanyId`, and `TenantId` hold strings. Map a consumer id with `From<T>`, and check a string from outside with `Create`.
- A user id and a company id are unique only inside one tenant. A tenant service is a keyed DI service with a `TenantKey` key, and its methods have no tenant parameter. The data keeps the tenant: the message context, the received message, and each outgoing message. Each cache key and SignalR name carries the tenant.
- A test message carries `MessageFlags.Test` from the inbox to each outgoing message and each log record. Its default test delivery is `Suppress`.
- Each implementation package has one `Use<Technology>` setup method for each layout. One call registers all parts of the package. It calls the generic domain `Use` methods, so that the wrappers and the validation are the same for each package.
- The library stores, transports, template stores, and registries are thread-safe singletons. Only a received message gets a DI scope.
- The core packages never reference `MsgHatch.Subscriptions`. The core knows only the router contract `IMessageRouter<TEvent>` and the composer contract `IEnvelopeComposer<TEvent, TEnvelope>`.
- The 34 AOT packages set `IsAotCompatible` (D237, D399, section 5.2 of the design): the packages of the API boundary (`MsgHatch`, `MsgHatch.Subscriptions`, `MsgHatch.Templates`, the contracts packages, the client packages, the two management `.AspNetCore` packages, and the admin UI packages), `MsgHatch.AspNetCore`, the channel packages, the file and SQLite store packages, the dispatch signal packages, and the 4 cache packages. Each warning of the trim and AOT analyzers is an error. Use no `MakeGenericType`, `Activator.CreateInstance`, assembly scan, or dynamic proxy in them, and give each type parameter that reaches `ActivatorUtilities` the attribute `DynamicallyAccessedMembers(PublicConstructors)`. A new package that its dependencies allow sets the flag, and goes into the list of `aot-check.ps1` and the references and trimmer roots of `tests/AotProbe` in the same commit.
- The 8 EF Core packages, the 2 MongoDB packages, `MsgHatch.Templates.Liquid`, and `MsgHatch.Inbound.MassTransit` set no `IsAotCompatible`, because a dependency blocks them (D400, D423). Each public method of their setup classes gets `[RequiresUnreferencedCode]` and `[RequiresDynamicCode]` with a text of `NotTrimSafe` (`src/Shared/NotTrimSafe.cs`), and the unit test `AotAttributesUnitTests` of each package checks both attributes.
- An admin page resolves only the query and command interfaces of `TenantKey.None` (D235, D249). The one exception is `MessageTypeListPage`, which also resolves the registered `IMessageTypeColumn` services, and a column resolves only the query interfaces of `TenantKey.None` (D275). An admin page sets no render mode, and uses the CSS classes of Bootstrap 5 (D239). A list page uses `AdminListPage`, an edit page or a view page uses `AdminEditPage`, a dialog uses `AdminDialog`, and the buttons of a page or a dialog go into `AdminActions`: Cancel or Back on the left, and the main action on the right (D259 to D261, D264). A page uses only the color variables of Bootstrap, so the host selects the dark mode (D266). The setup method of an admin UI package keeps its pages in a trimmed host with `DynamicDependency` (D250). A template editor derives from `TemplateEditorBase`, and a package registers it with `AddTemplateEditor<TEditor>(engine)` (D240).
- The management APIs have a query interface and a command interface each (D231). An implementation runs the stateless rules first, `SubscriptionDraftRules`, `RoutingVerificationRules`, `TemplateLookupRules`, or `DeliveryRules` (D234, D248, D292). The HTTP bodies and their mappings are in the contracts packages, and the route paths and `ErrorProblems` are internal sources in `src/Shared` (D228, D233). A client package declares its routes in an internal interface with `[HttpApi]`, and the generator writes its HTTP calls (D236). Its adapters run the same rules first, so a client gives the error of a rule with no HTTP call.

## Testing

Load the skill `writing-tests` (the test guide `.claude/skills/writing-tests/SKILL.md`) before you write, move, or review a test, also in a subagent. An agent with no skill tool reads the file in full. Section 5.5 of the design lists the test projects. The short form:

- Level (D330): a unit test tests one method or one decision branch, and doubles each collaborator with behavior. It runs on a basic build agent in the cloud with no service, so the local file system and local networking are allowed. SQLite tests are unit tests, because SQLite runs in process on a file in a temporary folder (D71). A test whose result depends on the response and behavior of one given service, for example a database server, a broker, or an API, is an integration test. A test that tries to open a connection to a service is an integration test, also with an address that is not valid on purpose. A test of an error case or of an input validation that can use a doubled connection is a unit test.
- Framework: xUnit v3 (`xunit.v3`). A test project is an executable.
- Assertions: the `Assert` class of xUnit. Assert a stable identifier for a failure, for example a `FailureType` code, never the text of a message.
- Test doubles: NSubstitute. The clock is `FakeTimeProvider`, which starts at `2030-01-01T00:00:00Z`. The logger is `FakeLogger`.
- Test data: factory methods with valid defaults in each test project. When a test needs realistic data, use Bogus with a fixed seed, only in the test project that needs it.
- Projects: `tests/{Project}.Tests.Unit`, `tests/{Project}.Tests.Integration`, or `tests/{Project}.Tests.Performance`, one for each production project and each level. A new test project goes into `MsgHatch.slnx` in the same commit.
- Classes: `{Sut}UnitTests`, `{Sut}IntegTests`, or `{Sut}PerfTests`. Methods: `Method_Condition_ExpectedResult`.
- Run: `dotnet test MsgHatch.slnx`, or `dotnet test` with one test project. A run that reports 0 tests is a failure.
- A test that waits on purpose for more than 20 seconds of real time gets `[Trait("Category", "Slow")]` (D336). `dotnet test --filter "Category!=Slow"` leaves it out.
- Coverage: `pwsh ./coverage.ps1` keeps the unit test line coverage of the production code at 90 % or more, with no generated code and no EF Core migrations of the tools (D70). With `-IncludeIntegration`, the report also has the integration projects with a server set. With `-IncludeContainerIntegration`, it also has each integration project with no `IntegrationNeedsAccount`, and `-MinimumAssemblyLineCoverage` sets a floor for each assembly (D592, D593). Read an uncovered line as a behavior with no test, not as a number to raise.
- The use-case tests of each domain interface are in an abstract base class `{Interface}TestsBase<T>`. An implementation gets them with one subclass that only builds it.
- The README check reads the regions and the `Readme` files of the unit and the integration test project of a package together, and runs in the unit test project.
- Tests use only the public API and the DI setup methods. Do not add `InternalsVisibleTo`.
- Each new test fails first.

## Lessons

These lessons of phases 59 and 60 apply to each test, each break run, and each commit:

- Run the tests in their own step, and read the counts of passed and failed tests and the exit code before a commit. A pipe gives the exit code of its last command, so a commit after `dotnet test ... | grep ...` can commit a failed test.
- After a break run, restore each file with a copy that gives it a new time, for example `cp` of bash or a `touch` after the copy, and compare it with the backup. PowerShell `Copy-Item` keeps the old time, so an incremental build skips the file and keeps the broken code.
- Probe a behavior of a runtime, a framework, or a library with a small test or program before a design or a test depends on it, and record the result as a checked fact. A Debug build makes the state machine of an async method a class, so an allocation test of an async method compares a call that counts with a call that counts nothing, and a Release benchmark measures the whole call.
- A test that reads a stream or waits for an asynchronous event links the token of the test runner with the time limit `TestHost.HangGuard`, so a break fails the test and does not hang the run.
- A bUnit test waits for each render after an event or a background update with `WaitForAssertion`, also after a synchronous `Change`, because under the load of the whole test project the render can come after the next line.
- A break run changes the behavior that the test covers. `WebApplication` adds the authorization middleware by itself when the authorization services exist, so a break run that removes `UseAuthorization` changes nothing, and a policy that refuses each caller is the break.
- A test of a second cache level uses `tests/Shared/SharedDistributedCache.cs`, because HybridCache uses no `MemoryDistributedCache` as its second level, and a test with it passes with the defect.
- A script that edits a document reads and writes bytes. Python reads text with universal newlines, so it turns a single carriage return in `docs/design/5-repository-and-conventions.md` into a line break.
