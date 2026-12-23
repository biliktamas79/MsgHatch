# MsgHatch
![MsgHatch icon](assets/icon.png)

A .NET library for message routing, message templates, and delivery through an inbox and an outbox. It turns domain events into emails, SignalR messages, and broker messages.

MsgHatch delivers each message by email, as a real-time UI update with SignalR, or through a message broker: RabbitMQ, Amazon SQS, or Kafka with Wolverine, or Amazon SNS directly. A router decides who gets each message on which channel. The optional package `MsgHatch.Subscriptions` is a router with managed subscriptions. The inbox and the outbox keep the events and the messages in a store. A dispatch loop sends each message, tries a failed send again, and records each try. With a durable store, a restart loses no message. Many tenants can use one system: each message keeps its tenant, and each tenant can have its own storage.

MsgHatch targets .NET 10. Its license is the Apache License 2.0.

**Status:** version 1.0.0. The packages are on [nuget.org](https://www.nuget.org/packages/MsgHatch). The [roadmap](docs/roadmap.md) has the plan and the history of each phase.

The [design](docs/design.md) holds the requirements, the decisions, and the architecture. The [store guide](docs/stores.md) explains the stores.

## Quick start

Install the core package from nuget.org:

```shell
dotnet add package MsgHatch
```

Register a message type with a router and a channel, and add a worker that runs the dispatch loops:

[//]: # (snippet: first-message)
```csharp
services.AddMsgHatch()
    .UseInMemoryStores()
    .AddMessage("OrderPlaced", 1, AppJsonContext.Default.OrderPlaced, static m => m
        .WithRouter<OrderPlacedRouter>()
        .AsChannel<OrderNotice, OrderNoticeComposer>(new ChannelId("Notices"), "OrderNotice", 1, AppJsonContext.Default.OrderNotice));
services.AddHostedService<MsgHatchWorker>();
```

[//]: # (snippet: worker)
```csharp
public sealed class MsgHatchWorker(IInboxProcessor inbox, IOutboxDispatcher outbox) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken) =>
        await Task.WhenAll(inbox.RunAsync(stoppingToken).AsTask(), outbox.RunAsync(stoppingToken).AsTask());
}
```

The host also registers the channel `Notices` with `AddChannelType`, and the `ITransport` of the channel with `UseTransport`. With no transport, the startup validation stops the host. A channel package does these steps in its setup method, and gives a short form of `AsChannel`, for example `AsEmail(name)` of `MsgHatch.Channels.Email`.

Then `AcceptAsync` of `INotificationService` stores an event, and the loops of the worker send one message for each route of the event. The [quick start of `MsgHatch`](src/MsgHatch/README.md#quick-start) has the same code, which a unit test runs, and explains each part. The section Packages lists the channels and the durable stores.

## Message flow
The [architecture overview](docs/architecture.md) draws these stages and the flow through the inbox and the outbox.

1. **Trigger.** A domain event arrives. Its type is the message type. An event from a source that is not a resilient broker goes into the inbox first.
2. **Route.** A router gives the routes of the event: one route for each target and channel, with the settings, the language, and the address. A consumer can write a simple router, or use the router of `MsgHatch.Subscriptions`. That router resolves subscriptions on three levels: for each channel, a user subscription overrides the company default, and the company default overrides the global default. A mandatory subscription, or a subscription for the company or for named users, is fixed: no lower level overrides it. For a company scope, a UI notification goes one time to the SignalR group of the company. Each route records where each decision came from.
3. **Select templates.** The email composer selects an email template for each message type, language, and scope.
4. **Load data.** A payload loader loads the data that the messages need. It is registered one time for each payload type of a message type, apart from the channels, and the composer of each channel of that payload type calls it.
5. **Generate.** The composer generates each message.
6. **Store.** Each complete message goes into the outbox. The event consumer, which routes and composes, does not send.
7. **Publish.** One publisher for each channel sends the messages of its channel, retries a failed send, and records each try. The event consumer and the publishers run in one process with no poll of the outbox, or each publisher runs in its own process and can stop and deploy without the others.

## Caching

MsgHatch caches the data that each request or each event reads, and that changes rarely: the subscriptions of `MsgHatch.Subscriptions`, and the stored tenants of `MsgHatch`. Each cache uses one pattern:

- A caching wrapper sits between the logging wrapper and the store. A read goes through the cache, and a miss reads the store and sets the entry.
- A write goes to the store, and then removes the cached entries that the write changes. A read that started before a change removes the entry that it set, so the cache keeps no entry from before the change.
- The cache talks to a backend contract of the core package. A backend package implements the contract on HybridCache or on FusionCache, so the core package has no cache dependency.
- The host adds a distributed level such as Redis to HybridCache or FusionCache, and a backplane to FusionCache. Then a change in one process reaches the cache of each process. An expiration stays as the safety net.
- An error of the cache never fails a call. The wrapper reads the store, and logs the error.

```mermaid
flowchart LR
    hot["Hot path<br/>each request or event"] --> logging["Logging wrapper"]
    admin["Management API<br/>reads and writes"] --> logging
    logging --> caching["Caching wrapper"]
    caching -- "miss, write" --> store["Store"]
    caching -- "get, set, remove" --> backend["Cache backend contract"]
    backend --> impl["In-process default,<br/>HybridCache, FusionCache"]
    impl -. "set by the host" .-> redis["Redis<br/>distributed level, backplane"]
```

## Core requirements
- A simple routing contract: the event goes in, and the recipients and channels come out. The composer of each channel builds its messages.
- Flexible message templating, with exchangeable template engines.
- A template repository that does not depend on one storage technology.
- Zero or minimal memory allocation, and high performance.
- Type safety: typed domain events, template payloads, and channel envelopes.
- Resilient delivery with an inbox, an outbox, retries for each message type, a down state of a channel for all its publishers during a provider outage, and a full history of each publish try.
- An API for a UI of the traffic and the history: message lists with filters, publish tries, traffic counts, and channel states. It retries and cancels stuck messages, and pauses and resumes channels.
- One event consumer and one publisher for each channel: in one process, or in separate processes that poll the outbox. On one machine, a named pipe signal also wakes the publishers of the other processes.
- Storage of your choice: in memory, JSON files, SQLite, each relational database through EF Core with packages for SQL Server, PostgreSQL, and MySQL and their schema migrations, or MongoDB, with versioned contracts. The core works with no database.
- Several tenants in one system, with ids that are unique inside each tenant, and optionally one storage for each tenant. A service of a tenant is a keyed DI service, so the code of one tenant and of many tenants looks the same.
- The optional package `MsgHatch.Subscriptions`: subscriptions on three levels (default, company, and user), with a management API, optional HTTP endpoints, and an optional subscription cache. The [subscription domain](docs/subscription-domain.md) describes the model.
- User ids, company ids, and tenant ids as strings, so that each application keeps its own id type.
- Channels and message types from the code, with optional stored settings for an administrator: names, descriptions, and enabled flags.
- Test messages that stay separate from real data, previews that store and send nothing, and a full routing verification with previews.
- A purge of finished messages after a retention that the host selects.
- Errors as values (`FailureOr<T>`), async APIs with cancellation, and `TimeProvider` for all times.
- Traces and metrics for OpenTelemetry through the .NET APIs, with no extra package. A send in a publisher process links to the trace of its event. An opt-in parent mode puts the inbox stage of an event into the trace of the request, and the logs of the inbox stage and of each send get the trace id of the stage before them as `LinkedTraceId`.

## Packages
Each package has a README with its setup, its options, and its examples.

| Role | Package | Content |
|---|---|---|
| Core | [`MsgHatch`](src/MsgHatch/README.md) | The routing contract, the pipeline, the inbox, the outbox, the dispatch loops, the dispatch composites for a storage for each tenant, the state rows of the channels, and the delivery queries and commands with their rules |
| | [`MsgHatch.AspNetCore`](src/MsgHatch.AspNetCore/README.md) | HTTP endpoints for delivery management and registry administration |
| Templates | [`MsgHatch.Templates`](src/MsgHatch.Templates/README.md) | The template library, which knows no channel: the template engine contract, the template stores, the placeholder engine, the template queries and commands, and the preview with sample payloads |
| | [`MsgHatch.Templates.Liquid`](src/MsgHatch.Templates.Liquid/README.md) | The Liquid template engine, for templates that a host adds at run time |
| | [`MsgHatch.Templates.AspNetCore`](src/MsgHatch.Templates.AspNetCore/README.md) | HTTP endpoints for template administration |
| Channels | [`MsgHatch.Channels.Email`](src/MsgHatch.Channels.Email/README.md) | The email channel, as a thin layer on `MsgHatch.Templates` |
| | [`MsgHatch.Channels.Email.AmazonSes`](src/MsgHatch.Channels.Email.AmazonSes/README.md) | The Amazon SES email client |
| | [`MsgHatch.Channels.Email.Resend`](src/MsgHatch.Channels.Email.Resend/README.md) | The Resend email client |
| | [`MsgHatch.Channels.Email.Smtp`](src/MsgHatch.Channels.Email.Smtp/README.md) | The SMTP email client on MailKit, with TLS, a login with a password or an OAuth2 access token, and a pool of connections |
| | [`MsgHatch.Channels.SignalR`](src/MsgHatch.Channels.SignalR/README.md) | Real-time UI updates |
| | [`MsgHatch.Channels.Broker`](src/MsgHatch.Channels.Broker/README.md) | The broker channel and the broker client contract |
| | [`MsgHatch.Channels.Broker.Wolverine`](src/MsgHatch.Channels.Broker.Wolverine/README.md) | Message brokers through Wolverine |
| | [`MsgHatch.Channels.Broker.AmazonSns`](src/MsgHatch.Channels.Broker.AmazonSns/README.md) | Amazon SNS topics with the AWS SDK, the first direct broker client |
| Stores | [`MsgHatch.Data.FileSystem`](src/MsgHatch.Data.FileSystem/README.md) | The JSON file stores for the inbox and the outbox |
| | [`MsgHatch.Data.Sqlite`](src/MsgHatch.Data.Sqlite/README.md) | The SQLite stores for the inbox and the outbox, on one file or on one file for each tenant |
| | [`MsgHatch.Data.EFCore`](src/MsgHatch.Data.EFCore/README.md) | The EF Core stores on each relational provider, the dialect contract of a provider package, and the migration step, and the inbox in the transaction of the host |
| | [`MsgHatch.Data.EFCore.SqlServer`](src/MsgHatch.Data.EFCore.SqlServer/README.md) | The SQL Server package of the EF Core stores: the claim with `READPAST`, the binary collation, the schema migrations, and a setup with one call, also with the inbox in the transaction of the host |
| | [`MsgHatch.Data.EFCore.PostgreSql`](src/MsgHatch.Data.EFCore.PostgreSql/README.md) | The PostgreSQL package of the EF Core stores: the claim with `SKIP LOCKED`, the collation `C`, the schema migrations, and a setup with one call, also with the inbox in the transaction of the host, and a dispatch signal through `LISTEN` and `NOTIFY` |
| | [`MsgHatch.Data.EFCore.MySql`](src/MsgHatch.Data.EFCore.MySql/README.md) | The MySQL package of the EF Core stores: the collation `utf8mb4_bin`, the tables with the prefix `MsgHatch`, the schema migrations, and a setup with one call, also with the inbox in the transaction of the host |
| | [`MsgHatch.Data.MongoDb`](src/MsgHatch.Data.MongoDb/README.md) | The MongoDB stores, and the change stream dispatch signal between the hosts of one database |
| Caching | [`MsgHatch.Caching.Hybrid`](src/MsgHatch.Caching.Hybrid/README.md) | The HybridCache backend of the tenant cache |
| | [`MsgHatch.Caching.FusionCache`](src/MsgHatch.Caching.FusionCache/README.md) | The FusionCache backend of the tenant cache |
| Subscriptions | [`MsgHatch.Subscriptions`](src/MsgHatch.Subscriptions/README.md) | The router with subscriptions on three levels, and its management API |
| | [`MsgHatch.Subscriptions.Data.FileSystem`](src/MsgHatch.Subscriptions.Data.FileSystem/README.md) | The JSON file subscription store |
| | [`MsgHatch.Subscriptions.Data.Sqlite`](src/MsgHatch.Subscriptions.Data.Sqlite/README.md) | The SQLite subscription store, on one file or on one file for each tenant |
| | [`MsgHatch.Subscriptions.Data.EFCore`](src/MsgHatch.Subscriptions.Data.EFCore/README.md) | The EF Core subscription store on each relational provider |
| | [`MsgHatch.Subscriptions.Data.EFCore.SqlServer`](src/MsgHatch.Subscriptions.Data.EFCore.SqlServer/README.md) | The SQL Server package of the EF Core subscription store: the binary collation, the schema migrations, and a setup with one call |
| | [`MsgHatch.Subscriptions.Data.EFCore.PostgreSql`](src/MsgHatch.Subscriptions.Data.EFCore.PostgreSql/README.md) | The PostgreSQL package of the EF Core subscription store: the collation `C`, the schema migrations, and a setup with one call |
| | [`MsgHatch.Subscriptions.Data.EFCore.MySql`](src/MsgHatch.Subscriptions.Data.EFCore.MySql/README.md) | The MySQL package of the EF Core subscription store: the collation `utf8mb4_bin`, the schema migrations, and a setup with one call |
| | [`MsgHatch.Subscriptions.Data.MongoDb`](src/MsgHatch.Subscriptions.Data.MongoDb/README.md) | The MongoDB subscription store |
| | [`MsgHatch.Subscriptions.Caching.Hybrid`](src/MsgHatch.Subscriptions.Caching.Hybrid/README.md) | The HybridCache backend of the subscription cache |
| | [`MsgHatch.Subscriptions.Caching.FusionCache`](src/MsgHatch.Subscriptions.Caching.FusionCache/README.md) | The FusionCache backend of the subscription cache |
| | [`MsgHatch.Subscriptions.AspNetCore`](src/MsgHatch.Subscriptions.AspNetCore/README.md) | HTTP endpoints for subscription management |
| Dispatch signal | [`MsgHatch.Dispatch.NamedPipes`](src/MsgHatch.Dispatch.NamedPipes/README.md) | The dispatch signal between the processes of one OS user on one machine, with named pipes |
| | [`MsgHatch.Dispatch.RabbitMq`](src/MsgHatch.Dispatch.RabbitMq/README.md) | The dispatch signal between the hosts of one system on different machines, through a fanout exchange of RabbitMQ |
| Inbound | [`MsgHatch.Inbound.MassTransit`](src/MsgHatch.Inbound.MassTransit/README.md) | The inbound MassTransit adapter: it gives the events of a MassTransit bus to MsgHatch, with no consumer for each message type |
| API contracts | [`MsgHatch.Api.Contracts`](src/MsgHatch.Api.Contracts/README.md) | The error metadata of the HTTP APIs: the wire form of an error type, and the bodies of the registry API and of the delivery API |
| | [`MsgHatch.Subscriptions.Api.Contracts`](src/MsgHatch.Subscriptions.Api.Contracts/README.md) | The bodies of the subscription HTTP API, with their mappings in both directions |
| | [`MsgHatch.Templates.Api.Contracts`](src/MsgHatch.Templates.Api.Contracts/README.md) | The bodies of the template HTTP API, with their mappings in both directions |
| API clients | [`MsgHatch.Api.Client`](src/MsgHatch.Api.Client/README.md) | The HTTP clients of the registry API and of the delivery API, behind `IRegistryQueries`, `IRegistryCommands`, `IDeliveryQueries`, and `IDeliveryCommands` |
| | [`MsgHatch.Subscriptions.Api.Client`](src/MsgHatch.Subscriptions.Api.Client/README.md) | The HTTP client of the subscription management API, behind `ISubscriptionQueries`, `ISubscriptionCommands`, and `IRoutingVerifier` |
| | [`MsgHatch.Templates.Api.Client`](src/MsgHatch.Templates.Api.Client/README.md) | The HTTP client of the template management API, behind `ITemplateQueries` and `ITemplateCommands` |
| Admin UIs | [`MsgHatch.AdminUI.Blazor`](src/MsgHatch.AdminUI.Blazor/README.md) | The shared parts of the admin UIs: the list page layout, the pager, the dialog, the bottom bar of the buttons, the delete question with details, and the text of each error. The pages of the channels, with their state, history, and check, and of the message types, with the columns of other packages. The edit pages of the stored settings of a channel and of a message type, and the pause and the resume of a channel. The delivery pages of the traffic, the outbox, and the inbox, with the page of one message |
| | [`MsgHatch.Subscriptions.AdminUI.Blazor`](src/MsgHatch.Subscriptions.AdminUI.Blazor/README.md) | The admin pages of the subscriptions and of the routing verification, and the subscription counts of each message type |
| | [`MsgHatch.Templates.AdminUI.Blazor`](src/MsgHatch.Templates.AdminUI.Blazor/README.md) | The admin pages of the templates, with an editor for each engine, a read-only view, and a live preview |
| | [`MsgHatch.Templates.Liquid.AdminUI.Blazor`](src/MsgHatch.Templates.Liquid.AdminUI.Blazor/README.md) | The Liquid editor of the template admin UI, with highlighting and the check of the server |

## Example app
`examples/ExampleApp` runs the subscription example of the design end to end, with no broker server, no SMTP server, no cloud account, and no network. It writes each email to the log, sends the broker messages to a local Wolverine queue, keeps all data in one SQLite file, reads its email templates from the folder `Templates` of its build output, and maps the subscription endpoints and the delivery endpoints under `/api/delivery`. A caller signs in with a local JWT from `dotnet user-jwts` (D158). The delivery endpoints (D165), the registry endpoints (D170), and the template endpoints (D225) each need a role of their own.

The setup, the tokens, and the start of the app are in [examples/ExampleApp/README.md](examples/ExampleApp/README.md).

## Admin UI example
`examples/AdminUiExample` is an Interactive Server host of the admin UIs. It calls the subscription and template APIs of `ExampleApp` through the HTTP clients, so `ExampleApp` runs first. It sends one token from its user secrets for each user, and listens only on `http://localhost:5090`.

The steps to run it are in the section [Start the admin UI](examples/ExampleApp/README.md#start-the-admin-ui) of the README of the example app.

The page Live traffic of `MsgHatch.AdminUI.Blazor` shows the traffic of one tenant, or of one company of a tenant, while it flows. A simulator of `ExampleApp` sends a continuous mix of events to the tenants `north` and `south`, the traffic monitoring of the library counts them, and the closed seconds reach the page through the traffic hub of `MsgHatch.AspNetCore` and its client. A company admin sees only the traffic of its company, and a switch shows or hides the test traffic. The section [Live traffic](examples/ExampleApp/README.md#live-traffic) of the README of the example app has the steps.

## SignalR demo
`examples/SignalRDemo` shows on one dashboard how a web page finds its tenant, its company, and its user, which SignalR groups it joins at each step, and which open session gets each notification. Each session pane has its own SignalR connection and a host field, for example `acme.localhost`. The publish panel sends a notification to a tenant, a company, or a user, and the sent log marks a miss or an extra hit in red. The demo needs no database, no broker, and no network, and listens only on `http://localhost:5091`.

The start command, the flow, and the production layouts are in [examples/SignalRDemo/README.md](examples/SignalRDemo/README.md).

## Schema migrator example
`examples/SchemaMigrator` is the migration step of a pipeline: a console app that applies the MsgHatch migrations of both SQL Server packages, of both PostgreSQL packages, or of both MySQL packages, or writes their idempotent script. It reads the connection string with the rights to change the schema from the environment variable `SchemaMigrator__ConnectionString`, so the service needs only the rights to read and write rows.

The pipeline step and the setup of the service with `RequireCurrentSchema` are in [examples/SchemaMigrator/README.md](examples/SchemaMigrator/README.md).

## Commands
Build, and run the unit tests of one project:

```bash
dotnet build MsgHatch.slnx
```

```bash
dotnet test tests/MsgHatch.Tests.Unit
```

The coverage report of all unit tests, with PowerShell 7. It fails when the line coverage is less than 90 %:

```bash
pwsh ./coverage.ps1
```

The benchmarks, in the Release configuration, one project at a time:

```bash
dotnet run -c Release --project tests/MsgHatch.Tests.Performance
```

```bash
dotnet run -c Release --project tests/MsgHatch.Channels.Email.Tests.Performance
```

```bash
dotnet run -c Release --project tests/MsgHatch.Subscriptions.Tests.Performance
```

```bash
dotnet run -c Release --project tests/MsgHatch.Templates.Liquid.Tests.Performance
```

`AGENTS.md` lists the integration tests and the local settings that they need.

## License
Apache License 2.0. See [LICENSE](LICENSE).
