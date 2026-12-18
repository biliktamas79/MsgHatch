# MsgHatch design

Status: approved in parts. Section 3 shows which decisions are confirmed. The plan uses the recommended option of each other decision until it is changed.

The plan has two documents. The design holds the requirements, terms, decisions, architecture, conventions, risks, and the scope. The roadmap `docs/roadmap.md` holds the order of the phases, and each phase with its items, tests, and commits. In the decision log, "phase N" refers to a phase of the roadmap.

The design has three parts:

- This overview holds the requirements, the terms, the key decisions, the flow and components, and the scope.
- The decision log in `docs/decisions/` holds each decision with its status, the option in the plan, and the alternative.
- The files in `docs/design/` hold the details of the architecture, the repository and conventions, and the risks, with the types and the code sketches for developers. The README of each package holds the code examples that the tests check.

`docs/subscription-domain.md` describes the subscription domain with its use cases and its numbered examples, which the tests use as their rows.

## 1. Requirements

MsgHatch is a .NET library that turns domain events into messages from templates, and delivers them on channels. A router gives the recipients and the channels of each event. The optional package `MsgHatch.Subscriptions` is a router with managed subscriptions. The channels:
- Email.
- Real-time UI updates with SignalR.
- Message brokers, for example RabbitMQ, Amazon SQS, or Kafka, through a broker library such as Wolverine, with generic message types.

Requirements:
1. The library is well organized, type safe, and generic. It is easy to extend with new transports, channels, templates, and template engines.
2. Email templates come from embedded resources, external files, or other storage, behind an interface. Each template has a language, and it contains placeholders.
3. Email templates support different template engines through an interface (D44).
4. The library has zero or minimal memory allocation and high performance.
5. Each I/O path is async and takes a `CancellationToken`.
6. Expected failures are values (`FailureOr<T>` and `Failure?`). The library defines no custom exception types.
7. Outgoing messages go through an outbox. A failed publish can retry, and the outbox keeps the full history of the publish tries.
8. Incoming domain events from a source that is not a resilient broker go through an inbox.
9. The stores serialize typed envelopes with the serializer of their storage: JSON files in a folder, BSON in a NoSQL database, or a JSON column in SQLite or SQL Server. A stored record stays readable and editable.
10. Each persisted contract is backward compatible and has a version number.
11. All times come from `TimeProvider`, so that tests can use `FakeTimeProvider`.
12. Each service interface can have a logging wrapper. The subscription store can have a caching wrapper.
13. The library owns the dispatch loops. Each loop waits for the next message with a work queue, a bounded `Channel<T>`, and hides the poll of the store.
14. Unit tests use xUnit and NSubstitute.
15. The package `MsgHatch.Subscriptions` is a router with subscriptions on three owner levels for each message type: default, company, and user (D97). A subscription for the users of an event is overridable: a lower level overrides it for each channel (D72). A mandatory subscription, or a subscription for the company or for named users, is fixed: no lower level overrides it (D88, D89). Each level can have several channels, each with its own settings. An API lists the message types, the channels with their features, and the subscriptions, and creates, reads, updates, and deletes subscriptions (D53). `docs/subscription-domain.md` describes this domain in detail.
16. SQLite is a relational store for the inbox, the outbox, and the subscriptions, when no SQL Server or MongoDB is available (D55).
17. User ids, company ids, and tenant ids are strings, so that each consumer can map its own id type, for example `int`, `long`, or `Guid` (D73, D114).
18. An incoming message can be marked as a test message. Test data stays separate, can be deleted after a test, and can be left out of traffic analytics. Each channel can handle a test message differently (D82, D83).
19. A full routing test runs all message types with their test events, for all subscriptions, test users, and languages, and reports each result (D85).
20. Core MsgHatch does not know subscriptions. It routes each event through one simple contract: the received message goes in, and the message routes come out. A route is one target on one channel, with its settings, language, and address. The router decides how it finds the routes, what it stores, and how configurable it is (D95).
21. Each channel registration composes its messages through one simple contract: the received message and the routes of one channel go in, and one channel envelope for each route comes out. How a composer loads its data and renders its templates is the job of the composer (D96).
22. The event consumer routes and composes, and does not send. One publisher for each channel sends (D101). The event consumer and the publishers can run in one process as background services, with no poll of the store. Or each publisher runs in its own process, and finds new messages by a poll of the outbox, or by a signal between processes, for example a named pipe (D102).
23. An API serves a UI for the traffic and the history of the inbox and the outbox. It lists the messages with filters, shows each publish try and the route trace, counts the traffic, and shows the state of each channel. It retries and cancels stuck messages, pauses and resumes channels, and deletes old finished messages (D128). A channel is marked down for all its publishers, after errors or by a person (D106, D107).
24. MsgHatch supports several tenants in one system, and the data of one tenant never reaches another tenant (D114 to D116). Each event and message can belong to a tenant. The tenant services, for example the routers, the directory, and the tenant stores, exist one time for each tenant as keyed services. So their methods have no tenant parameter, and the code of a setup with one tenant looks the same (D126). A storage package can keep one storage for each tenant (D125).
25. MsgHatch gives traces and metrics through the .NET APIs `ActivitySource` and `Meter`, so OpenTelemetry collects them with no extra package. A send in another process links to the trace of its event (D131 to D133).
26. The channels and the message types come from the code. A registry reader gives them, from memory with no database. An optional registry writer stores settings on top of them for an administrator: display names, descriptions, and enabled flags (D117, D118).

### 1.1 Target flow

1. **Trigger.** A domain event arrives. Its type is the message type to send. If the source is not a resilient broker, MsgHatch first persists the event in the inbox, and then processes it from there.
2. **Route.** The router of the message type gives the routes of the event (D95). A route is one target on one channel, with the channel settings, the language, the address, the template scope, and a trace that tells why the router gave it. A consumer can write a simple router, or use the router of `MsgHatch.Subscriptions` (D97). That router reads the scope of the event: one or more user ids, or one company id. For each user and each channel, it takes the subscription of the user for the message type. If the user has none for that channel, it takes the subscription of the company of the user, and if the company has none, the default subscription. An opt-out means "not subscribed". A mandatory subscription of the default or the company level always applies to its channel. The router then adds the fixed subscriptions for the company and for named users, which no lower level can override. For a company scope, a channel with group delivery, for example the UI notification channel, sends one message to the whole company. The language is the language of the subscription, or else the UI language of the user.
3. **Select templates.** For email, the composer selects the template for each message type, language, and scope. Each template declares the attributes that it needs as placeholders.
4. **Load data.** The domain event usually contains only a few ids. The composer loads all data that the selected templates need before it generates the messages.
5. **Generate.** The composer generates each message. Steps 3 to 5 are the job of the composer of each channel registration, not of the pipeline (D96).
6. **Store.** MsgHatch persists each complete generated message in the outbox.
7. **Publish.** A dispatcher reads the pending messages from the outbox and sends each one on its channel. It retries a failed publish.

Subscription example, with the router of `MsgHatch.Subscriptions`. The tests and the example app use it. `docs/subscription-domain.md` has more examples. The users Client 1 (UI language English) and Client 2 (UI language Hungarian) belong to the company Acme (default language Hungarian, company email address `admin@acme.example`):

| Level | A | B | C | D | E |
|---|---|---|---|---|---|
| Default | Email | Email | SignalR, mandatory | none | none |
| Company Acme | none | opt-out, and a fixed email to the company | none | a fixed email to Client 2 | Email (en) |
| User Client 1 | none | Email (en) | none | none | opt-out |

"none" means that the level has no subscription for that message type. A subscription with no language uses the UI language of the user, or the default language of the company for a company target. The effective result:
- Client 1 gets A and B by email in English, and C as real-time UI updates in English. Client 1 gets no D and no E.
- Client 2 gets A by email and C as UI updates in Hungarian, and E by email in English. Client 2 gets no B. Client 2 gets D by email in Hungarian for each D event of Acme, also when Client 2 is not in the scope of the event.
- `admin@acme.example` gets one email in Hungarian for each B event of Acme. The company opt-out of B stops only the emails to the users.
- No company and no user can stop the UI updates of C, because the default subscription of C is mandatory.
- An event of the type C with the scope company Acme gives one UI notification, in Hungarian, to the SignalR group of Acme.

## 2. Terms

| Term | Meaning |
|---|---|
| Consumer | The application that uses MsgHatch. A consumer of a broker library, for example a Wolverine handler, is a different thing, and the plan always writes its full name. |
| Domain event | A C# record with properties that the consumer defines. Each record type is one message type (D15). |
| Message type | The kind of notification, for example A to E in the subscription example. The registration gives each one a stable name. |
| Message context | `MessageContext`: the message id, the tenant, and the flags of one event. The caller gives it to `AcceptAsync`, `ProcessAsync`, or `PreviewAsync` (D115). |
| Inbound adapter | A package that receives the domain events from a bus library, and gives each event to `INotificationService`, with no consumer of the host for each message type. The first one is `MsgHatch.Inbound.MassTransit` (D415). |
| Router | `IMessageRouter<TEvent>`. It takes a received message and gives its message routes (D95). The consumer writes one, or uses the subscription router. |
| Message route | One delivery target on one channel, with the channel settings, the language, the channel address, the template scope, and the route trace. The outbox gets one outgoing message for each route. |
| Route trace | The data that tells why a router gave a route. Each router package derives its own trace type from `RouteTrace` (D98). |
| Envelope composer | `IEnvelopeComposer<TEvent, TEnvelope>` of one channel registration. It takes the received message and the routes of one channel, and gives one channel envelope for each route (D96). |
| Channel registration | One `As<Channel>` registration of a message type on one channel, for example `AsEmail`: its name, its composer, its content type, and its retry options. Its composer gets the payload loader of its payload registration (D61, D87, D96, D136). |
| Payload registration | One `WithPayload` registration of a message type: one payload type, its payload loader, and the channel registrations that use that payload type (D136). `WithEventPayload` registers the domain event as the payload type, with a library loader (D139). |
| Subscription router | `SubscriptionRouter<TEvent>` of the package `MsgHatch.Subscriptions`. It gives the routes from the stored subscriptions of three owner levels (D97). |
| User | A person who gets messages. A `UserId` identifies the user (D73). |
| Company | A group of users. A user belongs to one company or to no company. A `CompanyId` identifies the company. |
| Tenant | A group of companies and users that MsgHatch keeps apart from the other tenants. A `TenantId` identifies the tenant. User ids and company ids are unique only inside one tenant (D114). A setup with one tenant uses no tenant. |
| Tenant service | A service that exists one time for each tenant: a keyed service with the tenant key as its key (D126). Its methods have no tenant parameter. For example, the router, the recipient directory, and the tenant stores. |
| Tenant key | `TenantKey`, the key of a tenant service. `TenantKey.None` is the key of the data with no tenant, and `TenantKey.For(tenant)` gives the key of a tenant (D126). |
| Tenant source | `ITenantSource`. It lists the tenants, for a setup with one storage for each tenant (D125), and the known tenants of the management routes (D370). A host selects one source: its own with `UseTenantSource`, the configured list of `UseConfiguredTenants`, or the tenant registry of `UseStoredTenants` (D391 to D393). |
| Tenant registry | The stored list of the tenants: `ITenantRegistryStore` with one `TenantEntry` for each tenant (D391). |
| Notification scope | The scope of a domain event for the subscription router: one or more users, or one company. The function of `WithScope` gives it (D16, D74). |
| Subscription | One stored record for one owner, one message type, and one set of recipients: either one channel with its channel settings, or an opt-out. |
| Subscription level | Default, company, or user. The owner of a default subscription is the whole tenant, or the whole system with no tenant. The owner of a company subscription is one company, and of a user subscription one user. The level tells who owns the subscription. The recipients tell who gets the messages. |
| Recipients | The receivers of a subscription, separate from its level: the scope users, the company, or named users (D89). |
| Scope users | The users of an event that the owner of a subscription covers: all users of the event for a default subscription, the users of the company for a company subscription, and the owner user for a user subscription. |
| Opt-out | A subscription that means "not subscribed" at its level, for one channel or for all channels. It is always for the scope users. |
| Overridable subscription | A subscription for the scope users that is not mandatory. For each channel, a lower level overrides it (D72). |
| Mandatory subscription | A default or company subscription for the scope users that always applies to its channel. No lower level overrides it or opts out of it (D88). |
| Fixed subscription | A subscription that no lower level can override: a mandatory subscription, or a subscription for the company or for named users (D89). |
| Effective subscription | The message route that the subscription router gives for one delivery target and one channel. Its route trace is a resolution trace. The stored subscriptions that give the effective subscriptions are the applied subscriptions. |
| Resolution trace | The route trace of the subscription router. It records where each decision of an effective subscription comes from: the subscription that applied with its level, the sources of the target, the language, and the address, and each skipped subscription with its reason (D92). |
| Delivery target | A user, or a company. A company is the target of a channel with group delivery on a company scope, and of a subscription for the company. |
| Recipient directory | `IRecipientDirectory` of `MsgHatch.Subscriptions`, which the consumer implements. It gives the company, the UI language, and the channel addresses of a user, the default language and the channel addresses of a company, and the users of a company (D76). |
| Channel address | The address of a user or a company on a channel, for example an email address. The router puts it into the route. The subscription router takes it from the recipient directory. |
| Template scope | The key of a template override. The router sets it. The subscription router uses the company of the delivery target (D80). |
| Channel | A delivery path: email, UI notifications with SignalR, or messages through a message broker. A .NET `Channel<T>` is always called a work queue in the plan. |
| Channel descriptor | The description of a channel: its id, its name, its features, and the type of its channel settings (D77). |
| Channel features | The flags of a channel: languages, rich text, raw data, and group delivery. |
| Channel settings | The typed settings of one channel subscription, for example the language and the format of an email. |
| Template payload | A class or record with properties. It contains the data of one message. The consumer defines one payload type for each message type and channel. |
| Template engine | A component that turns the template of one part and a template payload into the output text of that part. `ITemplateEngine<TPayload>` is its interface (D44, D213). |
| Placeholder engine | The first template engine. It reads text templates from a template store, and replaces each `{{PropertyName}}` with a payload property (D45). |
| Template | The text of one email for one message type, language, and scope, in the template store of a tenant or in the shared template store (D123). It has the parts `subject`, `html`, and the optional `text`. |
| Placeholder | `{{PropertyName}}` in a template part. It refers to a property of the template payload. |
| Channel envelope | The content of an outgoing message for its channel: `EmailMessage` for email, `SignalREnvelope<TPayload>` for SignalR, and `BrokerEnvelope<TPayload>` for the broker (D17). Each channel has its own envelope type (D135). It has no delivery state. |
| Delivery state | The retry summary of one inbox or outbox item: `TryCount`, `MaxTryCount`, `LastTryAtUtc`, `LastError`, and the other fields in section 4.4. |
| Lease | The time until which one dispatcher owns a claimed item. A claim sets `LeaseUntilUtc` and `NextTryAtUtc` to the end of the lease, so no other claim takes the item before that time (D103). |
| Received message | `ReceivedMessage<TEvent>`, the inbox envelope. It contains a delivery state, the tenant, the message type, the content version, the flags, the trace context, and the domain event. |
| Outgoing message | `OutgoingMessage<TEnvelope>`, the outbox envelope. It contains a delivery state, the source message id, the tenant, the message type, the channel, the delivery target, the content type, the content version, the flags, the trace context, the route trace, and the channel envelope. |
| Publish try | One try to publish an outgoing message, with its outcome: a success or an error. An outgoing message has one or more publish tries. |
| Trace context | The W3C `traceparent` of an OpenTelemetry span. Each received and outgoing message keeps the trace context of the span that made it, so that a later span links to it (D132). The route trace is a different thing. |
| Content type | The registered name of a persisted event type, envelope type, settings type, or trace type, for example `OrderShipped`. With its version, it gives a stable discriminator, for example `OrderShipped@2`. |
| Content version | The contract version of a persisted domain event or envelope type. The consumer increases it for each breaking change (section 4.13). |
| Schema version | The contract version of the library's own persisted types. The library owns it. |
| Stored record | The persisted form of one received or outgoing message. The store selects the format: a JSON file, a BSON document, or a SQL row with JSON columns. |
| Inbox | The durable store of received messages. |
| Outbox | The durable store of outgoing messages and their publish tries. |
| Tenant store | `IInboxStore` or `IOutboxStore`: a tenant service that adds, reads, counts, retries, and cancels the messages of one tenant (D127). |
| Dispatch store | One service for all tenants (D127), with one interface for each role (D551). The dispatch role `IInboxDispatchStore` or `IOutboxDispatchStore` claims messages, records the tries, and releases the claims that did not start. The housekeeping role `IInboxHousekeepingStore` or `IOutboxHousekeepingStore` deletes test data and old messages. The channel state role `IChannelStateStore` of the outbox keeps the down states of the channels. The health role `IStoreHealthCheck` of both sides checks the store. |
| Dispatcher | A component that claims due items from the inbox or the outbox and processes them with retry. |
| Work queue | The bounded `Channel<T>` between the claim loop and the send workers of one dispatch loop (section 4.9). |
| Event consumer | The role of a host that routes and composes the events, and writes the outgoing messages into the outbox. It does not send. `MsgHatchRoles.Consumer` selects it (D101, D105). The term "consumer" alone means the application that uses MsgHatch. |
| Publisher | The role of a host that sends the messages of the channels whose transports it registered. `MsgHatchRoles.Publisher` selects it (D101, D105). A publisher instance is the dispatch loop of one channel in one process. |
| Down channel | A channel that the outbox dispatch store marks as down, for all its publisher instances: after transient errors in a row (reason `Errors`), or by a person (reason `Operator`). No publisher instance claims its messages until it is up again (D106). |
| Stuck message | A pending message that is due since a long time, because no publisher runs or its channel is down. Or a failed message that a person must retry or cancel. |
| Delivery management | `IDeliveryQueries` and `IDeliveryCommands`, the API for a UI that shows the traffic and the history of the messages, and repairs stuck messages and down channels (D107, D289). `DeliveryManager` is the in-process implementation of both. |
| Registry reader | `IMessageRegistry`. It gives the registered channels and message types with their settings. The default reader is in memory, from the DI registrations (D117). |
| Registry writer | `IRegistryWriter`. It reads and writes the registry settings, only for the administration. A setup in code needs no writer (D117). |
| Registry settings | The stored settings of a channel or a message type on top of the code: a display name, a description, and enabled flags (D118). |
| Tenant management | `ITenantQueries` and `ITenantCommands`, the API for an administrator who adds, changes, and deletes the tenants of the tenant registry (D394). `TenantManager` is the in-process implementation of both. |
| Test message | A message with `MessageFlags.Test`. Its data is separate from the real data, and a test run deletes it at the end (D82). |
| Preview | A run of steps 3 to 5 of the pipeline that stores and sends nothing, and returns one result for each route: `INotificationService.PreviewAsync` (D84, D100). |
| Test event | A domain event that a registration makes for a test user, for one test case of a message type (section 4.18). |
| Test user | A real user of the recipient directory that a routing verification uses for its test events (D85). |
| Test profile | A copy of the profile of a test user with another UI language, for one variation of a routing verification (section 4.18). |
| Routing verification | A full test of the subscription router: all message types, test events, subscriptions, test users, and languages, with previews only (D85). |

## 3. Decisions

"Confirmed" means that the owner decided it. "Recommended" means that the plan uses this option until the owner changes it.

The decision log holds each decision with its status, the option in the plan, and the alternative, in files of 100 decisions:

- [D1 to D100](decisions/D001-D100.md)
- [D101 to D200](decisions/D101-D200.md)
- [D201 to D300](decisions/D201-D300.md)
- [D301 to D400](decisions/D301-D400.md)
- [D401 to D500](decisions/D401-D500.md)
- [D501 to D600](decisions/D501-D600.md)
- [D601 to D700](decisions/D601-D700.md)

A new decision gets the next free id, and goes into the last file. The id D701 starts a new file. When a decision changes a key decision, the same commit changes its line in section 3.1.

### 3.1 Key decisions

These decisions shape the domain and the architecture. Each line gives the result. The decision log gives the reason and the alternative.

| Id | Decision | Status | Result |
|---|---|---|---|
| [D1](decisions/D001-D100.md) | Target framework | Confirmed | .NET 10 (`net10.0`), an LTS release with support until November 2028. |
| [D3](decisions/D001-D100.md) | Data types | Confirmed | A domain event record, the inbox envelope `ReceivedMessage<TEvent>`, one template payload type for each message type and channel, and one channel envelope type for each channel. |
| [D10](decisions/D001-D100.md) | Storage | Recommended | A host can implement the store interfaces. The library has in-memory, file, SQLite, EF Core, and MongoDB stores, and template stores on embedded resources and on files. |
| [D11](decisions/D001-D100.md) | Duplicate prevention | Recommended | Each outgoing message has a deterministic id (a UUID version 5), and a store ignores the insert of an existing id. So the inbox and the outbox need no shared transaction. |
| [D19](decisions/D001-D100.md) | Envelope levels | Confirmed | The channel envelope and the outgoing message are separate types. A received message and an outgoing message have the same `DeliveryState`. |
| [D24](decisions/D001-D100.md) | Contract versioning | Confirmed | The contracts stay backward-compatible, and each persisted type has a version number (section 4.13). |
| [D27](decisions/D001-D100.md) | Publish tries | Confirmed | Each outgoing message keeps its `PublishTry` records. Each try records a success or an error, so the full history stays. |
| [D41](decisions/D001-D100.md) | Dispatch loop | Confirmed | Each channel has one claim loop, a bounded work queue, and the send workers. A dispatch signal and an adaptive poll of the store wake the loop (section 4.9). |
| [D72](decisions/D001-D100.md) | Subscription levels | Confirmed | Each message type has three owner levels: default, company, and user. For one user and one channel, the most specific level with a subscription or an opt-out applies. |
| [D74](decisions/D001-D100.md) | Scope of a delivery | Confirmed | An event has a user scope or a company scope. For a company scope, a channel with group delivery sends one message to the company, for example to its SignalR group. |
| [D82](decisions/D001-D100.md) | Test messages | Confirmed | `MessageFlags.Test` marks an incoming message. The flag goes to each outgoing message, each stored record, and each log record. |
| [D95](decisions/D001-D100.md) | Routing contract | Confirmed | The core routes each event through `IMessageRouter<TEvent>`. A route is one target on one channel. The router package decides how it selects the routes. |
| [D96](decisions/D001-D100.md) | Composer contract | Confirmed | Each channel registration makes its envelopes through `IEnvelopeComposer<TEvent, TEnvelope>`. The payload loader and the template engine are parts of the composers, not steps of the pipeline. |
| [D101](decisions/D101-D200.md) | Event consumer and publishers | Confirmed | The event consumer routes and composes the messages, and writes them into the outbox. Only the dispatch loops of the publishers send. One process can host all of them, or each channel publisher can run in its own process. |
| [D102](decisions/D101-D200.md) | Dispatch signal | Confirmed | `IDispatchSignal` wakes a dispatch loop when new messages wait. A signal is a hint, so a lost signal only delays a send until the next poll. Packages give a signal between processes with a named pipe, MongoDB, RabbitMQ, or PostgreSQL. |
| [D106](decisions/D101-D200.md) | Shared down state of a channel | Confirmed | The outbox dispatch store keeps one down state for each channel, for all publisher instances. A loop with too many transient errors, or an operator, marks the channel down. |
| [D107](decisions/D101-D200.md) | Delivery management | Confirmed | The delivery management lists, retries, and cancels the messages, and pauses and resumes the channels, so that a UI can repair stuck messages. |
| [D114](decisions/D101-D200.md) | Tenants | Confirmed | A tenant is a group of companies and users that MsgHatch keeps apart from the other tenants. A user id and a company id are unique only inside one tenant, and each stored message keeps its tenant. |
| [D125](decisions/D101-D200.md) | A store for each tenant | Recommended | A storage package can keep one storage for each tenant, for example one SQLite file. The key `TenantKey.None` opens the system storage. |
| [D126](decisions/D101-D200.md) | Keyed tenant services | Confirmed | Each tenant service is a keyed DI service with a `TenantKey` key, and no method of it has a tenant parameter. |
| [D129](decisions/D101-D200.md) | One transport for each channel | Confirmed | A channel package registers one `ITransport` for its channel. The transport sends a message and checks the health of its provider. |
| [D212](decisions/D201-D300.md) | Template library | Confirmed | `MsgHatch.Templates` is a separate library that references only `MsgHatch` and knows no channel. It holds the template stores, the template selector, the engine contract, and the placeholder engine. |
| [D231](decisions/D201-D300.md) | Query and command interfaces | Confirmed | Each management API has a query interface and a command interface. |
| [D237](decisions/D201-D300.md) | Native AOT and trimming | Confirmed | The packages of the API boundary are AOT-compatible, and each warning of the trim and AOT analyzers is an error. Each other package that its dependencies allow is AOT-compatible too (D399). |
| [D331](decisions/D301-D400.md) | Inbox in the transaction of the host | Confirmed | A host with its own `DbContext` can add an event to the inbox in the transaction of that context. This is the transactional outbox pattern. |
| [D335](decisions/D301-D400.md) | Version 1.0.0 and the compatibility promise | Recommended | From 1.0.0 on, SemVer covers the public API, the configuration keys, the HTTP routes and bodies, and the stored data. A breaking change raises the major. |
| [D343](decisions/D301-D400.md) | Traffic monitoring in the core | Confirmed | `UseTrafficMonitoring()` counts the live traffic of each tenant in the core package. The counts go only through the traffic hub, never through the inbox, the outbox, or a channel. |
| [D393](decisions/D301-D400.md) | Selection of the tenant source | Confirmed | A host selects one tenant source with `UseTenantSource<T>()`, `UseConfiguredTenants()`, or `UseStoredTenants()`. A second selection fails at startup. |
| [D415](decisions/D401-D500.md) | Package of the inbound MassTransit adapter | Confirmed | `MsgHatch.Inbound.MassTransit` takes the events of a MassTransit bus into the inbox, on each transport of MassTransit. |
| [D430](decisions/D401-D500.md) | Health checks of MsgHatch | Confirmed | MsgHatch gives five kinds of checks for `Microsoft.Extensions.Diagnostics.HealthChecks`: the dispatch loops, the inbox store, the outbox store, the outbox backlog, and each channel. |
| [D551](decisions/D501-D600.md) | Roles of the dispatch stores | Confirmed | Each dispatch store implements one interface for each role of its side: the dispatch, the housekeeping, the channel state of the outbox, and the health check. |
| [D604](decisions/D601-D700.md) | Attachment files outside the outbox | Confirmed | An email attachment is a file in the attachment store `IAttachmentStore`, and the outbox keeps only its key. The library has a store in memory for the tests and a store on the local file system, whose root is the same folder for each process that composes and each process that sends. |
| [D613](decisions/D601-D700.md) | Static attachment files of the templates | Confirmed | A template can name static files of the folder `Attachments` of the template stores in its list part `attachments`, with the fallback of the templates. The attachment store keeps one version of each file for each change of its content, so a waiting email keeps the bytes of its compose (D614 to D616). |

## 4. Architecture

### 4.1 Flow and components

| Flow step | Library | Consumer implements |
|---|---|---|
| 1 Trigger | `INotificationService`, `ReceivedMessage<TEvent>`, `IInboxProcessor`, and the inbound adapter `MsgHatch.Inbound.MassTransit` for the events of a MassTransit bus (D415) | Domain event records, their `JsonSerializerContext`, and an inbox store when it uses the inbox |
| 2 Route | `IMessageRouter<TEvent>`, `MessageRoute`, `RouteGrouping`. The package `MsgHatch.Subscriptions` with `SubscriptionRouter<TEvent>`, `SubscriptionResolver`, `ISubscriptionQueries`, `ISubscriptionCommands`, and its stores. | A router. Or, for the subscription router, `IRecipientDirectory` and a scope function for each message type. |
| 3 Templates | `ITemplateEngine<TPayload>` with `ITemplateEngineFactory`, the placeholder engine, the Liquid engine of `MsgHatch.Templates.Liquid` (D205, D216), the template selector, the template parser and cache, `EmbeddedResourceTemplateStore`, `FileSystemTemplateStore` | `ITemplateStore`, only for other storage, for example a database |
| 4 Data | `IPayloadLoader<TEvent, TPayload>`, which the library composers call, and the event loader of `WithEventPayload` (D139) | Template payload types and their loaders, only for a payload that is not the event |
| 5 Generate | `IEnvelopeComposer<TEvent, TEnvelope>`, one library composer for each channel, the generated placeholder writers, and the placeholder renderer | A composer, only for an own channel |
| 6 Store | `NotificationPipeline`, `DeterministicId`, the content type registry, `MsgHatchJson`, and the stores | `IOutboxStore` and the 4 roles of the outbox dispatch store (D551), only for other storage |
| 7 Publish | `IOutboxDispatcher`, `PublishTry`, and one `ITransport` for each channel | A transport, only for an own channel |

Steps 3 to 5 run inside the composer of each channel registration (D96). The pipeline knows only the router and the composers.

The other sections of the architecture are in `docs/design/`, one file for each section:

- [4.2 Projects](design/4.02-projects.md)
- [4.3 The generic boundary](design/4.03-the-generic-boundary.md)
- [4.4 Data types](design/4.04-data-types.md)
- [4.5 Persistence](design/4.05-persistence.md)
- [4.6 Contracts](design/4.06-contracts.md)
- [4.7 Dependency injection](design/4.07-dependency-injection.md)
- [4.8 Processing](design/4.08-processing.md)
- [4.9 Dispatch loop](design/4.09-dispatch-loop.md)
- [4.10 Email templates and engines](design/4.10-email-templates-and-engines.md)
- [4.11 Allocation budget](design/4.11-allocation-budget.md)
- [4.12 Error handling](design/4.12-error-handling.md)
- [4.13 Contract versioning](design/4.13-contract-versioning.md)
- [4.14 Time](design/4.14-time.md)
- [4.15 Service wrappers](design/4.15-service-wrappers.md)
- [4.16 Log events](design/4.16-log-events.md)
- [4.17 Subscription router and management](design/4.17-subscription-router-and-management.md)
- [4.18 Test messages and routing verification](design/4.18-test-messages-and-routing-verification.md)
- [4.19 Delivery management](design/4.19-delivery-management.md)
- [4.20 Registry administration](design/4.20-registry-administration.md)
- [4.21 Telemetry](design/4.21-telemetry.md)
- [4.22 Template administration](design/4.22-template-administration.md)
- [4.23 HTTP API clients](design/4.23-http-api-clients.md)
- [4.24 Admin UIs](design/4.24-admin-uis.md)
- [4.25 Traffic monitoring](design/4.25-traffic-monitoring.md)
- [4.26 Tenant registry](design/4.26-tenant-registry.md)
- [4.27 Health checks](design/4.27-health-checks.md)

## 5. Repository and conventions

The file [5. Repository and conventions](design/5-repository-and-conventions.md) holds sections 5.1 Layout, 5.2 Build files, 5.3 Naming and code conventions, 5.4 Git workflow, 5.5 Test projects and test design, and 5.6 Versions and packages.

## 6. Risks

The file [6. Risks](design/6-risks.md) holds the risks.

## 7. Out of scope

- A Razor template engine. The Razor SDK compiles a component at build time, so a host cannot add a Razor template at run time (D204).
- Loops, conditions, and nested properties in placeholder templates.
- A library recipient directory. The company, the UI language, and the addresses of a user are data of the consumer (D76).
- A resend of a delivered message. A retry skips a `Done` message (D111).
- A retention timer in the library. The host calls `IDeliveryCommands.PurgeAsync` from its own timer (D128).
- A dispatch signal between machines with no broker for the other stores, for example SQL Server query notifications. A package can implement `IDispatchSignal` for it (D102, D188). The library has a named pipe signal between the processes of one machine, a change stream signal for the MongoDB stores (D303), a signal through RabbitMQ for each store (D305), and a `LISTEN` and `NOTIFY` signal for the PostgreSQL stores (D334).
- Streams for very large fan-outs, for example 100,000 recipients for one event. The benchmarks show if chunks are necessary (D43).
- SMS and push channels.
- Database schema migrations for the consumer's stores.
- An analyzer that checks the versioning rules at compile time. The golden-file tests check them instead.
- A MsgHatch package for each EF Core provider. The base package runs on each relational provider, and a host generates the migrations for a provider with no MsgHatch package (D318, D320). The MsgHatch provider packages are for SQL Server, PostgreSQL, and MySQL.
- Registry settings and transports for each tenant, for example one SES account for each tenant. The registry and the channels belong to the whole system (D114).
- A `MsgHatch.OpenTelemetry` extension package. The host uses the names of `MsgHatchTelemetry` (D131).
- Broker frameworks with their own outbox, for example Brighter and CAP (DotNetCore.CAP). They duplicate the MsgHatch outbox, its retries, and its history (D134).
- The tenant as a metric tag. An opt-in option can come later (D133).
- Spans for store calls, template rendering, or each route.
- A limit of the memory of a Liquid render other than the limits of its steps and its output. A template author is trusted as an operator of the host (D361).
