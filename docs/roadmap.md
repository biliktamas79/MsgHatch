# MsgHatch roadmap

The roadmap holds the order of the phases of MsgHatch, and each phase with its items, tests, and commits. The design `docs/design.md` holds the requirements, terms, decisions, architecture, and conventions. In this document, a section number refers to a section of the design, for example "section 4.5", unless the text names another document. A decision number refers to a decision of the design, for example D122. A done phase keeps the paths, projects, and types of its time. When the owner changed the plan, a later phase moved, renamed, or removed some of them, for example phase 51 moved the channel packages under `MsgHatch.Channels`. The design and `AGENTS.md` have the current names.

## Order

Each phase builds on the phases of its row. Phases with no dependency between them can run in any order, but the numbers give the default order:

| Phase | Needs |
|---|---|
| 1 Core to the outbox | 0 |
| 2 Dispatch | 1 |
| 3 Email composition | 1 |
| 4 Email delivery with Amazon SES and Resend | 2, 3 |
| 5 SignalR channel | 2, 4 |
| 6 Broker channel with Wolverine | 2, 4 |
| 7 JSON file stores | 2 |
| 8 SQLite stores | 2 |
| 9 Subscription router | 1, 3, 5, 6 |
| 10 Subscription stores | 7, 8, 9 |
| 11 Caching | 9 |
| 12 Subscription HTTP endpoints | 9 |
| 13 Example, measurements, and documentation | 4, 5, 6, 8, 10, 11, 12 |
| 14 Routing verification | 13 |
| 15 Delivery management | 7, 8, 13 |
| 16 Registry administration | 15 |
| 17 A store for each tenant | 10, 13, 15, 16 |
| 18 EF Core stores | 15, 16 |
| 19 MongoDB stores | 15, 16 |
| 20 Amazon SES against a real account | 4 |
| 21 Dispatch signal between processes | 2, 13 |
| 22 Razor email templates | 3 |
| 23 Liquid email templates | 3, 22 |
| 24 Template library | 23 |
| 25 HTTP API of the templates | 13, 24 |
| 26 Query and command interfaces | 12, 14, 25 |
| 27 HTTP API clients | 26 |
| 28 Admin UIs | 27 |
| 29 Template preview | 28 |
| 30 Layout of the admin pages | 29 |
| 31 Registry queries and pages | 16, 30 |
| 32 Channel state and page order | 31 |
| 33 Channel check | 32 |
| 34 Open allocations | 13, 33 |
| 35 Registry commands | 33 |
| 36 Delivery API | 27, 31 |
| 37 Delivery pages | 35, 36 |
| 38 Amazon SNS broker client | 6, 20 |
| 39 MongoDB change stream signal | 19, 21 |
| 40 RabbitMQ dispatch signal | 21 |
| 41 Versions and NuGet packages | 39, 40 |
| 42 Package READMEs | 41 |

The core comes first and works with no database (D122). Each later phase adds one channel, one storage technology, the caching, or one administration API, and ends in a tested and working state.

## Phases

Each phase lists its items, its tests, its commits, and its done criteria. Try not to create a type, a file, or a project that a later phase removes or renames. This is a suggestion, not a rule.

### Phase 0: repository start

Goal: `main` contains the plan, the README, and the agent guidance.

1. Commit "Add design, roadmap, subscription domain, and project README" with `docs/design.md`, `docs/roadmap.md`, `docs/subscription-domain.md`, and `README.md`.
2. Commit "Add agent guidance" with `AGENTS.md`.
3. Push `main`, and add the annotated tag `phase-0`.

### Phase 1: core to the outbox

Goal: an event goes in through `ProcessAsync`, its router gives the routes, the composers build the envelopes, and the outgoing messages are in the in-memory outbox (D122). No database, no dispatcher, and no channel package. The tests use a test router, and a test channel with the envelope `TestEnvelope(string Text)` and its composer.

1. Add `global.json`, `Directory.Build.props`, `Directory.Packages.props`, `.editorconfig`, `BannedSymbols.txt`, `nuget.config`, and `MsgHatch.slnx` (section 5.2). Add `tests/MsgHatch.Domain.Tests.Unit` (section 5.5). Add `coverage.ps1`, `coverage.runsettings`, and `dotnet-tools.json` with ReportGenerator (D70).
2. Add `src/MsgHatch.Domain` with `Failures/ErrorType.cs`, `Failures/Error.cs`, `Failures/ErrorOr.cs`, and `Failures/Errors.cs` (section 4.4).
3. Add `Identity/MessageType.cs`, `ChannelId.cs`, `UserId.cs`, `CompanyId.cs`, `TenantId.cs`, and `TenantKey.cs`, with the name validation of section 4.4 (D114, D126). Add the internal time helper `Time/TimeProviderExtensions.cs` (section 4.14).
4. Add the routing types of section 4.4 in `Routing/`: `DeliveryTargetKind`, `DeliveryTarget`, `ChannelSettings`, `ChannelFeatures`, `ChannelDescriptor` with `ChannelDescriptor<TSettings>`, `RouteTrace`, `MessageRoute`, and `MessageTypeDescriptor`. Add `IChannelSettingsValidator` (section 4.6), and `RouteGrouping` with `ByChannel` and `ByLanguageAndScope`.
5. Add `IMessageRegistry` (D117). Item 9 adds the internal in-memory reader, because only the registrations fill it. The writer comes in phase 16.
6. Add `Delivery/MessageFlags.cs`, `MessageContext.cs`, `DeliveryStatus.cs` with `Pending`, `Done`, and `Failed`, `DeliveryState.cs`, `ReceivedMessage.cs`, `ReceivedMessageOfT.cs`, `OutgoingMessage.cs` with `Content`, and `OutgoingMessageOfT.cs` (section 4.4). The publish tries come in phase 2. Add `Routing/IMessageRouter.cs` (section 4.6), because `RouteAsync` takes a `ReceivedMessage<TEvent>`.
7. Add `Identity/DeterministicId.cs` (section 4.8), and `Delivery/RetryOptions.cs` with `RetryOptionsValidator`. Phase 1 uses `MaxTryCount` and `Expiry` for the outgoing messages. Phase 2 uses the delays.
8. Add `Persistence/IContentTypeRegistry.cs`, `ContentTypeEntry.cs`, and `MsgHatchJson`, with the discriminator of a route trace (section 4.5). Item 9 adds the internal `ContentTypeRegistry`, because only the registrations fill it.
9. Add `DependencyInjection/MsgHatchOptions.cs` with `MsgHatchOptionsValidator`, `ServiceCollectionExtensions.cs` with `AddMsgHatch`, and `MsgHatchBuilder` with `Services`, `AddChannelType`, `AddTraceType`, `UseRouter`, and `AddMessage`. Add `MessageBuilder<TEvent>` with `Services`, `WithRouter`, `WithUpgrade`, and `AsChannel`, and `ChannelBuilder<TEnvelope>` with `WithUpgrade` and `WithRetry` (section 4.7):
   - Add the internal registration of a tenant service with `KeyedService.AnyKey`, its wrappers, and the unkeyed registration for `TenantKey.None` (D126). Each later tenant service uses it.
   - Add the internal `IMessageHandler`, `MessageRegistration<TEvent>`, `IChannelRegistration<TEvent>`, and `ChannelRegistration<TEvent, TEnvelope>` (section 4.3).
   - Add `Pipeline/IEnvelopeComposer.cs` (section 4.6), because `AsChannel` takes the composer.
   - Add the internal `ContentTypeRegistry`, and the internal in-memory registry reader with no logging wrapper (D117). The registrations fill them, and register the named `RetryOptions` of each channel registration (D87). `MsgHatchBuilder` records each selection of an implementation (D62).
   - Add `src/GeneratedCodeSuppressions.cs` (D32), because the binding generator of `MsgHatchOptions` reads the banned indexer.
10. Add `Outbox/IOutboxStore.cs` with `AddAsync`, and `Outbox/IOutboxDispatchStore.cs` with `DeleteTestDataAsync` (section 4.6). Add `OutboxStoreLoggingWrapper`, `OutboxDispatchStoreLoggingWrapper`, `UseOutboxStore` and `UseOutboxDispatchStore` with their factory overloads, `InMemoryOutboxStore` with its two parts and `GetMessages` (section 4.5), and `UseInMemoryStores` (D119, D127). Add the `Log` class of the outbox area (section 4.16). Add the contract base class `OutboxStoreTestsBase<TStore>` with `IOutboxStoreTestData` in `tests/MsgHatch.Domain.Tests.Unit/Contracts/`, and its subclass `InMemoryOutboxStoreUnitTests`. Phases 2 and 15 add the other members.
11. Add `Pipeline/IPayloadLoader.cs` with `MessageBuilder<TEvent>.UsePayloadLoader`, `NotificationResult.cs` with no `Skipped`, which phase 16 adds, `RouteResult.cs`, and `INotificationService.cs` with `ProcessAsync` and `PreviewAsync` (section 4.6). Add `MessageRouterLoggingWrapper<TEvent>`, `PayloadLoaderLoggingWrapper<TEvent, TPayload>`, `NotificationServiceLoggingWrapper`, and the `Log` class of the pipeline area (section 4.16). Add the internal `NotificationPipeline` with steps 2 to 6 of section 4.8, with no dispatch signal and no registry check, and `NotificationService`. Phase 2 adds the signal of step 6 and `AcceptAsync`. Phase 16 adds the registry checks of steps 2 and 3.
12. Add the test messages and the preview (sections 4.8 and 4.18).
13. Add the startup validation of section 4.7 for the role of an event consumer: the outbox stores, D62, a router for each message type, unique content types, unique message type names, and the options.
14. Add `Telemetry/MsgHatchTelemetry.cs`, the internal `ActivitySource`, and the internal `MsgHatchMetrics` with the instruments `msghatch.messages.received`, `msghatch.messages.stored`, `msghatch.routes.failed`, and `msghatch.process.duration` (section 4.21). `AddMsgHatch` calls `AddMetrics`. The pipeline starts the `process` span, records the measurements, and gives each outgoing message its `TraceParent` (D131, D132).

Tests:
- `ErrorOr<T>` conversions and `ThenIfSuccess` work for a value and for an error. `default(ErrorOr<T>)` is an error with `Errors.Uninitialized`. An `ErrorOr<T>` value result allocates 0 bytes.
- Each `Errors` field has the code and the transient flag of section 4.4.
- The identity types have value equality, and the name validation rejects an invalid name.
- `UserId`, `CompanyId`, and `TenantId` in one data-driven test, with the rows of the examples I1 to I6 of `docs/subscription-domain.md`:
  - `From` gives `"42"` for the `int` 42, `"-5"` for the `int` -5, `"9000000000"` for the `long` 9000000000, and the lowercase `D` format for a `Guid`.
  - `From` gives the same text when the current culture of the thread is `hu-HU` or `ar-SA`.
  - `TryAs<int>` reads `"42"` back, and returns false for `"abc"`.
  - `Create` returns `Errors.ValidationFailed` for null, an empty string, a string of 257 characters, and a string with a control character. It accepts 256 characters and `"auth0|abc"`. The constructor throws `ArgumentException` for the same invalid values.
  - Two ids with the texts `"A1"` and `"a1"` are not equal.
- `TenantKey.For(null)` is equal to `TenantKey.None`. Two keys with equal tenants are equal, and keys with two tenants are not equal.
- The premises of the tenant services (D126), in the pinned version of `Microsoft.Extensions.DependencyInjection`:
  - An `AnyKey` singleton gives one instance for each key, and the same instance for two resolutions with the same key.
  - An unkeyed resolution gives the instance of `TenantKey.None`.
  - The implementation gets the requested key as its `TenantKey` constructor argument.
  - A tenant service with a constructor parameter of another tenant service gets the instance of the same key. A parameter of a service that is not a tenant service gets the unkeyed instance.
- Check the analyzer one time. A temporary `DateTime.UtcNow` in `MsgHatch.Domain`, and a temporary `IConfiguration` indexer read in `MsgHatch.Domain.Tests.Unit`, must each give the build error `RS0030`. Then remove them.
- Check the test count one time. A run of `dotnet test` reports more than 0 tests for `MsgHatch.Domain.Tests.Unit`.
- `ByChannel` splits a list of routes by channel. `ByLanguageAndScope` groups the email routes by language and template scope. An empty route list gives no groups.
- `IMessageRegistry` gives each registered channel and message type, and null for an unknown one. A read allocates 0 bytes.
- `AddChannelType` adds the channel and the content type `Settings:{Channel}`. A second call for the same channel changes nothing. `AddTraceType` adds the content type `Trace:{name}`.
- `DeterministicId` gives the same value for the same inputs, and a different value for a different channel or a different tenant. The first run fixes the expected value of one golden case with no tenant and one with a tenant. It allocates 0 bytes.
- The options tests of `MsgHatchOptions` and `RetryOptions`, with the rows of section 5.5. For example, `DefaultLanguage` gets null, empty, only whitespace, `"en"`, `"hu-HU"`, and an unknown culture name. `MaxTryCount` gets the rows 0, 1, 2, 99, 100, and 101, and `BaseDelay` greater than `MaxDelay` fails.
- `MsgHatchJson` reads a written message back as the same closed type, with equal values and with its tenant. It writes camelCase names and enum values as strings (D23), and it does not write `Content`. It writes the route trace of a test trace type with its `$type` discriminator, and reads it back as that type. An unknown discriminator gives `Errors.SerializationFailed`. A message with no trace round-trips with no trace.
- A message with an old content version is read as its old closed type. A message with a newer version gives `Errors.UnsupportedVersion`.
- Golden files: a version 1 sample of `ReceivedMessage` and of `OutgoingMessage` with a route trace deserializes with the code under test.
- The standard logging wrapper tests. Each later logging wrapper gets the same tests. The test resolves the interface from a container built with `AddMsgHatch()` and the `Use…` method, with a substitute through the factory overload, and `FakeLogger` as the logger:
  - The wrapper returns the result of the inner implementation unchanged.
  - A transient error is logged at the Warning level, and a permanent error at the Error level, each with its event id (section 4.16).
  - The wrapper of a tenant service logs the tenant of its key.
  - No log record contains the channel address in the envelope of a test message.
- The standard logging wrapper tests for the outbox store, outbox dispatch store, router, payload loader, and notification service wrappers. With `EnableLogging` false, no logging wrapper is registered.
- The use cases of `OutboxStoreTestsBase` for `AddAsync` and `DeleteTestDataAsync` (section 5.5), run by `InMemoryOutboxStoreUnitTests`. They include the tenant rules: the tenant store of each key stores its messages with its own tenant, and a message of another tenant gives `Errors.ValidationFailed`. The tenant store has no read member in phase 1, so phase 15 adds the rule that the tenant store of one key does not see the messages of another key.
- Pipeline tests, with substitutes through the factory overloads, and all times from a `FakeTimeProvider` that starts at `2030-01-01T00:00:00Z`:
  - `ProcessAsync` calls the router of the message type one time with the received message. It calls each composer one time, with all routes of its channel, in the order of the router.
  - With a tenant in the context, the pipeline uses the router, the composers, and the outbox tenant store of `TenantKey.For(tenant)`. With no tenant, it uses those of `TenantKey.None` (D126).
  - `WithRouter` of one message type wins over the open generic router of `UseRouter`, for a key and for no key. A second message type with no `WithRouter` uses the open generic router.
  - The route checks of section 4.8, step 3, as rows of one data-driven test: a route for an unregistered channel gives `Errors.NotFound`, a route with settings of another type gives `Errors.ValidationFailed`, and a second route for the same target and channel gives `Errors.Conflict`. In each row, the other routes are stored, and `NotificationResult` counts the failed route.
  - An empty route list stores nothing, and `NotificationResult.Stored` is 0.
  - Each outgoing message has the tenant of the context, the message type, the target, and the trace of its route, unchanged.
  - `ProcessAsync` two times with the same context calls `AddAsync` with the same outgoing message ids both times. The same message id with another tenant gives other ids.
  - `ProcessAsync` with an unregistered event type gives `Errors.NotFound`.
  - An `Error` from the router or from `AddAsync` fails the event, and the pipeline returns that error.
  - An inner composer error for one route fails only that message, and `NotificationResult` counts it. An outer composer error fails the event.
- Retry options for each channel registration (D87):
  - A registration with `WithRetry(o => o.Expiry = TimeSpan.FromMinutes(15))` gives outgoing messages with `ExpiresAtUtc` 15 minutes after the fake time. A second registration on the same channel with no `WithRetry` keeps the expiry of the channel.
  - A value in the section `MsgHatch:Retry:{ContentType}` of an in-memory configuration changes only that value. A value from `WithRetry` wins over it.
  - `WithRetry(o => o.MaxTryCount = 0)` fails the startup validation with an `OptionsValidationException`.
- Two selections of an implementation for the same interface fail the startup validation with an `OptionsValidationException` (D62). A message type with no router fails it too.
- Test messages and previews (D84):
  - `MessageFlags.Test` of the context goes to each outgoing message.
  - `PreviewAsync` with routes stores nothing, calls no router, and returns one `RouteResult` for each route, in the same order. Each result has the same outgoing message that `ProcessAsync` stores for that route, with the test flag. A route that fails a check of step 3 gives a result with its error.
  - `PreviewAsync` with null routes calls the router of the message type one time, and returns its routes.
  - `DeleteTestDataAsync` of the outbox dispatch store deletes only the test messages, of all tenants, and returns their count.
- Pipeline telemetry (D131 to D133), with an `ActivityListener` for `MsgHatchTelemetry.SourceName`, and `MetricCollector<T>` on the `IMeterFactory` of the test container:
  - `ProcessAsync` gives one `process {MessageType}` span of the kind Consumer, as a child of the current activity of the test, with the attributes of section 4.21. A message with a tenant gives the attribute `msghatch.tenant`.
  - Each outgoing message has the id of the `process` span as its `TraceParent`. With no listener, no span starts, and each outgoing message has the id of the current activity of the test.
  - A failed event gives the span status `Error` and the attribute `error.type`, and no error message.
  - `msghatch.messages.received` gives 1, and `msghatch.messages.stored` gives 2, with the channel of each message. `msghatch.routes.failed` counts a failed route with its `error.type`. `msghatch.process.duration` records the elapsed time of the fake clock.
  - No metric has the tag `msghatch.tenant`. No span attribute and no metric tag contains the channel address of a test route.
- End to end, with `UseInMemoryStores()`, a test router of two routes with a tenant, and the test composer: `ProcessAsync` stores two messages, and the in-memory outbox has them with their tenant, type, target, and trace. This test shows the working state of the phase.

Commits:
1. "Add .NET 10 build infrastructure and solution"
2. "Add error values"
3. "Add message, channel, user, company, and tenant ids, and the tenant key"
4. "Add the routing contract, route grouping, and the registry contract"
5. "Add delivery state and message envelopes"
6. "Add deterministic outgoing message ids and retry options"
7. "Add the content type registry and MsgHatchJson"
8. "Add the MsgHatch builder, tenant services, and message registrations"
9. "Add the outbox store contracts and the in-memory outbox store"
10. "Add the notification pipeline"
11. "Add test messages and previews"
12. "Add startup validation"
13. "Add pipeline telemetry"

The review of phase 1 added 10 commits before the tag `phase-1`: more tests, the coverage report (D70), the generic channel descriptor (D77), the check of unique message type names, the type check of `UseRouter`, and smaller fixes.

Done when: the build has no errors and no warnings, all tests pass, and the end-to-end test finds the messages in the in-memory outbox.

### Phase 2: dispatch

Goal: the outbox dispatcher sends the messages of the outbox through any transport, and the inbox processor processes the accepted events. The phase runs on the in-memory stores with a test transport, in one process and with two DI containers that act as separate processes.

1. Add `Delivery/ITransport.cs` and `TransportLoggingWrapper` (D129). Add `PublishOutcome.cs` with no `Cancelled`, `PublishTry.cs`, and `PublishReceipt.cs` (section 4.4).
2. Add `Dispatch/ClaimResult.cs`, `ChannelDownReason.cs`, and `ChannelDown.cs`. Add the members `ClaimDueAsync`, `RecordTryAsync`, and the members of the down state of a channel (D106) to `IOutboxDispatchStore`. Add them to `InMemoryOutboxStore`, and their use cases to `OutboxStoreTestsBase` (section 5.5).
3. Add `Inbox/IInboxStore.cs` with `AddAsync`, and `Inbox/IInboxDispatchStore.cs` with `ClaimDueAsync`, `CompleteAsync`, `FailAsync`, and `DeleteTestDataAsync`. Add `InboxStoreLoggingWrapper`, `InboxDispatchStoreLoggingWrapper`, `UseInboxStore`, `UseInboxDispatchStore`, and `InMemoryInboxStore` with its two parts, which `UseInMemoryStores` now also registers. Add `INotificationService.AcceptAsync` (section 4.8, step 1). Add the contract base class `InboxStoreTestsBase<TStore>` with `IInboxStoreTestData`, and its subclass `InMemoryInboxStoreUnitTests`.
4. Add `Dispatch/DispatchOptions.cs` with `DispatchOptionsValidator`, `DispatchSummary.cs`, `DispatchTopic.cs`, `IDispatchSignal.cs`, `InProcessDispatchSignal`, `UseDispatchSignal`, and the notify of step 6 of section 4.8. Add the contract base class `DispatchSignalTestsBase<TSignal>`, and its subclass `InProcessDispatchSignalUnitTests`. A later signal between processes gets the same tests with one subclass (D102).
5. Add `IInboxProcessor`, `IOutboxDispatcher`, the internal `InboxProcessor` and `OutboxDispatcher` with one dispatch loop for each published channel (D101), their logging wrappers, `ConfigureInboxDispatch`, `ConfigureOutboxDispatch`, and `UseTransport<TTransport>` with its factory overload. Add the internal dispatch loop with its work queue (section 4.9), and the internal `RetrySchedule` with the next try time of section 4.14. The tests reach these internal types only through `IInboxProcessor` and `IOutboxDispatcher`, so they come in this item.
6. Add `Dispatch/ChannelDownOptions.cs` with `ChannelDownOptionsValidator`, `ConfigureChannelDown`, and the down state of the channels in the outbox loops (section 4.9, D86, D106).
7. Add `TestDeliveryOptions` with its validator, `ConfigureTestDelivery`, and the test delivery of section 4.8. Add `MsgHatchOptions.Roles` with `MsgHatchRoles`, and the startup validation of the roles (D105).
8. Add the `send` span, the `process` span of the inbox processor with its link, the `TraceParent` of `AcceptAsync`, and the instruments `msghatch.publish.tries`, `msghatch.messages.failed`, `msghatch.send.duration`, `msghatch.delivery.delay`, `msghatch.queue.length`, and `msghatch.channel.down` (section 4.21).
9. Add the startup checks of D135 to the startup validation (section 4.7): at most one registration for each channel of a message type, different envelope types for the channel registrations of a message type, and one loader type for each payload type of a message type. A second `UsePayloadLoader` with the same loader type adds nothing.
10. Add the upgrade of an old envelope version after the claim and before the send (section 4.8, publish step 4, and section 4.13).

Tests. All times come from a `FakeTimeProvider`. The stores are the in-memory stores, or substitutes through the factory overloads where a test checks the calls:
- The use cases of `OutboxStoreTestsBase` for the claim, the tries, and the down state, and the use cases of `InboxStoreTestsBase` (section 5.5), run on the in-memory stores.
- `AcceptAsync` sets `CreatedAtUtc` and `NextTryAtUtc` to the fake time, and keeps the tenant and the flags of the context. Two calls with the same context give the same inbox id. The same id with two tenants gives two inbox messages.
- `ProcessPendingAsync` runs the pipeline for a claimed `ReceivedMessage<TEvent>` with the tenant services of its tenant, and then calls `CompleteAsync` with the message. An old version is upgraded with the registered function first.
- Three sends with the results transient error, transient error, and success give three `RecordTryAsync` calls with the try numbers 1, 2, and 3, each with the claimed message. The last call has the outcome `Succeeded` and the provider message id of the receipt.
- After a transient error, the next try time in the `RecordTryAsync` call is the exact value of section 4.14. The rows are the tries 1, 2, and 8 of a fixed message id. The delay of try 8 is at most `MaxDelay` multiplied by 1.2. A registration with `BaseDelay` 1 second gives the value with that delay.
- With `AutoAdvanceAmount` set to 1 second, the start and finish times of a try are 1 second apart.
- A transient error on the last allowed try and a permanent error both call `RecordTryAsync` with no next try time.
- A message with an expiry of 5 minutes is sent while the fake time does not move. After the fake time moves 6 minutes, the same message gets an `Expired` try and no send.
- A cancelled token stops the run, and `RecordTryAsync` receives no call. A failed `RecordTryAsync` is repeated one time with the same try. A store that throws gives `Errors.Exception`, and the dispatcher continues with the next item.
- A cancelled token during `ProcessPendingAsync` calls neither `CompleteAsync` nor `FailAsync`, so the `TryCount` of the received message does not change. A later claim gets the message again when its lease ends.
- The dispatcher gives the fake time to `ClaimDueAsync` as `nowUtc`. The inbox processor creates a new DI scope for each received message. The outbox dispatcher creates no DI scope (D130).
- Dispatch loop tests. They wait for an observable call, for example a `TaskCompletionSource` that a substitute completes, and never use `Thread.Sleep`:
  - With `EnablePolling` true and an empty store, the next claim comes only after the fake time moves 1 second. After more empty claims, the delay doubles to a maximum of 30 seconds.
  - With `EnablePolling` false and an empty store, the loop makes no second claim while the fake time moves 1 hour. A signal for its topic then causes a claim.
  - A claim result with a next due time 10 seconds later causes the next claim when the fake time moves 10 seconds, also with `EnablePolling` false (D103).
  - With `EnablePolling` false and one message, a transient error with a next try time 5 seconds later causes the next claim when the fake time moves 5 seconds, with no signal. A `FailAsync` with a next try time does the same in the inbox loop (D103).
  - A signal from `ProcessAsync` causes a claim in the loop of each channel of the stored messages while the fake time does not move. The loop of another channel makes no claim.
  - A claim that fills the free capacity causes the next claim at once. With all workers busy in a send that does not complete, `ClaimDueAsync` gets the free capacity as `maxCount`, and never more.
  - A message whose lease ends within the safety margin is not sent, and no try is recorded for it. The loop claims again when the lease ends, also with `EnablePolling` false.
  - A claim `Error` does not stop the loop. The loop claims again after the poll delay, also with `EnablePolling` false.
  - After cancellation, `RunAsync` returns, and the messages that are still in a work queue are not sent. `RunAsync` and `DispatchPendingAsync` give the same `RecordTryAsync` calls for the same claimed messages.
- The use cases of `DispatchSignalTestsBase`: a notification before a wait completes the wait. Two notifications before one wait complete one wait, and the next wait does not complete. A notification of another topic does not complete the wait. A cancelled token gives `Errors.OperationCancelled`.
- Hosting tests (D101, D105):
  - With transports for two test channels, `RunAsync` claims each channel in its own loop. A send of the first channel that does not complete does not delay the sends of the second channel.
  - With a transport for only the first test channel, the dispatcher claims only the first channel. A second transport for the same channel fails the startup validation (D129).
  - The role `Consumer` with no transport passes the startup validation, and the role `Publisher` with no transport fails it with an `OptionsValidationException`. The role `Publisher` with a message type that has no router passes it, and the role `Consumer` fails it.
  - Two DI containers share one in-memory outbox store instance through the factory overloads. The first has the role `Consumer` and no transport. The second has the role `Publisher`, the test transport, and polling. An event that the first container processes reaches the transport of the second. The two containers share no signal, so this test proves the poll path between processes.
- Startup checks of D135, as rows of one data-driven test. Each row fails the startup validation with an `OptionsValidationException`:
  - A second registration of one message type on the same channel.
  - Two channel registrations of one message type with the same envelope type.
  - Two loader types for one payload type of one message type.
- Two channel registrations of one message type with one payload type and one loader type pass the startup validation. In one DI scope, their composers get the same loader instance (D135).
- Envelope upgrade tests (section 4.13):
  - An outgoing message of an old envelope version reaches the transport as the upgraded envelope with the current version. The store records the try of the stored message, and does not write the upgraded record back.
  - A version that is newer than the code gives a `TransientError` try with `Errors.UnsupportedVersion`, and the transport gets no `SendAsync` call. This try does not count toward the down state.
- Down state tests (D86, D106), with `ErrorThreshold` 3, `CheckInterval` 30 seconds, and two test channels. A substitute outbox dispatch store records the calls:
  - Three transient errors in a row on the first test channel call `SetChannelDownAsync` one time, with the reason `Errors`, the error code of the last try, and a next check time 30 seconds later. Two transient errors and then a success give no call.
  - A permanent error sets the count to 0. A `Suppressed` try and an `Expired` try do not change it.
  - A claim result with a down state of the reason `Errors` makes the loop call `TryStartChannelCheckAsync` when the fake time reaches `NextCheckAtUtc`, and not before. `CheckHealthAsync` gets a call only when `TryStartChannelCheckAsync` returns true. A check with no error calls `SetChannelUpAsync` with the reason `Errors`.
  - A claim result with a down state of the reason `Operator` gives no `TryStartChannelCheckAsync` call while the fake time moves 1 hour. A signal for the topic of the channel then causes a claim at once.
  - After the loop finds its channel up again, one transient error calls `SetChannelDownAsync` again.
  - A message of the down channel with an expiry of 5 minutes stays pending while the fake time moves 2 hours. After the channel is up, the message gets an `Expired` try, and the transport gets no `SendAsync` call for it (D94).
  - A message that waits in the work queue while its channel goes down gets no send and no `RecordTryAsync` call. The down state of the first test channel does not stop the second one.
  - The loop whose `SetChannelDownAsync` call returns true logs at the Error level, and a loop whose call returns false logs nothing. The loop that marks the channel up logs at the Information level.
  - `DispatchPendingAsync` runs a due check of a down channel before its claim.
- Test delivery tests:
  - `AcceptAsync` with `MessageFlags.Test` stores the flag in the inbox, and `ProcessPendingAsync` gives the flag to each outgoing message.
  - A test message with `Suppress` gets a try with the outcome `Suppressed`, and the transport receives no call. With `Redirect`, the transport gets `RedirectTo` as its `redirectTo` argument. With `Deliver`, the transport gets no `redirectTo`.
  - A message with no test flag is sent normally while the test delivery of its channel is `Suppress`.
  - The log records of a test message have `MessageFlags` `Test`. `DeleteTestDataAsync` of the inbox dispatch store deletes only the test messages.
- The options tests of `DispatchOptions`, `ChannelDownOptions`, and `TestDeliveryOptions`, with the rows of section 5.5. They include the rules across properties: a safety margin that is not less than the lease fails, a queue capacity that is less than the parallelism fails, `ErrorThreshold` gets 0, 1, 1000, and 1001, and `Redirect` with no `RedirectTo` fails.
- `DispatchPendingAsync` with a `batchSize` of 0 gives `Errors.ValidationFailed`. A `batchSize` of 1 and of 2 claims at most that number for each channel.
- The standard logging wrapper tests for the transport, inbox store, inbox dispatch store, and dispatcher wrappers.
- Dispatch telemetry (D131 to D133), with an `ActivityListener` and `MetricCollector<T>`:
  - A try gives one `send {Channel}` span of the kind Client, in a new trace, with a link to the `TraceParent` of the message, the try number, and the outcome. A message with no `TraceParent` gives a span with no link.
  - `AcceptAsync` inside an activity of the test stores the id of that activity as `TraceParent`. The inbox processor gives a `process` span with a link to it.
  - `msghatch.publish.tries` counts each try with its outcome. A message that gets the status `Failed` adds 1 to `msghatch.messages.failed`. A successful try 90 seconds after `CreatedAtUtc` on the fake clock records 90 in `msghatch.delivery.delay`.
  - `msghatch.queue.length` gives the messages in the work queue while all workers are busy. `msghatch.channel.down` gives 1 after a claim with a down state, and 0 after the next claim with no down state.

Commits:
1. "Add the transport contract and publish tries"
2. "Add claims, tries, and channel down states to the outbox dispatch store"
3. "Add the inbox stores, the in-memory inbox, and AcceptAsync"
4. "Add the dispatch signal and the dispatch options"
5. "Add the inbox processor and the outbox dispatcher"
6. "Add the shared down state of a channel"
7. "Add test delivery and host roles"
8. "Add dispatch telemetry"
9. "Check the channel registrations and the payload loaders at startup"
10. "Upgrade an old envelope version before the send"

The review of phase 2 added 2 commits before commit 10: the wait of the dispatch loop and the health check of a channel split into small helpers, with tests of their error paths. The default roles (D105) need a transport for the role `Publisher`, so three phase 1 tests of a complete setup now register a test transport.

Done when: the build has no errors and no warnings, all tests pass, and the test with two DI containers sends an event through the test transport.

### Phase 3: email composition

Goal: flow steps 3 to 5 for email. The rendered emails are in the in-memory outbox. No email is sent yet.

1. Add `src/MsgHatch.SourceGeneration` with the generator of section 4.10, and `tests/MsgHatch.SourceGeneration.Tests.Unit`.
2. Add `src/MsgHatch.Email` with `EmailChannel`, `EmailChannelSettings`, `EmailMessage`, and `RenderedEmail` (section 4.4), and `tests/MsgHatch.Email.Tests.Unit`.
3. Add `Engines/EmailTemplateRequest.cs`, `IEmailTemplateEngine.cs`, `IEmailTemplate.cs`, and `EmailTemplateEngineLoggingWrapper<TPayload>`.
4. Add the email composer `EmailComposer<TEvent, TPayload> : IEnvelopeComposer<TEvent, EmailMessage>` (section 4.8, step 4). It calls the payload loader of its payload registration (D136) and the template engine.
5. Add `Templates/TemplateKey.cs`, `TemplateLookup.cs`, `TemplatePartKind.cs`, `TemplatePart.cs`, `TemplateSource.cs`, `ITemplateStore.cs`, the internal `TemplateSelector` with the fallback of D123, and `TemplateStoreLoggingWrapper`.
6. Add the internal `TemplateParser`, `ParsedTemplate`, and `ParsedTemplateCache<TPayload>`.
7. Add `Placeholders/PlaceholderPayloadAttribute.cs`, `IPlaceholderPayload.cs`, and `IPlaceholderWriter.cs`.
8. Add the internal `PooledCharBufferWriter`, the internal `PlaceholderRenderer`, and `PlaceholderEmailEngine<TPayload>`. Add the contract base class `EmailTemplateEngineTestsBase<TEngine>` with `IEmailTemplateTestData` in `tests/MsgHatch.Email.Tests.Unit/Contracts/`, and its subclass `PlaceholderEmailEngineUnitTests`.
9. Add `FileTemplateOptions` with its validator, `FileSystemTemplateStore`, and `EmbeddedResourceTemplateStore`, each with the cache of its sources (section 4.10). Add the contract base class `TemplateStoreTestsBase<TStore>` with `ITemplateStoreTestData`, and its subclasses `FileSystemTemplateStoreUnitTests` and `EmbeddedResourceTemplateStoreUnitTests`.
10. Add `UseTemplateStore`, `UseTenantTemplateStore`, `UseEmbeddedTemplates`, `UseFileTemplates`, and the two `AsEmail` overloads of `PayloadBuilder<TEvent, TPayload>`: the placeholder engine, and another engine from a factory (section 4.7, D136). Add the startup validation rule for the template store. Add `EmailChannelSettingsValidator`, which the first `AsEmail` registers with `AddChannelType`.
11. Add the `MsgHatch.Email` package content: the generator assembly under `analyzers/dotnet/cs`.
12. Add `DependencyInjection/PayloadBuilder.cs` and `MessageBuilder<TEvent>.WithPayload` with its factory overload (D136). The loader of a payload type is registered one time, apart from the channel registrations that use it.

Tests:
- The generated writer writes a `string`, an `int`, a `DateTime` in the culture of the language, and a null nullable property. Writing an `int` and a `DateTime` property allocates 0 bytes.
- A test runs the generator with `CSharpGeneratorDriver` on a payload type that is not `partial`, and gets `MSGHATCH001`.
- The parser rules of section 4.10, as rows of one data-driven test of `PlaceholderEmailEngine.PrepareAsync` with an `ITemplateStore` substitute.
- The fallback of D123, through `PlaceholderEmailEngine.PrepareAsync` from the DI container, with an `ITemplateStore` substitute for the tenant template store and one for the shared template store. The rows cover each of the eight lookups for a tenant key with a scope, the four lookups for `TenantKey.None` with a scope, and the lookups with no scope.
- The use cases of `EmailTemplateEngineTestsBase`: a missing template gives `Errors.NotFound`, an unknown placeholder name gives `Errors.TemplateInvalid` when the template loads, the rendered parts have the payload values in the culture of the request, an `html` part encodes a `<script>` value and the other parts do not, and accented characters, for example `Ödön Űr`, render unchanged.
- The use cases of `TemplateStoreTestsBase`: an existing template, a missing template that gives null, a template with a scope, the fallback to no scope, two lookups of one template that give the same `TemplateSource` instance, and template text with accented characters that round-trips unchanged.
- `FileSystemTemplateStoreUnitTests`, unique to the file store: a changed template file gets a new version, and a new file that was a miss before is found.
- The options tests of `FileTemplateOptions`.
- The email composer calls the payload loader one time with all routes, and calls `PrepareAsync` of the engine of its key one time for each language and scope group. It takes `To` from the route address, and uses the culture of the route language. `RenderAsync` receives the route of each email, with its trace unchanged.
- A route with no address fails with `Errors.ValidationFailed`, and the other routes get their emails. A loader error is the outer error of the composer. A missing template gives `Errors.NotFound` for the messages of that group only.
- `AsEmail` adds the content type `Email:{name}` to the registry, and two `AsEmail` registrations add the email channel one time. With no retry configuration, an email has no `ExpiresAtUtc` (D94).
- `WithPayload` with two channel registrations gives their composers one loader instance in one DI scope, also with a loader factory. Two `WithPayload` calls with two loader types for one payload type fail the startup validation (D135).
- The standard logging wrapper tests for the engine and template store wrappers. A log record never contains an email address or a subject.
- End to end, with `UseInMemoryStores()`, embedded templates, and a test router: `ProcessAsync` stores a rendered email in the in-memory outbox.

Commits:
1. "Add the placeholder payload source generator"
2. "Add the email channel types"
3. "Add the email template engine contract and the email composer"
4. "Add the template stores"
5. "Add the placeholder engine"
6. "Add email registration"
7. "Register payload loaders apart from the channels"
8. "Add the missing tests of the email composition"

The commits differ from the items: the `MsgHatch.Email` project came in commit 1, because the generated writers implement its placeholder types. The template selector and the parser came with the engine in commit 5, and the two email logging wrappers came with the registration in commit 6, because tests reach these internal types only through these items. The review of phase 3 added 3 commits after commit 8: the startup check of D62 for two engines of one payload type, the encoder of the html part that keeps accented letters, and a test of `PooledCharBufferWriter.GetMemory`.

Done when: the build has no errors and no warnings, all tests pass, and the end-to-end test finds a rendered email in the in-memory outbox.

### Phase 4: email delivery with Amazon SES and Resend

Goal: the email publisher sends the emails of the outbox through `IEmailClient`, with Amazon SES as the first client and Resend as the second.

1. Add `IEmailClient` (section 4.6), `EmailClientLoggingWrapper`, `EmailTransport : ITransport`, and `UseEmailClient<TClient>` with its factory overload (D129). With a `redirectTo` value, the email transport replaces `To` with it, and removes `Cc` and `Bcc`. Add the contract base class `TransportTestsBase<TTransport>` with `ITransportTestDriver` in `tests/MsgHatch.Domain.Tests.Unit/Contracts/`, and its first subclass `EmailTransportUnitTests`.
2. Add `src/MsgHatch.Email.AmazonSES` with `AmazonSesOptions` and its validator (section 4.4), `AmazonSimpleEmailServiceClient : IEmailClient`, and `UseAmazonSes` with its overload `UseAmazonSes(string senderEmail)`, which sets the one required option in code (section 4.7). Add `tests/MsgHatch.Email.AmazonSES.Tests.Unit`, the contract base class `EmailClientTestsBase<TClient>` with `IEmailClientTestDriver` in `tests/MsgHatch.Email.Tests.Unit/Contracts/`, and its subclass `AmazonSimpleEmailServiceClientUnitTests`:
   - `UseAmazonSes` registers `IAmazonSimpleEmailServiceV2` with `TryAddSingleton`, as an `AmazonSimpleEmailServiceV2Client` for `AmazonSesOptions.Region`, or for the region of the AWS SDK configuration when `Region` is null.
   - A send calls `SendEmailAsync` one time, and returns the `MessageId` of the response in the receipt. The client writes the outgoing message id into the email tag `msghatch-id`.
   - The client converts each exception into an `Error`, and does not throw. `TooManyRequestsException` and `LimitExceededException` give `Errors.RateLimited`. `SendingPausedException`, `AccountSuspendedException`, `HttpRequestException`, and an HTTP 5xx response give `Errors.Unavailable`. The account-level errors log at the Critical level, because an administrator must act. `MessageRejectedException`, `BadRequestException`, `MailFromDomainNotVerifiedException`, and `NotFoundException` give `Errors.Rejected`.
   - `CheckHealthAsync` calls `GetAccountAsync`. It gives `Errors.Unavailable` when the response has `SendingEnabled` false, because SES then refuses each send, and the channel must stay down (D106). First check the property name in the package version.
3. Add the startup validation rules of these packages.
4. First decide the result of a transport or an upgrade function that throws, and record the decision in the design. From phase 2, the dispatcher logs `Errors.Exception` and records no try (section 4.8). So the message is claimed again after each lease, and never reaches `Failed`. A change of the dispatcher gets its own commit, with its tests.
5. Add `tests/MsgHatch.Email.AmazonSES.Tests.Integration` with `AmazonSimpleEmailServiceClientIntegTests` (section 5.5, D124). The SES account comes from the section `SesIntegration` of `appsettings.json`, which holds no secret, and of `appsettings.Local.json`, which git ignores. The SES client of the tests uses only these credentials, and each test is skipped while its settings are not complete. The default recipient is the SES mailbox simulator `success@simulator.amazonses.com`.
6. Add `src/MsgHatch.Email.Resend` with `ResendOptions` and its validator (section 4.4), `ResendEmailClient : IEmailClient` on the REST API of Resend through `IHttpClientFactory` (D138), and `UseResend` (section 4.7). Add `tests/MsgHatch.Email.Resend.Tests.Unit` with the subclass `ResendEmailClientUnitTests` of `EmailClientTestsBase`, and a fake HTTP handler as the Resend API:
   - A send posts one JSON request to `/emails` with `from`, `to`, `subject`, `html`, `text`, `cc`, `bcc`, and the tag `msghatch-id`, and returns the `id` of the response in the receipt. It sends the API key as a Bearer token, a `User-Agent` header, which Resend requires, and the outgoing message id as the `Idempotency-Key`.
   - The client converts each error response and each exception into an `Error`, and does not throw. 429 gives `Errors.RateLimited`. A 5xx response, an `HttpRequestException`, and 409 `concurrent_idempotent_requests` give `Errors.Unavailable`. An error of the API key gives `Errors.Unavailable` and logs at the Critical level, because an administrator must act. Each other 4xx response gives `Errors.Rejected`. The error message names only the HTTP status and the error name of Resend.
   - `CheckHealthAsync` calls `GET /domains`. A 2xx response and 401 `restricted_api_key` give null, 429 gives `Errors.RateLimited`, and each other answer gives `Errors.Unavailable`.
7. Add `tests/MsgHatch.Email.Resend.Tests.Integration` with `ResendEmailClientIntegTests` (section 5.5, D124). The API key comes from the section `ResendIntegration` of `appsettings.Local.json`, which git ignores. `appsettings.json` holds the default sender `onboarding@resend.dev` and the default recipient `delivered@resend.dev`. Each test is skipped while the API key is empty.

Tests:
- The use cases of `TransportTestsBase`, run by `EmailTransportUnitTests` with an `IEmailClient` substitute as the driver: a success gives the receipt of the provider, a transient error and a permanent error come back as values, and a cancelled token gives `Errors.OperationCancelled`.
- `EmailTransport` gives the `EmailMessage` of `OutgoingMessage.Content` and the outgoing message id to `IEmailClient`. With a `redirectTo` value, it replaces `To` and removes `Cc` and `Bcc`.
- The use cases of `EmailClientTestsBase`, run by `AmazonSimpleEmailServiceClientUnitTests` with an `IAmazonSimpleEmailServiceV2` substitute as the driver.
- Tests unique to SES: one data-driven row for each SES exception class checks the `ErrorType` code. `CheckHealthAsync` gives null for `SendingEnabled` true, and `Errors.Unavailable` for `SendingEnabled` false and for an `HttpRequestException`. The sender address rule, with and without a sender name, and with an address that already contains `<` and `>`.
- The options tests of `AmazonSesOptions`, with the rows of section 5.5. `SenderEmail` gets null, empty, only whitespace, a value with no `@`, and a value with an accented character. `SenderName` gets the lengths 99, 100, and 101. `Region` gets null, `"eu-west-1"`, and `"EU-WEST-1"`.
- `UseAmazonSes` alone registers all parts: `IEmailClient` resolves as its logging wrapper around `AmazonSimpleEmailServiceClient`, and `IAmazonSimpleEmailServiceV2` resolves. An `IAmazonSimpleEmailServiceV2` that the test registered first stays.
- The standard logging wrapper tests for the email client wrapper. A log record never contains an email address or a subject.
- A publisher host with only `UseAmazonSes` sends only the email channel. The other messages of the same outbox stay pending (D101).
- `UseAmazonSes(string senderEmail)` sends from that address, and the value wins over the section `MsgHatch:AmazonSes`.
- The SES integration tests, against a real SES account: an email with accented letters gives the message id of SES, a sender name with accented letters (RFC 2047) gives the message id of SES, a sender address with an accented local part gives `Errors.Rejected`, and `CheckHealthAsync` gives null. A run with no account reports each test as skipped. Phase 20 runs these tests against a real SES account.
- The use cases of `EmailClientTestsBase`, run by `ResendEmailClientUnitTests` with the fake HTTP handler as the driver.
- Tests unique to Resend: the JSON of the request, with and without the html body and the copies. The three headers. One data-driven row for each HTTP status and error name, and for each exception. The Critical log of an API key error, with no address in it. The rows of the health check. The sender address rule.
- The options tests of `ResendOptions`. `ApiKey` gets null, empty, only whitespace, and a value. `SenderEmail` gets null, empty, only whitespace, a value with no `@`, a value, and a value with `<` and `>`. `SenderName` gets the lengths 99, 100, and 101.
- `UseResend` alone registers all parts, the options bind from the section `MsgHatch:Resend`, a value from code wins, and a missing `ApiKey` or `SenderEmail` stops the start.
- The Resend integration tests, against a real Resend account: an email with accented letters and a sender name with accented letters give the id of Resend, a second send with the same message id gives the id of the first send, a wrong API key gives `Errors.Unavailable` for a send and for the health check, and `CheckHealthAsync` gives null. A run with no API key reports each test as skipped.
- The email channel from the event to the email client, in `MsgHatch.Email.Tests.Unit`: one host with both roles, the in-memory stores, the test templates, an email registration, and an `IEmailClient` substitute. After `ProcessAsync` of an event, `DispatchPendingAsync` sends each rendered email through the email client (section 4.8, steps 1 to 7).

Commits:
1. "Add the email transport and the email client contract"
2. "Add the Amazon SES email client"
3. "Add UseAmazonSes with the sender address as a string"
4. "Add the Amazon SES integration tests"
5. "Add the Resend email client"
6. "Add the Resend integration tests"
7. "Test the email channel from the event to the email client"

Done when: the build has no errors and no warnings, all tests pass, and the Resend integration tests pass with a Resend account in `appsettings.Local.json`. With no SES account, the SES integration tests are skipped. Phase 20 runs them against a real account.

### Phase 5: SignalR channel

Goal: real-time UI updates, composed by the event consumer and sent by the SignalR publisher.

1. Add `src/MsgHatch.SignalR` with `SignalRChannel`, `SignalRChannelSettings`, `SignalRChannelSettingsValidator`, `ISignalREnvelope`, `SignalREnvelope<TPayload>` (D135), the SignalR composer, `SignalRTransport<THub> : ITransport where THub : Hub`, `UseSignalR<THub>`, and `PayloadBuilder<TEvent, TPayload>.AsSignalR` (D136). `UseSignalR` and the first `AsSignalR` register the channel with `AddChannelType`, so that a publisher host with no message type binds `MsgHatch:ChannelDown:SignalR` and `MsgHatch:TestDelivery:SignalR`. The settings validator accepts each `SignalRChannelSettings` value, because the subscription manager checks the language (section 4.17), and rejects the settings of another channel. Add `tests/MsgHatch.SignalR.Tests.Unit` with `SignalRTransportUnitTests`, a subclass of `TransportTestsBase`.
2. The composer calls the payload loader of its payload registration, and puts each payload into a `SignalREnvelope<TPayload>` (D17, D135).
3. The transport sends `ISignalREnvelope.Payload` of `OutgoingMessage.Content` with the message type name as the method name:
   - For a user target, to `Clients.User(SignalRUsers.ForUser(tenant, user))`, with the tenant of the outgoing message. The text is the user id with no tenant, and `{TenantId}:{UserId}` with a tenant. The host's `IUserIdProvider` must give the same text for each connection (D114).
   - For a company target, to `Clients.Group(SignalRGroups.ForCompany(tenant, company))`. The group name is `msghatch:company:{CompanyId}` with no tenant, and `msghatch:{TenantId}:company:{CompanyId}` with a tenant. The host's hub adds each connection to the group of the company of its user, for example in `OnConnectedAsync`.
   - An id can contain `:`, so in each id of a user name or a group name, `%` becomes `%25` and `:` becomes `%3A`. Without this rule, the tenant `a:b` with the user `c` and the tenant `a` with the user `b:c` get the same user name `a:b:c`. Then one tenant gets the notifications of the other tenant. An id with no `:` and no `%` keeps the text of the two bullets above.
   - The transport returns a receipt with no provider id. SignalR has no delivery guarantee, so "sent" means that SignalR accepted the message.
   - The transport converts each exception into an `Error`, and does not throw. A cancelled token gives `Errors.OperationCancelled`. `JsonException` and `NotSupportedException`, which a hub protocol throws for a payload that it cannot serialize, give `Errors.Rejected`. Each other exception gives `Errors.Unavailable`, because a backplane or Azure SignalR throws its own exception types for an outage, for example `RedisConnectionException`. The error message names only the exception type. Content that is not an `ISignalREnvelope`, and a target with an invalid id or kind, give `Errors.ValidationFailed`.
4. With a `redirectTo` value, the transport sends to the SignalR group `redirectTo` in place of the target.

Tests:
- The use cases of `TransportTestsBase`, run by `SignalRTransportUnitTests`.
- The transport calls `Clients.User` and `Clients.Group` with the names of item 3, with and without a tenant, each with the method name, on an `IHubContext<THub>` substitute.
- `SignalRUsers` and `SignalRGroups` give the names of item 3, as rows of one data-driven test each, also for ids with `:` and `%`.
- One data-driven row for each exception class checks the `ErrorType` code. Content of another type and an invalid target give `Errors.ValidationFailed`, and the transport sends nothing. `CheckHealthAsync` returns null.
- The SignalR composer calls the payload loader one time with all routes. It gives one envelope with the payload of each route, in the order of the routes. A loader error and a payload count that is not the route count are the outer error. A null payload fails only its route.
- The settings validator accepts each `SignalRChannelSettings` value, also an unknown language, and rejects the settings of another channel.
- `AsSignalR` adds the content type `SignalR:{name}` to the registry. With no retry configuration, a SignalR message gets 3 tries and an `ExpiresAtUtc` 5 minutes after the fake time (D94).
- With a `redirectTo` value, the transport sends to that group.
- `UseSignalR<THub>` alone registers one `ITransport` for the SignalR channel, for each payload type, and `IHubContext<THub>`, and passes the startup validation. A publisher host with only `UseSignalR` applies the section `MsgHatch:TestDelivery:SignalR`.
- Golden file: a version 1 sample of an outgoing SignalR message deserializes with the content type of a SignalR registration, and gives the envelope with its payload (section 4.13).

Commits:
1. "Add the SignalR channel"
2. "Add the golden file of the SignalR envelope"

Done when: the build has no errors and no warnings, and all tests pass.

### Phase 6: broker channel with Wolverine

Goal: broker messages, composed by the event consumer and sent by the broker publisher through Wolverine (D134). A message type can send its domain event unchanged, as its own payload (D139).

1. Add `src/MsgHatch.Broker` with `BrokerChannel`, `BrokerChannelSettings`, `BrokerChannelSettingsValidator`, `IBrokerEnvelope`, `BrokerEnvelope<TPayload>`, the broker composer, `BrokerPublish`, `IBrokerClient`, `BrokerClientLoggingWrapper`, `BrokerTransport : ITransport`, `UseBrokerClient<TClient>` with its factory overload, and `PayloadBuilder<TEvent, TPayload>.AsBroker` (D136). `UseBrokerClient` and the first `AsBroker` register the channel with `AddChannelType`, so that a publisher host with no message type binds `MsgHatch:ChannelDown:Broker` and `MsgHatch:TestDelivery:Broker`. The settings validator rejects a header with an empty name or a name of only whitespace, and a header name that starts with `msghatch-` with no difference of case, because the library uses these names. Add `tests/MsgHatch.Broker.Tests.Unit` with `BrokerTransportUnitTests`, a subclass of `TransportTestsBase`, and the contract base class `BrokerClientTestsBase<TClient>` with `IBrokerClientTestDriver` in its `Contracts/` folder.
2. The composer calls the payload loader of its payload registration. The broker transport builds the headers: the headers of the channel settings, `msghatch-id` with the outgoing message id, `msghatch-tenant` for a message of a tenant, `msghatch-test: true` for a test message, and `msghatch-redirect` with the `redirectTo` value. Then it calls `IBrokerClient.PublishAsync` (section 4.6). So each client only maps these values to its library, and a receiver can find duplicates by `msghatch-id`.
3. Add `src/MsgHatch.Broker.Wolverine` with `WolverineBrokerClient : IBrokerClient` and `UseWolverineBroker` (section 4.7). Add `tests/MsgHatch.Broker.Wolverine.Tests.Unit` with `WolverineBrokerClientUnitTests`, a subclass of `BrokerClientTestsBase`:
   - The client calls `IMessageBus.SendAsync` with the payload and a `DeliveryOptions` with the headers and the tenant id. It returns a receipt with no provider id. A payload type with no Wolverine route gives the permanent `Errors.NotFound`, because the host has no publish rule and no handler for the type. `PublishAsync` drops such a message with no error, and MsgHatch then records `Succeeded`.
   - First check that `PublishAsync` with a payload of the static type `object` routes by the run-time type of the payload, in the pinned version. If it does not, the client calls the generic method through one cached delegate for each payload type. Result for 6.61.0: `PublishAsync` and `SendAsync` route by the run-time type, so the client calls `SendAsync<object>`.
   - First check which headers Wolverine uses for the trace context, and add the result to the checked facts of section 4.21. Result for 6.61.0: `parent-id`.
   - Wolverine registers `IMessageBus` as a scoped service, and the client is a singleton. So `UseWolverineBroker` gives the client a new `MessageBus` on the `IWolverineRuntime` of the host for each publish. A token that is cancelled before the publish publishes nothing.
   - The client converts each exception into an `Error`, and does not throw. An exception that a retry cannot fix gives the permanent `Errors.Rejected`: `SendRejectedException`, `MessageTooLargeException`, `WolverineSerializationException`, `JsonException`, and `NotSupportedException`. So the outbox does not retry them. `CheckHealthAsync` returns null, because Wolverine has no general health check of a transport.
   - A receipt means that the broker accepted the message only with the Wolverine setup of D140: `SendInline()` on the route, `Durability.UseSyncRetryBlock = true`, and the publisher confirms of the transport. The XML documentation of `UseWolverineBroker` gives this setup.
4. Add the startup validation rule of `UseWolverineBroker` (section 4.7). It also fails when `Durability.UseSyncRetryBlock` of Wolverine is false (D140).
5. Add `MessageBuilder<TEvent>.WithEventPayload` and the internal `EventPayloadLoader<TEvent> : IPayloadLoader<TEvent, TEvent>` to `src/MsgHatch.Domain` (D139). `WithEventPayload` registers the loader with `UsePayloadLoader`. The loader returns the event of the received message for each route, as one instance.
6. Add `tests/MsgHatch.Broker.Wolverine.Tests.Integration` with `WolverineBrokerClientIntegTests`, against a RabbitMQ broker with the setup of D140. The broker URI comes from `appsettings.Local.json`, which git ignores, and each test is skipped with no URI.
7. Add `IExceptionClassifier<TClient>`, the extension method `ExceptionClassifiers.Classify`, and `MsgHatchBuilder.AddExceptionClassifier<TClient, TClassifier>` to `src/MsgHatch.Domain` (D141). The SES client, the Resend client, the Wolverine client, and the SignalR transport get their classifiers through an optional constructor parameter, and ask them after the cancellation check and before their built-in mapping.

Checked facts (2026-10-31) behind D134. The phase reads each source again for the pinned version:

| Fact | Source |
|---|---|
| Wolverine has the MIT license. The package is `WolverineFx`. | [Wolverine comparison](https://medium.com/@babayevqocheli/wolverine-for-net-microservices-the-best-masstransit-alternative-571f9ef08fa2), [NuGet](https://nuget.org/packages/WolverineFx/1.10.0) |
| Wolverine has transports for RabbitMQ, Azure Service Bus, Kafka, MQTT, NATS, Pulsar, Redis, Amazon SQS and SNS, and GCP Pub/Sub. | [JasperFx](https://jasperfx.net/news/one-application-many-brokers-wolverine-multi-transport-multi-tenancy) |
| `IMessageBus.PublishAsync` takes `DeliveryOptions` with headers and a `TenantId` for one message. | [Message bus](https://github.com/jasperfx/wolverine/blob/main/docs/guide/messaging/message-bus.md) |
| Wolverine has local in-process queues, and by default it routes a message type to a local queue when the application has a handler for it. | [Local queues](https://github.com/jasperfx/wolverine/blob/main/docs/guide/messaging/transports/local.md) |
| MassTransit 9 and later need a commercial license. MassTransit 8 stays under Apache-2.0, with support until 2026-12-31. | [Massient](https://massient.com/) |
| Rebus has the MIT license. | [Rebus on NuGet](https://www-0.nuget.org/packages/Rebus.AwsSnsAndSqs/6.0.8/License) |
| `AWSSDK.SimpleNotificationService` has the Apache-2.0 license. | [NuGet license](https://www.nuget.org/packages/AWSSDK.SimpleNotificationService/4.0.2.19/license) |
| SNS sends at most 10 message attributes to an SQS subscription with raw message delivery, and discards a message with more there. The attributes count to the message size, which is 256 KiB by default. | [SNS message attributes](https://docs.aws.amazon.com/sns/latest/dg/sns-message-attributes.html), [Publishing an SNS message](https://docs.aws.amazon.com/sns/latest/dg/sns-publishing.html) |
| `Azure.Messaging.ServiceBus` has the MIT license. | [NuGet](https://www.nuget.org/packages/Azure.Messaging.ServiceBus) |
| `RabbitMQ.Client` has the dual license Apache-2.0 or MPL-2.0. The license rule of section 5.5 allows it through Apache-2.0. | [Third-party licenses of NServiceBus](https://docs.particular.net/platform/third-party-licenses) |
| `Confluent.Kafka` has the Apache-2.0 license. Not read on its NuGet page: its phase checks the page. | [Package scan](https://secure.software/nuget/packages/Confluent.Kafka/dependencies/2.10.1), [Confluent .NET client](https://docs.confluent.io/clients-confluent-kafka-dotnet/current/overview.html) |
| SlimMessageBus has the Apache-2.0 license, and is a light message bus interface with transport plugins. | [SlimMessageBus](https://github.com/zarusz/SlimMessageBus) |
| Brighter (`Paramore.Brighter`) has the MIT license, and stores the messages for its external bus in its own outbox. | [NuGet](https://www.nuget.org/packages/paramore.brighter/), [Brighter outbox](https://github.com/BrighterCommand/Docs/blob/master/contents/BrighterOutboxSupport.md) |
| Checked 2026-11-03: `WolverineFx` 6.61.0 has the MIT license. Its dependencies `JasperFx`, `JasperFx.Events`, `JasperFx.SourceGenerator`, and `Cronos` have MIT, and `NewId` 4.0.1 has Apache-2.0. | The nuspec of each package on nuget.org |
| Checked 2026-11-03 for 6.61.0: `PublishAsync<T>` and `SendAsync<T>` route by `message.GetType()`, also for a payload of the static type `object`. A run with a local handler confirmed it for each method. With no route for the payload type, `PublishAsync` sends nothing, and returns with no error. `SendAsync` throws `IndeterminateRoutesException` for such a type, and a run confirmed it. With a route, `SendAsync` sends the same envelopes as `PublishAsync`, because `MessageRouter.RouteForSend` calls `RouteForPublish`. The run with `SendAsync` gave the headers and the tenant id of `DeliveryOptions` to the handler. | [MessageBus.cs](https://github.com/jasperfx/wolverine/blob/29806dd8a8180d165878a6dcb8f096abd782dc84/src/Wolverine/Runtime/MessageBus.cs), [MessageRouter.cs](https://github.com/jasperfx/wolverine/blob/29806dd8a8180d165878a6dcb8f096abd782dc84/src/Wolverine/Runtime/Routing/MessageRouter.cs), [EmptyMessageRouter.cs](https://github.com/jasperfx/wolverine/blob/29806dd8a8180d165878a6dcb8f096abd782dc84/src/Wolverine/Runtime/Routing/EmptyMessageRouter.cs) |
| Checked 2026-11-03 for 6.61.0: Wolverine registers `IMessageBus` as a scoped service. Its documentation tells a singleton to build `new MessageBus(runtime)` from `IWolverineRuntime`. | [HostBuilderExtensions.cs](https://github.com/jasperfx/wolverine/blob/29806dd8a8180d165878a6dcb8f096abd782dc84/src/Wolverine/HostBuilderExtensions.cs), [Message bus](https://github.com/jasperfx/wolverine/blob/29806dd8a8180d165878a6dcb8f096abd782dc84/docs/guide/messaging/message-bus.md) |
| Checked 2026-11-03 for 6.61.0, with a transport whose sender fails: the default endpoint mode is `BufferedInMemory`, and a buffered send returns before the transport sends. An inline send with the default retry block returns with no exception after the first failed send. Wolverine then tries 3 more times in the background, and drops the message. With `Durability.UseSyncRetryBlock = true`, an inline send waits, and throws after 4 failed sends. A `SendRejectedException` of the transport throws at once in inline mode. | [Endpoint.cs](https://github.com/jasperfx/wolverine/blob/29806dd8a8180d165878a6dcb8f096abd782dc84/src/Wolverine/Configuration/Endpoint.cs), [BufferedSendingAgent.cs](https://github.com/jasperfx/wolverine/blob/29806dd8a8180d165878a6dcb8f096abd782dc84/src/Wolverine/Transports/Sending/BufferedSendingAgent.cs), [InlineSendingAgent.cs](https://github.com/jasperfx/wolverine/blob/29806dd8a8180d165878a6dcb8f096abd782dc84/src/Wolverine/Transports/Sending/InlineSendingAgent.cs), [DurabilitySettings.cs](https://github.com/jasperfx/wolverine/blob/29806dd8a8180d165878a6dcb8f096abd782dc84/src/Wolverine/DurabilitySettings.cs) |
| Checked 2026-11-03 for `WolverineFx.RabbitMQ` 6.61.0, with a RabbitMQ 4.3 broker: the publisher confirms are off by default. With `PublisherConfirmationsEnabled` and `PublisherConfirmationTrackingEnabled`, `BasicPublishAsync` returns only after the confirm of the broker. A publish to an exchange that does not exist then throws. Wolverine sets `mandatory` only in the mode `ServerlessWithOutbox`. So the broker confirms a message to a queue that does not exist, and drops it. | [WolverineRabbitMqChannelOptions.cs](https://github.com/jasperfx/wolverine/blob/29806dd8a8180d165878a6dcb8f096abd782dc84/src/Transports/RabbitMQ/Wolverine.RabbitMQ/WolverineRabbitMqChannelOptions.cs), [ConnectionMonitor.cs](https://github.com/jasperfx/wolverine/blob/29806dd8a8180d165878a6dcb8f096abd782dc84/src/Transports/RabbitMQ/Wolverine.RabbitMQ/Internal/ConnectionMonitor.cs), [RabbitMqSender.cs](https://github.com/jasperfx/wolverine/blob/29806dd8a8180d165878a6dcb8f096abd782dc84/src/Transports/RabbitMQ/Wolverine.RabbitMQ/Internal/RabbitMqSender.cs) |
| Checked 2026-11-03 for 6.61.0: in inline mode, a transport that refuses a message throws `SendRejectedException`, and Wolverine does not retry it. `MessageTooLargeException` states that a retry cannot change the size of the message. The `SqsMessageTooLargeException` of the SQS package does not derive from it. `Envelope` wraps each failure of the serializer in `WolverineSerializationException`. `QueueDoesNotExistException` is only logged by the buffered agent, and never thrown to a caller. With `TelemetryEnabled`, which is the default of an endpoint, the inline agent ignores a `NotSupportedException` of the sender, so the send returns as a success. | [InlineSendingAgent.cs](https://github.com/jasperfx/wolverine/blob/29806dd8a8180d165878a6dcb8f096abd782dc84/src/Wolverine/Transports/Sending/InlineSendingAgent.cs), [MessageTooLargeException.cs](https://github.com/jasperfx/wolverine/blob/29806dd8a8180d165878a6dcb8f096abd782dc84/src/Wolverine/Transports/MessageTooLargeException.cs), [Envelope.cs](https://github.com/jasperfx/wolverine/blob/29806dd8a8180d165878a6dcb8f096abd782dc84/src/Wolverine/Envelope.cs), [SendingAgent.cs](https://github.com/jasperfx/wolverine/blob/29806dd8a8180d165878a6dcb8f096abd782dc84/src/Wolverine/Transports/Sending/SendingAgent.cs), [Endpoint.cs](https://github.com/jasperfx/wolverine/blob/29806dd8a8180d165878a6dcb8f096abd782dc84/src/Wolverine/Configuration/Endpoint.cs) |
| Checked 2026-11-03: `WolverineFx.RabbitMQ` 6.61.0 has the MIT license. Its dependency `RabbitMQ.Client` 7.2.2 has Apache-2.0 OR MPL-2.0. | The nuspec of each package on nuget.org |
| Checked 2026-11-03 for 6.61.0: a Wolverine host in `TypeLoadMode.Dynamic`, the default, does not start without `WolverineFx.RuntimeCompilation`. A host with no handler starts in `TypeLoadMode.Static` with no runtime compiler. | [WolverineRuntime.HostService.cs](https://github.com/jasperfx/wolverine/blob/29806dd8a8180d165878a6dcb8f096abd782dc84/src/Wolverine/Runtime/WolverineRuntime.HostService.cs) |
| CAP is an event bus with its own outbox. Its project has the MIT license. The license page of the core package `DotNetCore.CAP` was not read. | [CAP project](https://awesome.ecosyste.ms/projects/github.com%2Fdotnetcore%2Fcap) |

Tests:
- The use cases of `TransportTestsBase`, run by `BrokerTransportUnitTests` with an `IBrokerClient` substitute as the driver.
- The broker transport gives the headers of item 2 to the client: with and without a tenant, for a test message, and with a `redirectTo` value. A header of the library wins over a header of the settings with the same name. Two payload types go through the same transport.
- The broker composer calls the payload loader one time with all routes. It gives one envelope with the payload and the settings headers of each route, in the order of the routes. A loader error and a payload count that is not the route count are the outer error. A null payload fails only its route.
- With an `ActivityListener`, the client calls `SendAsync` while the `send` span is `Activity.Current` (section 4.21).
- The use cases of `BrokerClientTestsBase`, run by `WolverineBrokerClientUnitTests` with an `IMessageBus` substitute as the driver: the payload with its run-time type, the headers, the tenant id, and an exception that becomes an `Error`.
- Tests unique to Wolverine: one data-driven row for each exception class checks the `ErrorType` code. A payload type with no Wolverine route gives `Errors.NotFound`. A cancelled token publishes nothing, and a token that is cancelled during the publish gives `Errors.OperationCancelled`. `CheckHealthAsync` returns null.
- `AsBroker` adds the content type `Broker:{name}` to the registry. With no retry configuration, a broker message has no `ExpiresAtUtc` (D94).
- The settings validator rejects an empty header name, a name of only whitespace, and the names `msghatch-x` and `MsgHatch-X`, and accepts `x-source`.
- The standard logging wrapper tests for the broker client wrapper.
- `UseBrokerClient<TClient>` alone registers the client and one `ITransport` for the broker channel. A publisher host with only `UseBrokerClient` applies the section `MsgHatch:TestDelivery:Broker`.
- `UseWolverineBroker` alone registers the `IBrokerClient` and one `ITransport` for the broker channel. It publishes through a `MessageBus` on the `IWolverineRuntime` of the host. With no `IWolverineRuntime`, the startup validation fails. With `Durability.UseSyncRetryBlock` false, it fails too (D140).
- A real Wolverine runtime with a fake transport in memory: the payload goes through the route of its run-time type. The envelope has the headers, the tenant id, and the id of `Activity.Current` as `ParentId`. A payload type with no route gives `Errors.NotFound`. A transport that refuses the message gives `Errors.Rejected`. A `NotSupportedException` of the transport gives a receipt for a lost message, because Wolverine ignores it.
- One data-driven row for each send mode of Wolverine records the result when the broker does not accept the message. Inline with the sync retry block gives an error, and gives a receipt after a later try that succeeds. Buffered, and inline with the default retry block, give a receipt for a lost message.
- The RabbitMQ integration tests, against a real broker with the setup of D140. A route to a queue gives a receipt, and the queue holds the message with its `msghatch-id` header. A route to an exchange that does not exist gives `Errors.Unavailable`. A route to a queue that does not exist gives a receipt for a message that the broker drops. A run with no broker URI reports each test as skipped.
- The exception classifiers (D141). `Classify` gives the first result that is not null, in the order of the classifiers, and null with no classifier. `AddExceptionClassifier` registers two classifiers of one client in their order, registers the same classifier type one time, and does not give the classifier of one client to another client.
- For each of the SES client, the Resend client, the Wolverine client, and the SignalR transport: a classifier result wins over the built-in mapping, a cancelled token gives `Errors.OperationCancelled` also with a classifier, and the setup method of the package gives the registered classifiers to the client.
- With `WithEventPayload`, the resolved `IPayloadLoader<TEvent, TEvent>` returns the event of the received message for each route, as one instance. Its composers get one loader instance in one DI scope.
- `WithEventPayload` and a `WithPayload` call with an own loader for the event type fail the startup validation (D135).
- A broker message of `WithEventPayload` carries the domain event as its payload, from the event to the broker client.

Commits:
1. "Add the broker channel and the broker client contract"
2. "Add the Wolverine broker client"
3. "Add the event as its own payload"

Done when: the build has no errors and no warnings, and all tests pass.

### Phase 7: JSON file stores

Goal: durable inbox and outbox stores with no database (D26).

1. Add `src/MsgHatch.Data.FileSystem` with `FileStoreOptions` and its validator, `FileSystemInboxStore` and `FileSystemOutboxStore` with their two parts (section 4.5), and `UseFileStores`. Add `tests/MsgHatch.Data.FileSystem.Tests.Unit` with the subclasses `FileSystemInboxStoreUnitTests` and `FileSystemOutboxStoreUnitTests`. The two stores share one internal folder helper:
   - A received message is the file `{status}/{nextTryAtUtc:yyyyMMddHHmmssfff}_{sequence:D10}_{id}.json`, written with `MsgHatchJson`. A received message of a tenant has the name of its tenant after its id in the file name, so two tenants can give the same id. The name is the tenant id escaped with `Uri.EscapeDataString`, with each capital letter A to Z as `^` and the small letter, because Windows and macOS ignore the case of a name, but a tenant id is case-sensitive. An outgoing message is the file `{channel}/{status}/{nextTryAtUtc:yyyyMMddHHmmssfff}_{sequence:D10}_{id}.json`, so each channel has its own folder (D104). The status folder is `pending`, `claimed`, `done`, or `failed`. The time prefix lets a claim sort the files by name, without a read of each file. The tenant is in the JSON of the message.
   - The sequence counts the files that one store instance adds with the same time prefix, and starts at 0 for each new time prefix (owner decision). So a sort by name keeps the insert order of the messages with the same due time, which the contract tests expect. A file keeps its sequence when its time prefix changes. Two processes on one folder can give the same sequence, and the id then sets the order.
   - The time prefix rounds the due time up to the next millisecond, so a claim never takes a file before its `NextTryAtUtc`.
   - `AddAsync` writes the file into a temporary file first. Then it creates the marker file `ids/{tenantFolder}/{id}` with `FileMode.CreateNew`, and a rename gives the file its name. If the marker exists, the store deletes the temporary file and ignores the message. The marker is under `{RootPath}/inbox`, `{RootPath}/outbox`, or their test folders, and `{tenantFolder}` is `no-tenant` or `tenants/{tenant name}`. The store has the comment `ponytail: a crash between the marker and the rename loses the message, use a database store when a crash must not lose one`.
   - `ClaimDueAsync` moves each due file from `pending` to `claimed` with `File.Move`, with the lease end as its new time prefix, and writes the lease end into the file as `NextTryAtUtc` and `LeaseUntilUtc` (D103). The first dispatcher that moves a file wins, and the others skip that file. A file in `claimed` whose time prefix is at or before now has an ended lease, so the claim takes it again in the same way. `NextDueAtUtc` is the earliest time prefix in `pending` and in `claimed`, so it includes the lease ends.
   - The claims of one store instance take turns with a lock. On Windows, `File.Move` opens the source and renames through that handle. A claimer that opened the file just before the rename of the winner then renames it to the same name, and both claimers get the file (checked fact below). Between processes on Windows this stays possible, and the claim has the comment `ponytail: Windows renames through a handle, so two processes can rarely claim one file in the same lease, use a database store for exact claims`.
   - A claimed file that the code cannot read stays out of the result. A transient error, for example a newer version (`Errors.UnsupportedVersion`), keeps it in `claimed`, so a newer instance reads it after the lease (section 4.13). A permanent error, for example invalid JSON (`Errors.SerializationFailed`), moves it unchanged to `failed`. A file name with no valid time prefix is skipped.
   - A file system failure gives `Errors.Unavailable`, and a `down.json` with invalid JSON gives `Errors.SerializationFailed`. So the stores return an error, and do not throw.
   - The down state of a channel is the file `{channel}/down.json` under `{RootPath}/outbox`, with the `ChannelDown` in camelCase, the channel as its name, and the reason as a string. `SetChannelDownAsync` with the reason `Errors` creates it with `FileMode.CreateNew`, so the first loop wins. The other changes of the down state open the file with `FileShare.None` while they read and write it. `SetChannelUpAsync` deletes the file after it closes it. `TryStartChannelCheckAsync` returns false when it cannot open the file, because another caller holds it.
   - Each store has the property `RootPath`, so that a test or a second store instance can find the folder.
   - `RecordTryAsync` reads the file, and changes nothing when its `TryCount` is not the try number minus 1. Else it adds the try to the `tries` array and writes the new delivery state into a temporary file. Then it replaces the old file with `File.Move`, in the folder of the new status.
   - The tenant store of a key reads the tenant from the JSON of each message, and skips the messages of the other tenants.
   - The stores have the comment `ponytail: rename-based claims suit one machine or a shared folder with atomic rename, use a database store for more throughput`.
2. Make the inbox upgrade check the version before the CLR type, as the outbox upgrade does (D25). From phase 1, the inbox checks the CLR type first, so a newer version of the current type counts as current.
3. First decide the expiry of a received message, and record the decision in the design. `DeliveryState.ExpiresAtUtc` and the retry options `Inbox` have an expiry, but the inbox processor does not read it (section 4.8). Result (D142): the inbox has no expiry of its own. The expiry of an outgoing message counts from the `CreatedAtUtc` of its received message, and the startup validation rejects `MsgHatch:Retry:Inbox:Expiry`.
4. Give `UseInboxStore`, `UseInboxDispatchStore`, `UseOutboxStore`, and `UseOutboxDispatchStore` with a factory an optional `setupMethod`, and give `nameof(UseFileStores)` from `UseFileStores` (owner decision). Before, a second selection of a store named `UseInboxStore` and the other generic methods, because a storage package calls them, and the host code has no such call (D62).

Tests:
- The use cases of `InboxStoreTestsBase` and `OutboxStoreTestsBase` (section 5.5) run on the two file stores, each in its own temporary folder.
- The options tests of `FileStoreOptions`. Configuration binding: a value in the section `MsgHatch:FileStores` reaches `FileStoreOptions`, and a value from the `Action<FileStoreOptions>` of the setup method wins over it.
- One call of `UseFileStores` registers `IInboxStore`, `IOutboxStore`, `IInboxDispatchStore`, and `IOutboxDispatchStore`, each resolved as its logging wrapper around the store of the package. The tenant store of a key and the dispatch store use one store instance.
- Tests unique to the file stores: a permanent error moves the file to the `failed` folder of its channel, and a second store instance on the same folder reads the data of the first one, also the down state.
- More tests unique to the file stores: a test message goes to the test folder. Twenty messages with the same due time are claimed in the order of their add. A file with invalid JSON goes to `failed` in the inbox and in the outbox, and the claim takes the other message. A newer version stays in `claimed`, and its lease end is the next due time. A file whose claimed name exists already is skipped. A message of an unregistered type gives `Errors.SerializationFailed`. A root folder that is a file gives `Errors.Unavailable`. A `down.json` with invalid JSON gives `Errors.SerializationFailed`.
- With no logging, the dispatch stores are the one instance of each file store. With no `RootPath`, the validation of `FileStoreOptions` fails on `RootPath`.
- A second selection of the outbox tenant store names `UseOutboxStore` with no `setupMethod`, and the given name with one. `UseFileStores` after `UseInMemoryStores` names both methods for each of the four store interfaces.
- New use cases of the store base classes (section 5.5), so each store gets them: a finished message is not claimed again after its lease, a message with a next try time is claimed only from that time, two tenant ids that differ only in case stay apart, and a tenant id with special characters goes through an add, a claim, and a completion unchanged.
- More tests unique to the file stores, from a review of the test gaps: a due time 0.5 ms after now is not claimed, and the next due time is the next millisecond. A duplicate add leaves no temporary file. A file name with no valid time prefix stays in `pending`. Twenty messages that fail in the other order with one next try time are claimed in the order of their add. A test message of the outbox goes to `test/outbox`. A newer version in the outbox stays in `claimed`. A `down.json` that another caller holds open gives `Errors.Unavailable` for a claim, and false for `TryStartChannelCheckAsync`.
- A received message with a newer version of the current event type gives `Errors.UnsupportedVersion`, and the pipeline does not run. An old version whose type is the type of the current version runs its upgrade function (D25).
- An event that waited one hour in the inbox, with an expiry of 5 minutes, gives an outgoing message that expires 5 minutes after the accept time (D142). A value in `MsgHatch:Retry:Inbox:Expiry` fails the validation of the inbox retry options.

Checked facts (2026-11-03) for the file stores:

| Fact | Source |
|---|---|
| On Windows, with no lock, two parallel claims of one store instance did not get different messages. `MoveFileEx` opens the source and renames through that handle, so the rename of the loser can follow the file to its new name. In 5 of 5 runs, the in-place write of the lease of the winner failed with `UnauthorizedAccessException` while that handle was open, and the claim gave `Errors.Unavailable`. With a retry of that write, the rename of the loser succeeded as a rename to the same name, and both claims returned the same 5 of 10 messages in 5 of 5 runs. | Runs of `ClaimDueAsync_TwoParallelClaims_GetDifferentMessages` with no lock, and a probe that logged each failed write |

Commits:
1. "Add JSON file stores for the inbox and the outbox"
2. "Check the version first in the inbox upgrade"
3. "Count the time in the inbox against the outgoing expiry"
4. "Name the setup method of a storage package in the selection check"

Done when: the build has no errors and no warnings, and all tests pass.

### Phase 8: SQLite stores

Goal: relational inbox and outbox stores in process (D55).

1. Add `src/MsgHatch.Data.Sqlite` with `SqliteStoreOptions` and its validator, `SqliteInboxStore` and `SqliteOutboxStore` with their two parts, the internal schema helper that runs one time for each connection string, and `UseSqliteStores` (section 4.5). Add `tests/MsgHatch.Data.Sqlite.Tests.Unit` with the subclasses `SqliteInboxStoreUnitTests` and `SqliteOutboxStoreUnitTests`.
   - A store writes the whole message with `MsgHatchJson`, and `json_extract` puts the event or the envelope, the route trace, and its `$type` into the columns `Content`, `Trace`, and `TraceType`. The claim returns each row as one `json_object` document, which `MsgHatchJson` reads (owner decision, D143).
   - Each message table has the counter `Sequence INTEGER PRIMARY KEY`, and its old key is a `UNIQUE` constraint (owner decision, D144). The SQLite documentation says that `VACUUM` can change the `rowid` of a table with no `INTEGER PRIMARY KEY`.
   - The claim reads the `Sequence` of the first due rows in the order `NextTryAtUtc, Sequence`, and then leases these rows by `Sequence` (D144). It uses `Sequence`, because two tenants can store one inbox id, and an `Id IN (...)` also leases the row of the other tenant. SQLite gives the rows of `RETURNING` in an arbitrary order, so the store returns them in the order of the first read.
   - A claimed row that the code cannot read stays out of the result. A transient error, for example a newer version, keeps it pending with the lease end as its next try time (section 4.13). A permanent error, for example invalid JSON, sets its status to `Failed`, ends its lease, and writes `{ErrorName}: {message}` into `LastError`.
   - The tables have no `NOT NULL` constraint, because `INSERT OR IGNORE` also skips a row that breaks one, with no error.
   - A SQLite failure gives `Errors.Unavailable`, and a down row with an invalid value gives `Errors.SerializationFailed`. So the stores return an error, and do not throw.
   - `RecordTryAsync` reads whether the id is stored only when its update changes no row, so a message that is not stored gives `Errors.NotFound`.
   - Each store takes the connection string in its constructor, checks it with `SqliteConnectionStringBuilder`, and has the property `ConnectionString`, so that a test or a second store instance can find the database. The stores use the synchronous API of `Microsoft.Data.Sqlite`, as the file stores do, and do not create the folder of the database file.
   - The indexes of the delivery management (section 4.19) come with phase 15, which adds the members that use them.
2. First check the busy wait of the pinned `Microsoft.Data.Sqlite` version: a command on a locked database tries again until its command timeout ends (section 4.5). Result for 10.0.14: the command tries again until its command timeout ends (checked fact below).

Tests:
- The use cases of `InboxStoreTestsBase` and `OutboxStoreTestsBase` run on the two SQLite stores, each test on its own database file in the temporary folder `msghatch-tests`, with `Default Timeout=5` in its connection string (section 5.5).
- A new use case of `InboxStoreTestsBase` and `OutboxStoreTestsBase` runs on each store: of two due messages, the first added is due later, and the claim takes and returns them in the order of their due time (D144). A review of this phase found that the first SQLite claim returned them in the order of their add.
- The options tests of `SqliteStoreOptions`. A connection string with `{tenant}` fails, because one database for each tenant has its own setup method (D125).
- One call of `UseSqliteStores` registers `IInboxStore`, `IOutboxStore`, `IInboxDispatchStore`, and `IOutboxDispatchStore`, each resolved as its logging wrapper around the store of the package. The tenant store of a key and the dispatch store use one store instance.
- `SqliteOutboxStoreUnitTests` and `SqliteInboxStoreUnitTests`, unique to SQLite:
  - The stores write times as ISO 8601 text and enum values as text, and an empty text for no tenant. The same message id with two tenants gives two inbox rows. The rows of a batch get their `Sequence` numbers in the order of the batch. The down row of a channel has its reason and its times as text.
  - A second store instance on the same database file reads the data of the first one. The connection string comes from the test configuration, bound to `SqliteStoreOptions`.
  - A claim with nothing due takes no write lock: it completes while a second connection holds a write transaction (section 4.5).
  - `RecordTryAsync` with a try number that is already recorded changes no row, and the tries stay one JSON array (D27).
  - A second writer completes after the first writer commits, within the command timeout.
  - A row with invalid JSON in the inbox and in the outbox gets the status `Failed`, and the claim takes the other message. A row with a newer version stays pending, and its lease end is the next due time. A down row with an unknown reason gives `Errors.SerializationFailed`. A database in a folder that does not exist gives `Errors.Unavailable`.
  - The first operation sets the WAL journal and the schema version 1. A claim of `maxCount` rows gives now as the next due time. Twenty messages with the same due time are claimed in the order of their add. A message of an unregistered type gives `Errors.SerializationFailed`, and the outbox adds nothing of its batch.

Checked facts (2026-11-04) for the SQLite stores:

| Fact | Source |
|---|---|
| `Microsoft.Data.Sqlite` 10.0.14, with SQLite 3.53.3, tries a command on a locked database again until the command timeout ends. A new connection has `PRAGMA busy_timeout` 0, so the wait comes from the library. With `Default Timeout=3`, an `INSERT` and a `BeginTransaction(deferred: false)` against a `BEGIN IMMEDIATE` that another connection held failed with `SQLITE_BUSY` (5) after 3.1 seconds. With `CommandTimeout` 1, an `INSERT` failed after 1.1 seconds. When the first writer committed after 1 second, the second `INSERT` and the second `BEGIN IMMEDIATE` completed after 1.1 seconds. In WAL mode, a `SELECT` completed at once while another connection held `BEGIN IMMEDIATE`. Each of 3 runs gave these results. | A probe program with two connections on one database file |
| `Microsoft.Data.Sqlite` 10.0.14 and `Microsoft.Data.Sqlite.Core` 10.0.14 have the MIT license. Their dependencies `SQLitePCLRaw.bundle_e_sqlite3`, `SQLitePCLRaw.core`, `SQLitePCLRaw.lib.e_sqlite3`, and `SQLitePCLRaw.provider.e_sqlite3` 2.1.13 have Apache-2.0. | The nuspec of each package |
| In SQLite 3.53.3, `EXPLAIN QUERY PLAN` of the claim query `... WHERE Status = 'Pending' AND NextTryAtUtc <= ? ORDER BY NextTryAtUtc, Sequence LIMIT ?` gives `SEARCH ... USING COVERING INDEX IX_MsgHatchInbox_Due`, with no sort step, and the same for the outbox index with `Channel = ?`. With `CreatedAtUtc` in the `ORDER BY`, the plan adds `USE TEMP B-TREE`. The SQLite documentation says that `VACUUM` can change the `rowid` of a table with no `INTEGER PRIMARY KEY` (D144). | A probe program on the schema of the stores, and `sqlite.org/lang_vacuum.html` and `sqlite.org/rowidtable.html` |

Commits:
1. "Add SQLite stores for the inbox and the outbox"

Done when: the build has no errors and no warnings, and all tests pass.

### Phase 9: subscription router

Goal: the router with subscriptions on three owner levels inside each tenant, with an in-memory subscription store and the management API (D97, D116). The package uses only the public API of the core.

1. Add `src/MsgHatch.Subscriptions` and `tests/MsgHatch.Subscriptions.Tests.Unit`, with the subscription types of section 4.4: `SubscriptionLevel`, `SubscriptionOwner`, `SubscriptionKind`, `RecipientKind`, `SubscriptionRecipients`, `Subscription`, `SubscriptionDraft`, `NotificationScope`, the trace types `TargetSource`, `LanguageSource`, `AddressSource`, `SkipReason`, `SubscriptionSource`, `SkippedSubscription`, `ResolutionTrace`, `OptOutDecision`, and `SubscriptionResolution`, then `UserProfile`, `CompanyProfile`, `SubscriptionQuery`, `MessageTypeQuery`, and `MessageTypeState`.
2. Add `ISubscriptionStore` and `IRecipientDirectory` (section 4.6) as tenant services, with `SubscriptionStoreLoggingWrapper`, `RecipientDirectoryLoggingWrapper`, and the `Log` class of the subscriptions area.
3. Add `SubscriptionResolver`, the public resolution of the routing procedure of section 4.17, step 4. It is public because `ISubscriptionManager` uses it for the applied subscriptions, and because a consumer can use it to preview them.
4. Add `SubscriptionRouter<TEvent>` with the routing procedure of section 4.17, the internal `SubscriptionMessage<TEvent>`, `WithScope`, `UseSubscriptions`, `UseSubscriptionStore`, and `UseRecipientDirectory`, each with its factory overload. `UseSubscriptions` registers `ResolutionTrace` with `AddTraceType` as the trace type `Trace:Subscription` (D98). Add the startup validation rules of the package.
5. Add `InMemorySubscriptionStore` and `UseInMemorySubscriptionStore`. Add the contract base class `SubscriptionStoreTestsBase<TStore>` with `ISubscriptionStoreTestData` in `tests/MsgHatch.Subscriptions.Tests.Unit/Contracts/` (section 5.5), and its subclass `InMemorySubscriptionStoreUnitTests`.
6. Add `ISubscriptionManager`, the internal `SubscriptionManager` (section 4.17), and `SubscriptionManagerLoggingWrapper`. `UseSubscriptions` registers them as tenant services.
7. First give the channel settings a readable language. The resolver takes the language of the channel settings (section 4.17), but `ChannelSettings` had no language member, and `MsgHatch.Subscriptions` does not reference the channel packages. Result (D145): the core interface `ILanguageSettings`, which `EmailChannelSettings` and `SignalRChannelSettings` implement. The owner also decided the static form of `SubscriptionResolver.Resolve` (D146), and an internal `SubscriptionRouter<TEvent>` (D147).

Tests:
- `EmailChannelSettings` and `SignalRChannelSettings` give their language through `ILanguageSettings` (D145).
- `SubscriptionResolver`: one data-driven test with one row for each resolution example R1 to R18 of `docs/subscription-domain.md`. The router tests below run R19. Each row asserts the whole list of effective subscriptions. The rows cover the merge for each channel, the mandatory subscription, the fixed subscriptions for the company and for named users, one fixed delivery for each event, the merge of duplicates, and the skip of a named user of another company.
- `SubscriptionResolver` traces: one data-driven test with one row for each trace example T1 to T8 of the domain document. Each row asserts the whole `ResolutionTrace` or `OptOutDecision`.
- `SubscriptionOwner`, `Subscription`, `SubscriptionRecipients`, and `NotificationScope` keep the rules of section 4.4, with the rows of the examples V1 to V5 of the domain document.
- Subscription router tests. They resolve `INotificationService` from a container built with `AddMsgHatch()`, `UseSubscriptions()`, `UseInMemoryStores()`, and the factory overloads, with substitutes for `ISubscriptionStore` and `IRecipientDirectory`. They use the email, SignalR, and broker channel registrations of phases 3, 5, and 6, with embedded test templates:
  - `ProcessAsync` with a user scope and no subscription for named users calls `IRecipientDirectory.GetUsersAsync` one time, and `ISubscriptionStore.FindForDeliveryAsync` one time with the message type, the companies of the users, and the users. Both calls go to the services of the key of the context tenant.
  - An event of the tenant `t2` calls only the store and the directory of `TenantKey.For(t2)`, also when another tenant has a user with the same id (example R19).
  - `ProcessAsync` with a company scope calls `GetCompanyUsersAsync` only when a channel of the message type has no group delivery.
  - `ProcessAsync` calls `GetCompanyAsync` for a company of a user scope only when a subscription for the company applies: for B with user 1, and not for A with user 1. It calls `GetUsersAsync` a second time, with only the named user 2, for D with user 1.
  - The pipeline examples P1 to P7 of `docs/subscription-domain.md`: each example asserts the whole list of outgoing messages in the in-memory outbox, with their targets, channels, languages, and resolution traces.
  - An `Error` from `FindForDeliveryAsync` or from the directory fails the event.
  - A message type with the subscription router and no `WithScope` fails the startup validation with an `OptionsValidationException`. A message type with its own router and no `WithScope` passes it.
- The use cases of `SubscriptionStoreTestsBase`, run by `InMemorySubscriptionStoreUnitTests`, with the store examples S1 to S13 of `docs/subscription-domain.md`.
- Subscription management tests, with the examples M1 to M22 of `docs/subscription-domain.md`, on the in-memory store and a substitute for `IRecipientDirectory`:
  - `GetChannelsAsync` lists each registered channel with its features.
  - `GetMessageTypesAsync` gives the applied subscriptions with their levels for a user, for a company, and with no filter, and only the message types with a scope function. A user subscription that a fixed subscription hides is not in the result. An opt-out that applies is in the result.
  - Each validation rule of section 4.17 gives `Errors.ValidationFailed`, and the store does not change. A named user of another company is one of these rules, with the company from the directory substitute.
  - Each conflict rule of section 4.17 gives `Errors.Conflict`. A draft that is invalid and also conflicts gives `Errors.ValidationFailed`.
  - A valid `CreateAsync` gives revision 1, a `Guid` version 7 id, and the fake time as `CreatedAtUtc` and `LastModifiedAtUtc`. A valid `UpdateAsync` gives the next revision.
- The standard logging wrapper tests for `SubscriptionStoreLoggingWrapper`, `RecipientDirectoryLoggingWrapper`, and `SubscriptionManagerLoggingWrapper`. No log record contains an email address of a test profile.

Commits:
1. "Give the channel settings a readable language"
2. "Add the subscription model and the recipient directory contract"
3. "Add subscription resolution with merge rules"
4. "Add the subscription router and its setup"
5. "Add the in-memory subscription store and its contract test base class"
6. "Add the subscription management API"

Done when: the build has no errors and no warnings, all tests pass, and the examples P1 to P7 run end to end on the in-memory stores.

### Phase 10: subscription stores

Goal: durable subscription stores in files and in SQLite.

1. Add `src/MsgHatch.Subscriptions.Data.FileSystem` with `FileSystemSubscriptionStore` on the `FileStoreOptions` of `MsgHatch.Data.FileSystem` (section 4.5, D59), and `UseFileSubscriptionStore`. Add `tests/MsgHatch.Subscriptions.Data.FileSystem.Tests.Unit` with `FileSystemSubscriptionStoreUnitTests`.
2. Add `src/MsgHatch.Subscriptions.Data.Sqlite` with `SqliteSubscriptionStore` on the `SqliteStoreOptions` of `MsgHatch.Data.Sqlite` (section 4.5, D59), and `UseSqliteSubscriptionStore`. Add `tests/MsgHatch.Subscriptions.Data.Sqlite.Tests.Unit` with `SqliteSubscriptionStoreUnitTests`.
3. First decide how the subscription data packages share code, and record the decisions in the design. The plan did not settle four choices. Result: `InternalsVisibleTo` from each core data package to its subscription data package (D148), the public `ChannelSettingsJson` in `MsgHatch.Subscriptions` (D149), the core method `ConfigureSharedOptions` for the check of the shared options (D150), and the class fixture `AcmeAndGlobexScenario` for the read group of the store tests (D151).

Tests:
- The use cases of `SubscriptionStoreTestsBase` run on the file store and on the SQLite store, with the store examples S1 to S13. The shared test scenario of section 4 of `docs/subscription-domain.md` is seeded one time as a named scenario, for a group of tests that only read.
- `UseSqliteSubscriptionStore()` with no argument uses the `SqliteStoreOptions` that `UseSqliteStores` sets. A connection string in both `UseSqliteStores` and `UseSqliteSubscriptionStore` fails the startup validation, and the message names both methods (D62).
- `FileSystemSubscriptionStoreUnitTests`: a subscription for the user `"auth0|abc"` is stored under an escaped folder name, and is found again.
- `SqliteSubscriptionStoreUnitTests`:
  - A second default subscription with the same message type, channel, and recipient kind gives `Errors.Conflict`, although the default level has no company and no user.
  - The store and `SqliteOutboxStore` share one database file, and each keeps its own schema version.
- `ChannelSettingsJson` (D149): the settings of each scenario channel go through `Serialize` and `Deserialize` unchanged, with the content type `Settings:{Channel}` and version 1. One data-driven test has a row for each failure: an unregistered channel, settings of another type, a newer version, an unknown content type, a content type that is not a settings type, invalid JSON, and the JSON `null`.
- `ConfigureSharedOptions` (D150): two setup methods with a value in code for one options class fail the startup validation, and the message names both. One setup method passes. A value from code wins over a configuration section that a later setup method binds.
- `FileSystemSubscriptionStoreUnitTests`: a change while another caller holds the lock of the owner folder gives `Errors.Unavailable`.
- More tests, from breaks of the code that showed gaps:
  - `SubscriptionStoreTestsBase`: a mandatory default subscription (#3), an opt-out for all channels (#4), and the whole state after an update with new settings and a new `LastModifiedAtUtc` come back unchanged. `GetAsync` of an unknown or a deleted id gives no error.
  - Both stores: settings of an unregistered channel give `Errors.SerializationFailed`, and the store keeps nothing.
  - `FileSystemSubscriptionStoreUnitTests`: an update with another owner moves the file to the folder of that owner. A file that a person broke gives the error of its row: invalid JSON, the JSON `null`, a missing property, an owner that does not match its level, and an invalid message type name give `Errors.SerializationFailed`. A newer schema version or settings version gives `Errors.UnsupportedVersion`, also for `FindForDeliveryAsync`.
  - `SqliteSubscriptionStoreUnitTests`: a second opt-out for all channels of one owner gives `Errors.Conflict`. The store writes the fields as text, with an empty text for no tenant and no user. A row that a person broke gives the error of its row, and a database in a folder that does not exist gives `Errors.Unavailable`.
  - The setup methods of both stores: a value from code, a value in the configuration section, and no argument after the core setup method each reach the store, and the store resolves as its logging wrapper.

Checked facts (2026-11-04) for the SQLite subscription store:

| Fact | Source |
|---|---|
| With `Microsoft.Data.Sqlite` 10.0.14, `EXPLAIN QUERY PLAN` of the query of `FindForDeliveryAsync` on the seeded scenario gave `SEARCH MsgHatchSubscription USING INDEX IX_MsgHatchSubscription_Delivery (TenantId=? AND MessageType=?)`. After `DROP INDEX IX_MsgHatchSubscription_Delivery`, it gave the same search with `UX_MsgHatchSubscription_Owner`, the unique index of `(TenantId, MessageType, Level, CompanyId, UserId, Channel, Recipients)`. So the second index of the plan adds only write cost, and the table has no second index (section 4.5). | A probe test on the schema of the store, after `ANALYZE` |

Commits:
1. "Record the subscription store decisions in the plan (D148 to D151)"
2. "Configure the shared options of two setup methods in one place"
3. "Add the JSON of the channel settings of a subscription"
4. "Seed the store scenario one time for the read tests"
5. "Add the JSON file subscription store"
6. "Serve the subscription deliveries from the unique index in the plan"
7. "Test the mandatory flag, the opt-out, and the change time in the store contract"
8. "Add the SQLite subscription store"
9. "Test the settings that a subscription store cannot write"
10. "Record the extra tests of phase 10 in the plan"

Done when: the build has no errors and no warnings, and all tests pass.

### Phase 11: caching

Goal: the subscription cache, with HybridCache and FusionCache as backends (D38, D39).

1. Add `ISubscriptionCache`, `ISubscriptionCacheBackend`, `SubscriptionCacheOptions` with `SubscriptionCacheOptionsValidator`, `SubscriptionStoreCachingWrapper`, and `UseSubscriptionCache<TBackend>` with its factory overload to `MsgHatch.Subscriptions` (section 4.15). `UseSubscriptionCache` registers the caching wrapper and `ISubscriptionCache` as tenant services. Add the contract base class `SubscriptionCacheBackendTestsBase<TBackend>` with `ISubscriptionCacheBackendTestData` in `tests/MsgHatch.Subscriptions.Tests.Unit/Contracts/`.
2. Add `src/MsgHatch.Subscriptions.Caching.Hybrid` with `HybridCacheSubscriptionBackend`, its entry type `HybridCacheSubscriptionEntry` (D152), and `UseHybridSubscriptionCache` (sections 4.7 and 4.15). First check the names of the `HybridCacheEntryFlags` values in the package version. Add `tests/MsgHatch.Subscriptions.Caching.Hybrid.Tests.Unit` with `HybridCacheSubscriptionBackendUnitTests`.
3. Add `src/MsgHatch.Subscriptions.Caching.FusionCache` with `FusionCacheSubscriptionBackend` and `UseFusionSubscriptionCache`. The backend gets its cache from `IFusionCacheProvider.GetCache("MsgHatch.Subscriptions")`. Add `tests/MsgHatch.Subscriptions.Caching.FusionCache.Tests.Unit` with `FusionCacheSubscriptionBackendUnitTests`.

Tests:
- Caching wrapper tests, with substitutes for `ISubscriptionStore` and `ISubscriptionCacheBackend`:
  - With a miss for all owners, the wrapper calls the inner `FindForDeliveryAsync` one time with all companies and users, and calls `SetAsync` for the defaults, each company, and each user. An owner with no subscription gets an empty list.
  - With a hit for some owners, the wrapper calls the inner store with only the missing companies and users, and returns all subscriptions whole. With a hit for all owners, the inner store receives no call.
  - The wrappers of two keys give different cache keys and tags for the same company id (D114). A tenant id, a company id, and a user id with `:` are percent-encoded in each key and tag (D153).
  - With the defaults in the cache and a miss for one user, the inner store returns the default subscriptions too. The wrapper ignores these rows, and calls `SetAsync` only for the user.
  - `SetAsync` receives the configured expiration, the tenant tag, and the owner tag. After an `Error` from the inner store, `SetAsync` receives no call.
  - A successful `AddAsync`, `UpdateAsync`, or `DeleteAsync` removes the owner tag of that subscription. A failed one removes nothing.
  - A backend error from `TryGetAsync` counts as a miss. A backend error from `SetAsync` or `RemoveByTagAsync` does not fail the call.
  - `InvalidateAsync` removes the owner tag. `InvalidateAllAsync` removes the tenant tag of its key, and the entries of another tenant stay.
- Wiring: with the cache on, `ISubscriptionStore` resolves to the logging wrapper around the caching wrapper around the implementation.
- The options tests of `SubscriptionCacheOptions`. `KeyPrefix` gets a value with a space and a value with an accented character. Configuration binding: a value in the section `MsgHatch:SubscriptionCache` reaches the options, and a value from the `Action` of the setup method wins over it.
- The use cases of `SubscriptionCacheBackendTestsBase`, run by both backend subclasses, each on a real in-memory cache: a set value with two subscriptions is read back whole, a miss gives null and stores no entry, and a removed tag removes the values of that tag while the values of another tag stay.
- `UseHybridSubscriptionCache` and `UseFusionSubscriptionCache` alone register all parts. `UseFusionSubscriptionCache` does not change the default FusionCache of the host.
- Extra tests that the implementation added:
  - The caching wrapper: `QueryAsync` and `GetAsync` use no cache. A read error before `DeleteAsync` stops the delete, and an unknown id removes no tag. It logs the hits and misses of each call at the Debug level, and each backend error at the Warning level with the tenant.
  - The setup: both orders of `UseSubscriptionStore` and `UseSubscriptionCache` give the same wrapper order. With `EnableLogging` false, the cache stays on. The type overload gives one singleton backend. An invalid `KeyPrefix` fails the startup validation. A second cache selection fails it too, and the message names both methods (D62).
  - The backend contract: an empty list comes back as an empty list, not null. An entry with two tags goes with each of them. An entry with an expiration of 1 minute is in the cache 59 seconds later, and not 61 seconds later. Each test data moves the fake clock of the `MemoryCache` of its library. The FusionCache test data starts that clock at the system time, because FusionCache calculates the end of an entry with the system clock.
  - Each backend: an exception of its cache library gives `Errors.Unavailable`, and a cancellation gives `Errors.OperationCancelled`. `UseHybridSubscriptionCache` keeps a `HybridCache` of the host, and gives its second callback to HybridCache. The second callback of `UseFusionSubscriptionCache` changes only the named FusionCache.

Checked facts (2026-11-04 and 2026-11-05) for the cache packages, with a probe program on `Microsoft.Extensions.Caching.Hybrid` 10.11.0 and `ZiggyCreatures.FusionCache` 2.9.0:

| Fact | Source |
|---|---|
| `HybridCacheEntryFlags` has the values `None`, `DisableLocalCacheRead`, `DisableLocalCacheWrite`, `DisableLocalCache`, `DisableDistributedCacheRead`, `DisableDistributedCacheWrite`, `DisableDistributedCache`, `DisableUnderlyingData`, and `DisableCompression`. | `Enum.GetNames` in the probe |
| `GetOrCreateAsync` with a factory that returns null and the flags `DisableLocalCacheWrite` and `DisableDistributedCacheWrite` stores nothing: a second call runs its factory again. | Probe |
| HybridCache with no distributed cache serializes a value of `IReadOnlyList<Subscription>` or `Subscription[]` in memory. The read fails with `NotSupportedException`, because `ChannelSettings` is abstract. So the plan premise that only a distributed level needs a serializer is false (D152). | Probe |
| A sealed type with `[ImmutableObject(true)]` comes back from HybridCache as the same instance, with no serializer. | Probe |
| HybridCache with only `Expiration` also ends the local entry at that time. | Probe, an entry of 1 second read after 1.5 seconds |
| HybridCache uses the `TimeProvider` of the DI container for the tags. With a `FakeTimeProvider` that does not move, a value set again after `RemoveByTagAsync` stays invalid. A test that sets a value again after a tag removal moves the fake clock. | Probe, with the system clock and with a `FakeTimeProvider` |
| `AddHybridCache` keeps a `HybridCache` that the host registered before it. | Probe |
| HybridCache does not cache a key with the control character U+001F or U+001E. FusionCache caches it. | Probe |
| `AddFusionCache("MsgHatch.Subscriptions")` alone registers no default `IFusionCache`. With the default cache of the host, the two caches do not share entries. FusionCache gives the same instance back with no serializer, and shows a value that is set again after `RemoveByTagAsync`. | Probe |
| Neither library ends an entry by the `TimeProvider` of the DI container: with a `FakeTimeProvider` moved 2 minutes forward, an entry of 1 minute is still in each cache. `FusionCacheOptions` has no clock option. | Probe (2026-11-12) |
| Both libraries keep a local entry in a `MemoryCache`, and `MemoryCacheOptions.Clock` (`ISystemClock`, not obsolete) ends it. HybridCache uses the `IMemoryCache` of DI, and a fake clock at 2030-01-01 works. FusionCache takes its own `MemoryCache` through `WithMemoryCache`, but it calculates the end time with the system clock, so the fake clock must start at the system time. | Probe (2026-11-12): an entry of 1 minute is there after 59 seconds and gone after 61 seconds |

Commits:
1. "Keep the HybridCache entries without a serializer in the plan (D152)"
2. "Percent-encode the ids in the subscription cache keys in the plan (D153)"
3. "Add the subscription caching wrapper and the cache backend contract"
4. "Add the HybridCache subscription cache backend"
5. "Add the FusionCache subscription cache backend"
6. "Record the extra tests of phase 11 in the plan"

Done when: the build has no errors and no warnings, and all tests pass.

### Phase 12: subscription HTTP endpoints

Goal: the HTTP endpoints of the subscription management API (D54).

1. Add `src/MsgHatch.Subscriptions.AspNetCore` with `MapMsgHatchSubscriptions`, `SubscriptionEndpointOptions`, the request and response types, and their `JsonSerializerContext` (section 4.17). It maps each route of section 4.17 except the verification route, which phase 14 adds. Add `tests/MsgHatch.Subscriptions.AspNetCore.Tests.Unit`.

Tests, on a `TestServer` with an `ISubscriptionManager` substitute:
- Each route of section 4.17, except the verification route, calls the matching manager method, with the query filters `messageType`, `companyId`, `userId`, and `level`.
- The query parameter `tenantId` selects the manager of `TenantKey.For(tenantId)`, and a route with no `tenantId` uses the manager of `TenantKey.None`.
- `POST` gives 201 with a `Location` header. `PUT` with an old revision gives 409.
- `Errors.ValidationFailed` gives 400, `Errors.NotFound` gives 404, and `Errors.Conflict` gives 409, each with a `ProblemDetails`.
- The `settings` of an email draft deserialize as `EmailChannelSettings`, and an unknown channel gives 400.
- The `/me` routes take the user id from the signed-in user and the tenant from `CurrentTenant`, and a subscription of another owner gives 404 there.
- More tests, from the decisions D154 to D156 and from breaks of the code that showed gaps:
  - Each route with `tenantId` calls only the manager of that tenant, and each route with no `tenantId` only the manager of `TenantKey.None`. An invalid `tenantId`, `messageType`, `companyId`, `userId`, or `level` gives 400 and calls no manager, also an empty value, a level as a number, and a level in lower case.
  - The response JSON of a channel, a message type state, and a subscription, compared whole. A `PUT` gives the id, the revision, and the draft to the manager. A `DELETE` gives 204, and a manager error gives its problem.
  - A body that is not JSON gives 415 (D156). One data-driven test has a row for each invalid body: invalid JSON, the JSON `null`, an empty body, a missing or invalid message type, kind, or level, an undefined enum number, owner ids that do not match the level, an invalid id or channel name, an unknown channel with settings, settings with no channel, invalid settings JSON, users for recipients other than named users, and an empty named user. A `PUT` with no revision gives 400. Each row calls no manager.
  - The draft rows: the email and SignalR settings, a mandatory company subscription for named users, a company subscription for the company, a default opt-out with the scope users, and an opt-out with the settings `null`, with and without a channel.
  - Settings of a type that the content type registry does not know throw `InvalidOperationException`.
  - The `/me` routes (D154): no `CurrentUser` maps no `/me` route, and `CurrentTenant` with no `CurrentUser` throws `ArgumentException`. A signed-in user with no user id gives 403 on each route and calls no manager. With no `CurrentTenant`, the routes use `TenantKey.None`. The owner fields of a body and the owner filters of a query are ignored. An unknown id and another owner give the same 404 body for a read, an update, and a delete. A manager error other than `Errors.NotFound` stays.

Checked facts (2026-11-12) for the endpoints, with `Microsoft.AspNetCore.TestHost` 10.0.14 and the shared framework `Microsoft.AspNetCore.App` 10:

| Fact | Source |
|---|---|
| `Microsoft.AspNetCore.TestHost` 10.0.14 has the license expression MIT, no package dependency, and only the framework reference `Microsoft.AspNetCore.App`. | The `.nuspec` of the pinned version on nuget.org |
| `MapGet` and `MapPost` with a method that has only an `HttpContext` parameter select the `RequestDelegate` overload, which drops the returned `IResult`. The analyzer rule ASP0016 stops the build. A cast to `Delegate` selects the route handler overload. | Build |
| The string enum converter writes the flags value `Languages \| RichText` of `ChannelFeatures` as `"Languages, RichText"` (D155). | Test of `GET {prefix}/channels` |
| A keyed registration with the exact key `TenantKey.None` or `TenantKey.For(t2)` wins over the `KeyedService.AnyKey` registration of `UseSubscriptions`. So a test replaces the manager of one key. | Tests of the tenant selection |
| A query parameter with an empty value, for example `?companyId=`, binds to a `string?` parameter as an empty text, not as null. | A break that read an empty text as null made 3 rows fail |
| `System.Text.Json` reads the JSON `null` of a `JsonElement?` property as null, not as an element of the kind `Null`. So the endpoints need no check of the kind. | A break that removed that check made no test fail, also the row with `"settings": null` and no channel |
| `RespectNullableAnnotations` changes no result of the request type, because a `null` id or name gives the same 400 through the check of that value. So `SubscriptionEndpointJson` does not set it. | A break that removed the option made no test fail |
| `ReadFromJsonAsync` with the JSON type information of a context with `RespectRequiredConstructorParameters` throws `JsonException` for a missing required property, invalid JSON, and an empty body. | Rows of the invalid body test |
| A `TestServer` gives an exception of an endpoint to the caller of `HttpClient.SendAsync`. | Test of settings of an unregistered type |

Commits:
1. "Record the decisions of the subscription endpoints in the plan (D154 to D156)"
2. "Name the content type registry as a need of the subscription endpoints in the plan"
3. "Add HTTP endpoints for subscription management"
4. "Record the checked facts and the extra tests of phase 12 in the plan"

Done when: the build has no errors and no warnings, and all tests pass.

### Phase 13: example, measurements, and documentation

Goal: the subscription example end to end, the allocation budget, and the store guide.

1. Add `examples/ExampleApp`, a web app:
   - Domain event records and payload records for the message types A to E.
   - The message type F, a password reset email with its own router `PasswordResetRouter` (section 4.6), to show a router with no subscriptions.
   - An example recipient directory on SQLite with `Microsoft.Data.Sqlite`. The table `Users` holds the company, the UI language, and the email address of each user, and the table `Companies` holds the default language and the email address of each company. The ids are `int` values, mapped with `UserId.From` and `CompanyId.From` (D73).
   - The inbox and the outbox with `UseSqliteStores`, and the subscriptions with `UseSqliteSubscriptionStore`, on one database file.
   - The subscription cache on FusionCache in memory.
   - JSON samples of the example event and payload types, with a golden-file test for each sample (section 4.13).
   - Embedded email templates in English and Hungarian.
   - A log email client that writes each email to the log, a SignalR hub, and the subscription endpoints with `MapMsgHatchSubscriptions`, including the `/me` routes. A caller signs in with a JWT bearer token from `dotnet user-jwts` (D158).
   - The broker channel through `UseWolverineBroker`, on a local queue of Wolverine, with a Wolverine handler that writes each broker message to the log. So the example needs no broker server. From Wolverine 6.0, `WolverineFx` has no runtime compiler, so the example references `WolverineFx.RuntimeCompilation`, which compiles the code of the handler at startup in the default `TypeLoadMode.Dynamic`.
   - OpenTelemetry with `AddSource(MsgHatchTelemetry.SourceName)` and `AddMeter(MsgHatchTelemetry.MeterName)`, and the OTLP exporter (D131).
   - `MsgHatchWorker : BackgroundService` starts `RunAsync` for the inbox and the outbox in one process, with the in-process dispatch signal and `EnablePolling` false (D101, D102).
   - At startup, the app writes the users and the companies of the shared test scenario (section 4 of `docs/subscription-domain.md`) into the example directory, and its subscriptions through `ISubscriptionManager`, only when the example directory has no user (D157). Then it accepts one event of each message type A to F, and one event of the type C with the scope company Acme, at each start.
2. Add `tests/ExampleApp.Tests.Unit`, on a temporary SQLite database file for each test class. It checks the parts of the contracts that a substitute cannot check:
   - The contract base class `RecipientDirectoryTestsBase<TDirectory>` with `IRecipientDirectoryTestData`, in `tests/MsgHatch.Subscriptions.Tests.Unit/Contracts/`, and its subclass `ExampleRecipientDirectoryUnitTests`, with the directory examples U1 to U4 of `docs/subscription-domain.md`.
   - The whole subscription example of section 1.1 gives the effective result of section 1.1, through the SQLite stores and the example directory.
   - A change through `ISubscriptionManager` changes the next resolution.
   - Two hosts on one database file, each with its own DI container: an event consumer with no transport, and an email publisher with polling. An event that the first host accepts reaches the log email client of the second host (D101).
   - Two tenants with the same user id `"1"` on the same database file: each user gets only the messages of its own tenant (D114).
   - With the in-memory exporter of OpenTelemetry, one event gives a `process` span and a `send` span with a link to it (D132). The duration histograms have the bucket boundaries of section 4.21.
3. Add `tests/MsgHatch.Domain.Tests.Performance`, `tests/MsgHatch.Email.Tests.Performance`, and `tests/MsgHatch.Subscriptions.Tests.Performance` with BenchmarkDotNet and `MemoryDiagnoser`. Each one is an executable with `OutputType` `Exe`. They have their own minimal store, router, loader, transport, and cache backend classes, because a substitute allocates on each call. They measure:
   - `MsgHatch.Email.Tests.Performance`: template parsing and binding, with and without a cache hit, a template store lookup with a cache hit, and the rendering of one email. A cache hit must allocate 0 bytes.
   - `MsgHatch.Domain.Tests.Performance`: `DeterministicId`, one event with 1, 100, and 10,000 routes from a router that does nothing else, on the in-memory stores, `RunAsync` and `DispatchPendingAsync` each with a transport that does nothing, and a call through a logging wrapper with Debug logging off against the same call with no wrapper.
   - `MsgHatch.Subscriptions.Tests.Performance`: the resolution of one event with 1, 100, and 10,000 users, and a subscription lookup with a cache hit against the same lookup with no cache.
4. Write the measured allocation budget into section 4.11.
5. Write `docs/stores.md` with the file stores and the SQLite stores. For each storage kind, it explains the message format, the publish tries, the claim pattern, the two store parts and the tenant field, and the versioning rules. Phases 18 and 19 add their sections.
6. Update `README.md` and `AGENTS.md` with the commands and the package list.

The implementation also did these items, on the request of the owner or from a measurement:
- The files of the example app are in use-case folders: `Notices` (the message types A to E), `PasswordResets` (F), `Recipients`, `Channels`, and `Startup`. The folder names are plural, because the folder is the namespace. The log methods of the example are `[LoggerMessage]` extension methods of `ILogger`.
- `MsgHatchWorker` runs the inbox loop for the role `Consumer` and the outbox loops for the role `Publisher`, so the same worker serves one process and separate processes.
- The example directory keeps its tables `Companies` and `Users` on the SQLite file of the stores, with a `TenantId` column.
- The fixes of D159: a hit of the email template cache allocates nothing, and a span with no listener builds no name.

Tests that the implementation added:
- `tests/ExampleApp.Tests.Unit` starts in the commit of the example app: the golden files of `EventA` to `EventE`, `PasswordReset`, and `Notice` (the email payloads are not stored, so they have no sample), the startup work with two starts on one file (D157), and the whole web app on a `TestServer`: the 7 emails of the startup events, the `/me` route with a token of the user `"1"` (D158) and with no token (401), and the 2 broker messages of a default broker subscription for D through the Wolverine handler.
- The directory tests seed the scenario for each of their 4 tests, not one time.
- The classes with a `TracerProvider` are in the collection `Telemetry`.
- The test project references `Microsoft.AspNetCore.TestHost`, `MsgHatch.Data.Sqlite.Tests.Unit` for the temporary database files and the fake clock that records its waits, and `MsgHatch.Subscriptions.Tests.Unit` for the contract base class and the scenario.

Checked facts (2026-11-12) for phase 13:

| Fact | Source |
|---|---|
| `OpenTelemetry` 1.21.0 (published 2026-11-11) depends on `System.Diagnostics.DiagnosticSource` 11.0.0 for `net10.0`. 1.20.1 has no package dependency for `net10.0`. So the example pins the OpenTelemetry packages at 1.20.1. | The `.nuspec` of both versions on nuget.org |
| From Wolverine 6.0, `WolverineFx` has no runtime compiler. A handler in the default `TypeLoadMode.Dynamic` needs `WolverineFx.RuntimeCompilation` 6.61.0, which brings `JasperFx.RuntimeCompiler` 5.0.1 and Roslyn 5.0.0. | The Wolverine documentation of the code generation, and a break with no package that made the broker test fail |
| Wolverine 6.61.0 routes a message type with a local handler to a local queue by convention. An explicit `ToLocalQueue` route changes no result. | A break that removed the route made no test fail |
| `AddJwtBearer()` with no argument reads `Authentication:Schemes:Bearer`: `ValidIssuer`, `ValidAudiences`, and `SigningKeys` with `Issuer` and a base64 `Value`, the form of `dotnet user-jwts`. The handler maps the claim `sub` to `ClaimTypes.NameIdentifier`. | The test of the `/me` route with a token. A break that read the claim `sub` made it fail. |
| BenchmarkDotNet 0.15.8 counts the allocated bytes with `GC.GetTotalAllocatedBytes`, so a result includes the bytes of all threads. | The assembly references only `GetTotalAllocatedBytes` |
| `DispatchPendingAsync` completes asynchronously. `GetAwaiter().GetResult()` on its pooled `ValueTask` throws `InvalidOperationException`, so the benchmark awaits it. | A benchmark run |
| `AddMsgHatch` binds its options to `IConfiguration`, so a container with no host needs an `IConfiguration`. | The first benchmark run, which failed in each setup |
| `BackgroundService.Dispose` cancels the loops but does not wait for them. `StopAsync` waits. A test that deletes the database file after a worker stops it with `StopAsync`. | The two-host test, which failed to delete its file in a full run |
| On .NET 10 in Release, a lookup of `EmbeddedResourceTemplateStore` with a hit allocates 0 B. | The benchmark of section 4.11 |

The example app was not started with `dotnet run`, because the rules of the phase allow only the unit tests and the benchmarks. The unit tests start it on a `TestServer`, with its startup validation, Wolverine, and the JWT sign-in.

Commits:
1. "Record the decisions of the example app in the plan (D157, D158)"
2. "Name the Wolverine runtime compiler as a package of the example in the plan"
3. "Add the example web app"
4. "Group the files of the example app by use case"
5. "Add example store tests"
6. "Add performance test projects"
7. "Test the broker messages of the example app"
8. "Add the store implementation guide"
9. "Record the decision on the budget breaks in the plan (D159)"
10. "Update README and AGENTS.md"
11. "Allocate nothing on a hit of the email template cache"
12. "Build the span name only for a listener"
13. "Record the measured allocation budget and the checked facts of phase 13 in the plan"

Done when: the build has no errors and no warnings, all tests pass, and the benchmark results are in section 4.11.

### Phase 14: routing verification

Goal: the full routing test of the subscription router (section 4.18).

1. Add `Verification/RoutingVerificationRequest.cs`, `RoutingCheckOutcome.cs`, `RoutingCheck.cs`, `RoutingVerificationReport.cs`, and `IRoutingVerifier.cs` to `MsgHatch.Subscriptions` (sections 4.4 and 4.6).
2. Add `MessageBuilder<TEvent>.WithTestEvent` to `MsgHatch.Subscriptions` (section 4.7).
3. Add the internal `RoutingVerifier` with the procedure of section 4.18, and `RoutingVerifierLoggingWrapper`. `UseSubscriptions` registers them as tenant services. The verifier uses `PreviewAsync` of phase 1 (D100).
4. Add the endpoint `POST {prefix}/verification` to `MsgHatch.Subscriptions.AspNetCore` (section 4.17).
5. In the example app, add a test case for each message type A to E, with the test users Client 1 and Client 3. In the `Development` environment, the app runs the verification at startup with the languages `en` and `hu`, and logs the report.

Tests:
- The verification examples X1 to X7 of `docs/subscription-domain.md`, with the scenario of that document, substitutes for the stores and the directory, and the test channel. Each example asserts the whole list of report rows.
- The standard logging wrapper tests for `RoutingVerifierLoggingWrapper`.
- The endpoint gives 200 with the report, on a `TestServer` with an `IRoutingVerifier` substitute. The query parameter `tenantId` selects the verifier of `TenantKey.For(tenantId)`.
- In `ExampleApp.Tests.Unit`: the verification of the subscription example on the SQLite stores gives no `Failed` row.

Commits:
1. "Record the decisions of the routing verification in the plan (D160 to D163)"
2. "Count the skipped list of an opt-out decision as used in the plan"
3. "Add routing verification types and test events"
4. "Leave the subscriptions of a message type with no test event out of the skipped rows in the plan"
5. "Base the missing template example X4 on the default language fallback in the plan"
6. "Add the routing verifier"
7. "Add the routing verification endpoint"
8. "Add routing verification to the example app"
9. "Record the commits of phase 14 in the plan"

Done when: the build has no errors and no warnings, and all tests pass.

### Phase 15: delivery management

Goal: the API and the HTTP endpoints for a UI of the traffic, the history, and the repairs (section 4.19).

1. Add the members `Cancelled` at the end of `DeliveryStatus` and `PublishOutcome` (D110). The file stores get the status folder `cancelled`.
2. Add the types of section 4.19 in `Management/`: `MessageCursor`, `MessagePage<T>`, `InboxQuery`, `OutboxQuery`, `ReceivedMessageSummary`, `OutgoingMessageSummary`, `OutgoingMessageHistory`, `OutgoingMessageDetail`, `TrafficQuery`, `MessageCount`, `TrafficReport`, `ChannelStatus`, and `DeliveryActionResult`.
3. Add the management members `QueryAsync`, `GetAsync`, `CountAsync`, `RetryAsync`, and `CancelAsync` to the tenant stores `IInboxStore` and `IOutboxStore`. Add `CountAsync` and `PurgeAsync` to `IOutboxDispatchStore`, and `PurgeAsync` to `IInboxDispatchStore`. Add them to the logging wrappers and to the contract base classes (D108, D128, section 5.5).
4. Add the members to the in-memory, file, and SQLite stores, with the indexes of section 4.5. A query or a count of a file store reads each file of the matching folders, with the comment `ponytail: a query reads each file, use a database store for a large outbox`.
5. Add `DeletedMessages`, `IDeliveryManager`, the internal `DeliveryManager` (section 4.19), and `DeliveryManagerLoggingWrapper`. `AddMsgHatch` registers them as tenant services. From this phase on, the tests delete the test data through `IDeliveryManager.DeleteTestDataAsync`.
6. Add `src/MsgHatch.AspNetCore` with `MapMsgHatchDelivery`, `MapMsgHatchDeliveryContent`, the request and response types, and their `JsonSerializerContext` (section 4.19). Add `tests/MsgHatch.AspNetCore.Tests.Unit`.
7. In the example app, map the two route groups, each with its own authorization policy: `DeliveryAdmin` and `DeliveryContent`, each with the role of its name (D165).

Tests:
- The management use cases of `InboxStoreTestsBase` and `OutboxStoreTestsBase` (section 5.5) run on the in-memory, file, and SQLite stores. A count with `IncludeTest` true gives the rows of the real and of the test messages apart (D164). They include the tenant rule that the tenant store of one key does not see the messages of another key.
- A `Cancelled` message is never claimed again, and `RecordTryAsync` keeps its status rules.
- `PurgeAsync` of each dispatch store deletes only the finished messages that finished before the given time, of all tenants, at most `maxCount`, and never a pending message (D128).
- Delivery manager tests, with substitutes for the stores and the dispatch signal, and the test channel:
  - `GetChannelsAsync` gives each registered channel with its down state, its pending counts of real and of test messages, and its oldest due time (D164). It calls `GetDownChannelsAsync` one time and `CountAsync` one time.
  - `PauseChannelAsync` calls `SetChannelDownAsync` with the reason `Operator`, the fake time, and the note. `ResumeChannelAsync` calls `SetChannelUpAsync` with no reason, and notifies the topic of the channel. An unregistered channel gives `Errors.NotFound` for both.
  - Each validation rule of section 4.19 gives `Errors.ValidationFailed`, and the stores receive no call. The rows include `Limit` 0, 1, 500, and 501, `Ids` with 0, 1, 1000, and 1001 ids, a note of 500 and of 501 characters, a bulk action with only `Limit` and `IncludeTest`, a purge with `maxCount` 0, and a pause, a resume, a test data delete, and a purge on the manager of a tenant.
  - A retry over three pages of the query calls `RetryAsync` one time for each page, and returns the sums of the matched and the changed messages.
  - `PurgeAsync` with `maxCount` 100 calls each dispatch store with `maxCount` 100, and returns both counts. `DeleteTestDataAsync` calls both dispatch stores, and returns both counts.
  - With no inbox store, an inbox page is empty, and the inbox counts are empty.
  - A retry of the outbox gives `addedTries` from the retry options of the content type of each message: 3 for a registration with `WithRetry(o => o.MaxTryCount = 3)`, and 8 for another registration on the same page.
  - A retry with changes notifies the topic of each changed channel. A retry with no change notifies nothing.
  - `GetOutgoingMessageAsync` gives the summary, the trace, and the tries, with no envelope. An unknown id, or the id of a message of another tenant, gives `Errors.NotFound`.
  - The standard logging wrapper tests for `DeliveryManagerLoggingWrapper`. A pause, a resume, a retry, and a cancel log at the Information level. No log record contains the address of a test envelope.
- The HTTP endpoints, on a `TestServer` with an `IDeliveryManager` substitute:
  - Each route of section 4.19 calls the matching manager method, with each query parameter, the repeated `ids`, and the cursor text. A page gives `items` and `next`, and the text of `next` reads back as the same `MessageCursor`.
  - The query parameter `tenantId` selects the manager of `TenantKey.For(tenantId)`, and a route with no `tenantId` uses the manager of `TenantKey.None`. The pause, resume, and purge routes with a `tenantId` give 400.
  - `Errors.ValidationFailed` gives 400, and `Errors.NotFound` gives 404, each with a `ProblemDetails`.
  - The content routes exist only in the group of `MapMsgHatchDeliveryContent`. A policy on one group does not apply to the other group.
  - The outgoing content route writes the envelope of a test message with `MsgHatchJson`.
- In `ExampleApp.Tests.Unit`: with the two hosts of phase 13, a pause through the endpoint of the first host stops the email sends of the second host, and a resume starts them again (D106).

Commits:
1. "Record the decisions of the delivery management in the plan (D164 to D167)"
2. "Count the real and the test messages apart in the plan (D164)"
3. "Add cancelled messages"
4. "Add the delivery management types, store members, and purge"
5. "Add delivery management to the in-memory, file, and SQLite stores"
6. "Add the delivery manager"
7. "Add HTTP endpoints for delivery management"
8. "Add delivery management to the example app"
9. "Test the error paths and the response bodies of the delivery management"
10. "Record the commits of phase 15 in the plan"
11. "Record phase 15 as done in README and AGENTS.md"

Commit 4 adds the dispatch store members `CountAsync` and `PurgeAsync` with the in-memory, file, and SQLite stores, and commit 5 adds the tenant store members with the stores. An interface member and its implementations come in one commit, so that each commit builds.

Done when: the build has no errors and no warnings, and all tests pass.

### Phase 16: registry administration

Goal: stored registry settings on top of the code, for an administration UI (section 4.20).

1. Add `ChannelEntry`, `MessageTypeEntry`, `RegistryEntries`, `IRegistryWriter`, and `IRegistrySettingsStore` (sections 4.6 and 4.20), with `RegistryWriterLoggingWrapper` and `RegistrySettingsStoreLoggingWrapper`.
2. Add `RegistryOptions` with its validator, `StoredRegistry` with its snapshot and its `TimeProvider` timer, `UseStoredRegistry`, and `UseRegistrySettingsStore` (sections 4.7 and 4.20). Add the startup validation rule: `UseStoredRegistry` needs a registry settings store.
3. Add the registry checks of the pipeline: the check of a disabled message type in step 2, the skip of a disabled channel in step 3, and `NotificationResult.Skipped` (section 4.8).
4. Add `InMemoryRegistrySettingsStore` to `UseInMemoryStores`, and the registry settings stores of the file and SQLite packages, with the SQLite tables `MsgHatchChannelEntry` and `MsgHatchMessageTypeEntry` (section 4.5). Add the contract base class `RegistrySettingsStoreTestsBase<TStore>` with `IRegistrySettingsStoreTestData` in `tests/MsgHatch.Domain.Tests.Unit/Contracts/`, and its subclasses for the three stores.
5. Add `MapMsgHatchRegistry` to `MsgHatch.AspNetCore` (section 4.20).
6. In the example app, use `UseStoredRegistry`, and map the registry endpoints with an authorization policy.

Tests:
- The use cases of `RegistrySettingsStoreTestsBase`: save a new entry with the revision 1, update it with the stored revision plus 1, a revision that is not the stored revision plus 1 gives `Errors.Conflict`, a delete of an unknown entry succeeds, and the disabled channels round-trip unchanged.
- `StoredRegistry` merges the code descriptors with the entries: an entry wins for each value that it has, `ChannelEntry.DisplayName` replaces the name of the channel, and a channel with no entry keeps the values of the code.
- Before the first read of the store, `StoredRegistry` gives the values of the code. It reads the store again after `RefreshInterval` moves on the fake time, and not before. A write in its own process is visible at once. A store error after a successful read keeps the last snapshot.
- `UseStoredRegistry` with no registry settings store fails the startup validation with an `OptionsValidationException`.
- Each validation rule of the entries in section 4.20 gives `Errors.ValidationFailed`. An entry of an unregistered channel gives `Errors.NotFound`.
- A disabled message type stores nothing, and its router gets no call. A route on a disabled channel, and a route on a channel in `DisabledChannels`, are skipped and counted in `NotificationResult.Skipped`. The other routes are stored.
- The options tests of `RegistryOptions`.
- The endpoints, on a `TestServer`: each route calls the matching reader or writer method. With the in-memory reader, only the GET routes exist, and each revision is 0.
- The standard logging wrapper tests for the writer and settings store wrappers.

Commits:
1. "Record the decisions of the registry administration in the plan (D168 to D171)"
2. "Fix the commit list of phase 16 in the plan"
3. "Add the registry settings store contract and the in-memory store"
4. "Add the stored registry"
5. "Skip disabled message types and channels in the pipeline"
6. "Add registry settings stores to the file and SQLite packages"
7. "Add HTTP endpoints for registry administration"
8. "Add registry administration to the example app"
9. "Record phase 16 as done in README and AGENTS.md"

Commit 3 adds `UseRegistrySettingsStore`, `InMemoryRegistrySettingsStore` with `UseInMemoryStores`, and the contract base class with its first subclass. A test reaches an internal logging wrapper only through a setup method, and a contract base class runs only through a subclass, so each one comes with the code that runs it. Commit 4 adds `RegistryWriterLoggingWrapper` with `UseStoredRegistry`, which registers it. Item 6 gets its own commit 8.

Done when: the build has no errors and no warnings, and all tests pass.

### Phase 17: a store for each tenant

Goal: one storage for each tenant, for example one SQLite file for each tenant (D125).

1. Add `ITenantSource` and `TenantSourceLoggingWrapper` (sections 4.6 and 4.15).
2. Add the library dispatch composites `TenantInboxDispatchStore` and `TenantOutboxDispatchStore`, with the next due time of each tenant and channel, and the core method `UseStorageForEachTenant<TTenantSource>` with the internal wrapper of the tenant stores, to `MsgHatch.Domain`. They follow the rules of section 4.5 (D125). Add the subclasses `TenantInboxDispatchStoreUnitTests` and `TenantOutboxDispatchStoreUnitTests` of the store contract base classes, on in-memory stores for two tenants and for `TenantKey.None`.
3. Add `SqliteTenantStoreOptions` with its validator and `UseSqliteTenantStores<TTenantSource>` to `MsgHatch.Data.Sqlite`, and `UseSqliteTenantSubscriptionStore` to `MsgHatch.Subscriptions.Data.Sqlite` (section 4.7).

Tests:
- The use cases of `InboxStoreTestsBase` and `OutboxStoreTestsBase` run on the dispatch composites. The claim test with the due messages of two tenants compares the claimed messages with no order, because a composite keeps the claim order only inside the storage of one key (section 4.5).
- With an in-memory store for each key through a test function:
  - The tenant store of each key writes only into the store of that key.
  - A claim takes the messages of all stores in turn, and starts after the store that gave the last messages. `NextDueAtUtc` is the earliest value of all stores.
  - After a claim that finds no due message of a tenant, the next claim does not ask that tenant before its next due time. An `AddAsync` through the tenant store of that tenant in the same process clears that time, so the next claim asks it. A message that another store instance adds is found after `MaxPollInterval`.
  - `RecordTryAsync`, `CompleteAsync`, and `FailAsync` go only to the store of the tenant of the message.
  - The down states are only in the store of `TenantKey.None`. With a down state there, a claim returns that state, and claims no message of a tenant store.
  - `CountAsync` sums the counts of all stores. `DeleteTestDataAsync` and `PurgeAsync` call each store, and `PurgeAsync` deletes at most `maxCount` messages in total.
  - A claim skips the store of a tenant that returns an error, logs it with the tenant, and returns the messages of the other stores. An error of the store of `TenantKey.None` fails the claim (D173).
- `UseSqliteTenantSubscriptionStore` gives the subscription store of each key on the file of that key.
- `UseSqliteTenantStores` with the `TenantConnectionString` `Data Source={folder}/msghatch-{tenant}.db` makes one file for each tenant of the tenant source, and the file of `SystemConnectionString` for the messages with no tenant, the down states, and the registry settings. The tenant id `a|b` gives the file `msghatch-a%7^cb.db`, and the tenants `Acme` and `acme` give two files (D172).
- The options tests of `SqliteTenantStoreOptions`: a `TenantConnectionString` with no `{tenant}` fails, and a `SystemConnectionString` with `{tenant}` fails.
- A host that calls both `UseSqliteStores` and `UseSqliteTenantStores` fails the startup validation, because two methods select the outbox stores (D62).
- In `ExampleApp.Tests.Unit`: two tenants on two SQLite files. An event of each tenant is sent, and each file has only the messages of its tenant. The test builds its host from the setup methods, and the example app does not change (D174).

Commits:
1. "Record the decisions of the stores for each tenant in the plan (D172 to D174)"
2. "Fix the claim order of the dispatch composites in the plan"
3. "Add the tenant source and the dispatch composites"
4. "Test the error paths of the dispatch composites"
5. "Add SQLite stores for each tenant"
6. "Record the commits of phase 17 in the plan"
7. "Record phase 17 as done in README and AGENTS.md"

Commit 5 also adds the stores for each tenant to `docs/stores.md`.

Done when: the build has no errors and no warnings, and all tests pass.

### Phase 18: EF Core stores

Goal: the inbox, outbox, registry settings, and subscription stores on EF Core, with SQL Server as the first provider (D120).

1. Add `src/MsgHatch.Data.EFCore` with `EntityFrameworkStoreOptions` and its validator, `MsgHatchDbContext`, `EntityFrameworkInboxStore`, `EntityFrameworkOutboxStore`, `EntityFrameworkRegistrySettingsStore`, and `UseEntityFrameworkStores` (sections 4.5 and 4.7):
   - The model maps the columns of section 4.5, in the schema of `EntityFrameworkStoreOptions.Schema`, with the same indexes. The partial claim index is a filtered index with `WHERE Status = 'Pending'` (D104).
   - Each store is a singleton, and makes one `DbContext` for each operation through the pooled `IDbContextFactory<MsgHatchDbContext>` (D130).
   - The claim is one raw SQL statement through `FromSql`, because LINQ cannot express it. For SQL Server, a subquery selects the `Sequence` of the first due rows with `TOP (@max)`, `ORDER BY NextTryAtUtc, Sequence`, and the hints `ROWLOCK, READPAST, UPDLOCK`, and an `UPDATE` of these rows with an `OUTPUT` clause sets the lease (D120). An `UPDATE` of a CTE puts a sort for the Halloween protection under the `TOP`, so it locks each due row, and a parallel claim gets fewer messages. Phase 18 found this on SQL Server 2025 CU7. `Sequence` is an identity column. The store sorts the `OUTPUT` rows by the old `NextTryAtUtc` from `deleted` and by `Sequence` (D144). The store selects the statement by the provider of the context. A provider with no statement fails the startup validation with an `OptionsValidationException` that names the provider, and a store call on it gives `Errors.NotFound` (D175). The startup validation of MsgHatch reports an `OptionsValidationException`, not an `Error`.
   - `RecordTryAsync` is one `UPDATE` that appends the try to the JSON column `Tries` with `JSON_MODIFY`, with `WHERE Id = @id AND TryCount = @tryNumber - 1` (D27).
   - The package creates no schema. The host creates it with its own EF Core migrations, and the tests use `EnsureCreatedAsync`.
2. Add `src/MsgHatch.Subscriptions.Data.EFCore` with `EntityFrameworkSubscriptionStore` and `UseEntityFrameworkSubscriptionStore`.
3. Add `tests/MsgHatch.Data.EFCore.Tests.Integration` and `tests/MsgHatch.Subscriptions.Data.EFCore.Tests.Integration`, with Testcontainers for SQL Server (D124). From D180, the tests use the SQL Server of `SqlServerIntegration:ConnectionString` in the git-ignored `appsettings.Local.json`, for example the local container dev-mssql, and Testcontainers only with no value. They drop the databases with the name prefix of their test project at the start and at the end of a run.
4. Add the EF Core sections to `docs/stores.md`.

Tests:
- The use cases of `InboxStoreTestsBase`, `OutboxStoreTestsBase`, `RegistrySettingsStoreTestsBase`, and `SubscriptionStoreTestsBase` run on the EF Core stores against SQL Server in a container. Each test class uses its own database.
- Two parallel claims get different messages, so the claim is atomic between concurrent dispatchers. A claim of one message takes the message with the earliest `NextTryAtUtc`.
- The options tests of `EntityFrameworkStoreOptions`.
- A host with the EF Core SQLite provider fails the startup validation, and the message names the provider (D175).
- More tests unique to the EF Core stores, from breaks of the code that showed gaps of the contract tests:
  - The setup methods: one call of `UseEntityFrameworkStores` registers each store with its logging wrapper, and with no logging each store is the one instance of its class. A schema from code keeps the tables and the rows in that schema, also for the subscription store after `UseEntityFrameworkStores`. A schema in the section reaches the options, a schema from code wins, and a schema that is not an identifier fails the validation on `Schema`. A store call on the SQLite provider gives `Errors.NotFound`. `UseEntityFrameworkStores` after `UseInMemoryStores` names both methods for each store interface.
  - The stores write the enum values as text, an empty tenant, the trace type, and `[]` as the first `Tries`. A batch keeps its order in `Sequence`. A row with a column that is not JSON, or that adds a property to the document, fails only that row. A newer version stays leased. A down row with an unknown reason, and a registry or subscription row that a person broke, give the error of the row. A database that does not exist gives `Errors.Unavailable`, and a cancelled token gives `Errors.OperationCancelled`.
  - The times of a summary have the kind UTC.
- Four tests from these breaks are in the contract base classes, so each store runs them (see "After the first tag" below): 160 parallel adds of 20 messages store each message one time with no error. A second down state with the reason `Errors` returns false with no error. A purge with `maxCount` 1 deletes the message that finished first. A delete through the subscription store of another tenant keeps the subscription.

Checked facts (2026-11-13) for the EF Core stores, on SQL Server 2025 RTM-CU7 (17.0.4065.4) in the container image `mcr.microsoft.com/mssql/server:2025-CU7-ubuntu-24.04`:

| Fact | Source |
|---|---|
| An `UPDATE` of a CTE with `TOP (@maxCount)`, `ORDER BY NextTryAtUtc, Sequence`, and `ROWLOCK, READPAST, UPDLOCK` has a `Sort` under the `Top`, also after an `Index Seek` of the filtered due index. The sort is the Halloween protection, because the statement changes `NextTryAtUtc`, a key of that index. It reads and locks each due row. In a probe of 30 rounds with 10 due messages and two parallel claims of 5, rounds 1 to 15 each gave one claim only 0, 2, or 3 messages. The output stopped after round 15, so the later rounds are not known. An `UPDATE ... WHERE Sequence IN (SELECT TOP (@maxCount) ...)` has the `Top` directly on the ordered `Index Seek`, and a `Table Spool` above it. It gave 10 different messages in 30 of 30 rounds. | `SET SHOWPLAN_TEXT ON` on a probe table, and a probe test of the inbox store |
| `OUTPUT deleted.NextTryAtUtc` gives the due time before the lease. EF Core 10.0.14 runs an `UPDATE ... OUTPUT` statement through `FromSqlRaw` with no composition, and maps the `OUTPUT` columns by name. | A probe on SQL Server, and the contract tests |
| `JSON_MODIFY(Tries, 'append $', JSON_QUERY(@try))` appends the try as an object. Without `JSON_QUERY`, it appends the text as a JSON string, for example `["{\"tryNumber\":3}"]`. `JSON_MODIFY(@try, '$.tryNumber', TryCount + 1)` sets a number. | A probe on SQL Server |
| `JSON_VALUE(@document, '$.trace."$type"')` reads the trace discriminator, and `JSON_QUERY` of a `null` property gives `NULL`. | A probe on SQL Server |
| `JSON_OBJECT` writes a `datetime2` as `"2030-01-01T00:00:00"`, with no `Z`. `JSON_QUERY` of a text that is not JSON fails the statement with error 13609 (D176). | A probe on SQL Server |
| The default collation `SQL_Latin1_General_CP1_CI_AS` compares `'abc'` and `'ABC'` as equal, and `Latin1_General_100_BIN2` as different. A parameter and the `value` of `OPENJSON` compare with a `BIN2` column with no collation conflict, with the collation of the column. | A probe on SQL Server |
| `ORDER BY` of a `uniqueidentifier` descending gives `00000000-0000-0000-0000-000000000002` before `01000000-0000-0000-0000-000000000000`, so it is not the order of `Guid.CompareTo` (D112). | A probe on SQL Server |
| `Microsoft.EntityFrameworkCore.Relational`, `.SqlServer`, and `.Sqlite` 11.0.0 target only `net11.0`, so the phase pins 10.0.14, the servicing band of the other Microsoft packages. EF Core SqlServer 10.0.14 and 10.0.15 depend on `Microsoft.Data.SqlClient` 6.1.7, which brings `System.Security.Cryptography.Pkcs` 9.0.11 with GHSA-846f-f764-76mx (high) and GHSA-2fmv-rv2c-59x7 (moderate). `Microsoft.Data.SqlClient` 6.1.8 brings the fixed 9.0.21, so the test projects pin it. | The nuspec of each package, the NuGet warnings NU1902 and NU1903, and the GitHub advisories |
| The new packages have the MIT license, also each transitive package, except `Microsoft.Data.SqlClient.SNI.runtime` 6.0.3 and `Microsoft.Identity.Client.NativeInterop` 0.20.6, which have the Microsoft Software License Terms. Only the test projects reference them (D179). | The nuspec and the license file of each package |
| With the connection string of dev-mssql in `appsettings.Local.json`, both projects passed with no new container. The log of dev-mssql names each test database with its start and its delete. `@@SERVERNAME` gives `2c84ce1ea605`, and the host name of dev-mssql is `1a246115df45`, because the volume `transcend-dev_dev-mssql-data` keeps the `master` database of an older container. A run with no drop at its end left 5 databases, the next run dropped these 5 at its start, and the run after it found 0 (D180). | Three runs of the core project with the diagnostic messages of the fixture, `docker events`, and `docker logs dev-mssql` |
| Testcontainers.MsSql 4.16.0 starts the local image with no pull. With the default settings, it also starts the Ryuk container `testcontainers/ryuk`, which this machine does not have (D177). | The test runs with `TESTCONTAINERS_RYUK_DISABLED=true` |
| After the first tag: with the message id parameter `@id` as `nvarchar` (`DbType.String`) and the column `Id` as `char(36)`, 8 parallel adds of each of 20 outgoing messages got the deadlock 1205 in 4 of 14 runs. With `@id` as `char` (`DbType.AnsiStringFixedLength`), 13 of 13 runs passed, and the test took 3 to 4 seconds instead of up to 11. The query plan is not checked. So the cause in the lock ranges of `UPDLOCK, HOLDLOCK` is not confirmed. A likely cause is that SQL Server converts the column to compare it with an `nvarchar` value. | The contract test `AddAsync_EightParallelAddsOfEachOfTwentyMessages_StoreEachMessageOneTimeWithNoError`, 10 runs of each type on dev-mssql, and the error number in the test output |

Commits:
1. "Record the decisions of the EF Core stores in the plan (D175 to D178)"
2. "Fix the check of the EF Core provider in the plan"
3. "Fix the claim statement of the EF Core stores in the plan"
4. "Record the license decision of the test database provider (D179)"
5. "Add EF Core stores for the inbox, the outbox, and the registry settings"
6. "Add the EF Core subscription store"
7. "Record the commits and the checked facts of phase 18 in the plan"
8. "Record phase 18 as done in README and AGENTS.md"
9. "Record the server decision of the EF Core integration tests (D180)"
10. "Run the EF Core integration tests on a configured SQL Server"
11. "Record the rename of the EF Core packages (D181)"
12. "Rename the EF Core projects and namespaces to EFCore"

Commit 5 also adds the EF Core rules to section 4.5 of the design and the EF Core section to `docs/stores.md`, and commit 6 adds the subscription part of that section.

After the first tag `phase-18` on `bf84e33`, a review before phase 19 found three loose ends, and the owner chose to fix them:
- Four tests from the breaks of the phase ran only on the EF Core stores. They moved into the contract base classes, so the in-memory, file, SQLite, and EF Core stores run them, and the MongoDB stores of phase 19 get them. The parallel adds and the purge order now also run for the other dispatch store. The new outbox test found the deadlock above, and commit 14 fixes it.
- `UseEntityFrameworkSubscriptionStore` had no startup check (D182).
- D124 and section 5.5 of the design did not name the configured server of D180, and `docs/stores.md` did not tell a host to pin `Microsoft.Data.SqlClient` 6.1.8.

The owner also asked for one line end in the repository: `.gitattributes` sets LF for each text file. The index already had LF in each text file, so the commit changes no other file.

Commits after the first tag:
13. "Add a .gitattributes file with LF line ends"
14. "Fix a deadlock of parallel adds in the EF Core outbox store"
15. "Move four store tests of phase 18 into the contract base classes"
16. "Record the startup check of the EF Core subscription store (D182)"
17. "Add the startup check of the EF Core subscription store"
18. "Record the test server of D180 in D124 and section 5.5"
19. "Record the fixes after phase 18 in the plan"

Then the owner answered the open questions of the review:
- The MongoDB integration tests of phase 19 use dev-mongo when a connection string is set, and Testcontainers only with no connection string (D183).
- The cancel statement of the EF Core outbox store compares the `char(36)` column with the `nvarchar` values of `OPENJSON`. The owner asked for test coverage. A new contract test runs 8 parallel cancels of each of 20 outgoing messages. It passed 10 of 10 runs on SQL Server, so the statement stays unchanged.
- A second new contract test runs 8 parallel records of the first try of each of 20 outgoing messages. It covers the `@id` type of the try statement, which commit 14 changed with no test of its own. On SQL Server, it passed 10 of 10 runs also with the old `nvarchar` type. On the file store, 52 to 61 of the 160 calls gave `Errors.Unavailable` in 5 of 5 runs, and each message kept one try. The fix runs a try record of the file store behind the gate of its claims, retries, and cancels.

More commits after the first tag:
20. "Record the server decision of the MongoDB integration tests (D183)"
21. "Serialize the try records of the file outbox store"
22. "Add a contract test of parallel cancels of outgoing messages"
23. "Record the answers after phase 18 in the plan"
24. "Record the move of the phase-18 tag in the plan"

Then the owner moved the tag `phase-18` from `bf84e33` to commit 24, so the tag holds these fixes.

Done when: the build has no errors and no warnings, all unit tests pass, and the integration tests pass in the stage after the merge.

### Phase 19: MongoDB stores

Goal: the inbox, outbox, registry settings, and subscription stores on MongoDB (D121).

1. Add `src/MsgHatch.Data.MongoDb` with `MongoDbStoreOptions` and its validator, `MongoDbInboxStore`, `MongoDbOutboxStore`, `MongoDbRegistrySettingsStore`, and `UseMongoDbStores` (sections 4.5 and 4.7):
   - A store converts the JSON document of `MsgHatchJson` into one BSON document, and back for a read (D184). Each time is the sub-document `{ d, t }`, and each filter, sort, and index uses `t` (D185). An add is one unordered `insertMany` with no transaction (D186).
   - A claim is a loop of `findOneAndUpdate` calls, one for each message, until `maxCount` messages or no due message (D121). Each call sorts by `nextTryAtUtc` and then by the ObjectId `_id`, so the claim takes the messages in the order of their due time, and of their add for the adds of one process (D144, D187). Each call sets `nextTryAtUtc` and `leaseUntilUtc` to the end of the lease (D103).
   - A try is a `$push` in the same update as the delivery state, with the filter `tryCount` equal to the try number minus 1 (D27).
   - The claim index is a partial index on `channel`, `nextTryAtUtc.t`, and `_id` with the filter `status: "Pending"` (D104), and the inbox has one on `nextTryAtUtc.t` and `_id`. On MongoDB 8.3.7, a `findOneAndUpdate` with this sort has a `SORT` stage above the index scan when the index has no `_id`, so it reads each due document. With `_id` as the last key, the plan is a `LIMIT` on the index scan with no sort (checked with `explain` on dev-mongo). The store creates its indexes one time for each database in the process.
2. Add `src/MsgHatch.Subscriptions.Data.MongoDb` with `MongoDbSubscriptionStore` and `UseMongoDbSubscriptionStore`.
3. Add `tests/MsgHatch.Data.MongoDb.Tests.Integration` and `tests/MsgHatch.Subscriptions.Data.MongoDb.Tests.Integration`. They use the MongoDB of `MongoDbIntegration:ConnectionString` in the git-ignored `appsettings.Local.json`, for example the local container dev-mongo, and Testcontainers for MongoDB only with no value (D124, D183). They drop the databases with the name prefix of their test project at the start and at the end of a run. The name of the subscription test project alone has 53 characters. MongoDB 8.3.7 allows at most 63 characters in a database name (error 73 `InvalidNamespace` at 64, checked on dev-mongo), so the prefix with its `_` stays, and the name of each test database adds at most 9 characters to it.
4. Add the MongoDB sections to `docs/stores.md`.

Tests:
- The use cases of `InboxStoreTestsBase`, `OutboxStoreTestsBase`, `RegistrySettingsStoreTestsBase`, and `SubscriptionStoreTestsBase` run on the MongoDB stores against the MongoDB of D183. Each test class uses its own database.
- Two parallel claims get different messages.
- The options tests of `MongoDbStoreOptions`.
- More tests unique to the MongoDB stores, from breaks of the code that showed gaps of the contract tests:
  - The document shape: the enum values as text, a null tenant, the trace with its `$type`, the empty array `tries`, a publish try, a down state, a registry entry, and a subscription with its settings as a sub-document. Each time is `{ d, t }`, and a time with ticks below a millisecond round-trips unchanged and keeps its claim order (D185).
  - The numbers of an event keep their digits and their BSON types, and a number of 35 digits gives `Errors.SerializationFailed` (D184).
  - The ObjectIds keep the order of the creation times, a batch with a stored id first stores the other messages (D186, D187), and the indexes have their keys, their partial filter, and `unique`.
  - A document with a value that a person broke, or with a newer version, fails only itself. A server that the driver cannot reach gives `Errors.Unavailable`, and a cancelled token gives `Errors.OperationCancelled`.
  - The setup methods: one call of `UseMongoDbStores` registers each store with its logging wrapper, an `IMongoClient` of the host stays, the database name of the section and of code reaches the stores, and two setup methods with a value in code fail the startup validation.

Checked facts (2026-11-14) for the MongoDB stores, on MongoDB 8.3.7 (the local container dev-mongo, a replica set with one member) with `MongoDB.Driver` 3.14.0:

| Fact | Source |
|---|---|
| A database name has at most 63 characters: 64 give error 73 `InvalidNamespace`. Two database names that differ only in case give error 13297. | A probe with `mongosh` on dev-mongo, with probe databases of the test prefix, dropped after it |
| A `findOneAndUpdate` with the filter on the status, the channel, and the due ticks, and the sort by the due ticks and `_id`, has the plan `UPDATE > SORT > FETCH > IXSCAN` with the partial index on `(channel, nextTryAtUtc.t)`, and `UPDATE > LIMIT > FETCH > IXSCAN` with `_id` as the third key. | `explain` of `findAndModify` on dev-mongo |
| A nested field `$type`, for example `trace.$type`, inserts and reads back unchanged through `mongosh` and through the C# driver. | A probe on dev-mongo, and the outbox tests with a route trace |
| The driver keeps the BSON class maps for the whole process, and freezes a class map at its first use (D184). | The documentation of the driver repository, through Context7 |
| `Decimal128.TryParse` of `MongoDB.Bson` 3.14.0 keeps the digits of a number text up to 34 significant digits, for example `19.90`, `5E-324`, and `1.7976931348623157E+308`. It returns false for 35 digits and for `1E+7000`, and does not round. | A probe with `MongoDB.Bson` 3.14.0 |
| An unordered `InsertManyAsync` of a batch with a stored id first inserts the other documents, and gives a `MongoBulkWriteException` with only `DuplicateKey` errors. | The test `AddAsync_BatchWithAStoredIdFirst_StoresTheNewMessagesAfterIt`, which fails with `IsOrdered = true` |
| A server on a port with no listener gives `System.TimeoutException` after the server selection timeout, not a `MongoException`. | The tests `..._ServerThatCannotBeReached_...`, which fail when the store maps only `MongoException` |
| `MongoDB.Driver` 3.14.0 (published on 2026-11-12) and `MongoDB.Bson` 3.14.0 have the license Apache-2.0. The resolved transitive packages are `DnsClient` 1.6.1 (Apache-2.0), `SharpCompress` 0.48.1 (MIT), `Snappier` 1.3.1 (BSD-3-Clause), and `ZstdSharp.Port` 0.7.3 (MIT). `Testcontainers.MongoDb` 4.16.0 has MIT. | The nuspec of each package, and `dotnet list package --include-transitive` |
| With no connection string, `new MongoDbBuilder("mongo:8.3")` of `Testcontainers.MongoDb` 4.16.0 started MongoDB 8.3.7 from the local image, and Ryuk from the local image `testcontainers/ryuk:0.14.0`, with no pull. The core project passed 335 tests, and no container stayed. | A run in a worktree with no `appsettings.Local.json`, and `docker images` and `docker ps -a` before and after |
| With the connection string of dev-mongo, the core project passed 335 tests and the subscription project 50 tests. Each fixture dropped its test databases at the end, and dev-mongo had no test database after the runs. | The diagnostic messages of the fixtures, and `listDatabases` on dev-mongo |

Commits:
1. "Record the decisions of the MongoDB stores in the plan (D184 to D187)"
2. "Fix the claim index and the test server of the MongoDB stores in the plan"
3. "Add MongoDB stores for the inbox, the outbox, and the registry settings"
4. "Add the MongoDB subscription store"
5. "Record the commits and the checked facts of phase 19 in the plan"
6. "Record phase 19 as done in README and AGENTS.md"

Commit 3 also adds the MongoDB rules to section 4.5 of the design and the MongoDB section to `docs/stores.md`, and commit 4 adds the subscription part of that section.

Done when: the build has no errors and no warnings, all unit tests pass, and the integration tests pass in the stage after the merge.

### Phase 20: Amazon SES against a real account

Goal: the SES client of phase 4 works against a real SES account, and each difference that the run finds is fixed. The owner moved this test out of phase 4, so that the next phases do not wait for an SES account. The phase needs only phase 4, so it can run at any time after it.

1. Put the settings of an SES account into `tests/MsgHatch.Email.AmazonSES.Tests.Integration/appsettings.Local.json`, which git ignores: the access key of an IAM user with `ses:SendEmail` and `ses:GetAccount`, the region code, and a verified sender identity. `appsettings.json` next to it describes each key.
2. Run the SES integration tests of phase 4. Each run sends 3 billed emails to the SES mailbox simulator, also in the SES sandbox.
3. For each test that fails, first find out whether the client or the premise of the test is wrong. The premises with the most risk are the RFC 2047 sender name, and `Errors.Rejected` for a sender with an accented local part. Record each changed rule in the design, and fix the client with a unit test that fails first.

Tests:
- The 4 SES integration tests of phase 4 pass against the real account.
- Each fix has a unit test in `MsgHatch.Email.AmazonSES.Tests.Unit` that fails first.

Commits:
1. One commit for each fix, if the run finds a difference, for example "Fix the sender name of the Amazon SES client".

Done when: the build has no errors and no warnings, all tests pass, and the SES integration tests pass with an SES account in `appsettings.Local.json`.

### Phase 21: dispatch signal between processes

Goal: a publisher in its own process wakes at once when another process of the same OS user on the same machine stores messages for its channel (D188). While a signal does not work, the fallback wait of a dispatch loop obeys a next try time that a worker gives (D103).

1. Fix the fallback wait of the dispatch loop (D102, D103). Since phase 2, `WaitForTheBrokenSignalAsync` in `src/MsgHatch.Domain/Dispatch/DispatchLoop.cs` (lines 186 to 192) waits with `Task.Delay(..., time, ct)` on line 190. That delay listens only to the stop token `ct`. A worker gives a time through `Give` (line 220), which cancels the wake token of the wait, but the delay does not listen to the wake token. So a time that a worker gives during the fallback wait has no effect: the next try time of a recorded try, the next try time of a failed received message, or the lease end of a skipped message. The loop claims again only at the due time of the wait: the next due time of the claim, the poll delay, or `PollInterval` when the loop has no due time. The fix:
   - The fallback wait listens to the same wake token as the signal wait. It returns `Wake.TimeGiven` when a worker gives an earlier time, and `Wake.Due` when its due time comes. The loop of `WaitAsync` (line 131) then calculates the earliest time again, so the loop claims at the given time.
   - With no due time, the fallback wait still ends after `PollInterval`.
   - The rule of `IDispatchSignal.WaitAsync` in section 4.6 and part 3 of section 4.9 get the new text: after a signal error, a loop waits until the earliest of its times of step 5, which include a time that a worker gives during the wait, or for `PollInterval` when it has no such time.
2. Add `src/MsgHatch.Dispatch.NamedPipes` (D188, D189, D192) with `NamedPipeSignalOptions` and its source-generated validator, the internal `NamedPipeDispatchSignal`, and `UseNamedPipeDispatchSignal`:
   - `NamedPipeSignalOptions` has the section `MsgHatch:NamedPipeSignal` and one setting, `PipeNamePrefix`. It is required, and has 1 to 40 characters from the ASCII letters, the digits, `_`, and `-`. All processes of one system use the same prefix. Two systems on one machine use two prefixes.
   - Each topic has one pipe: `{PipeNamePrefix}.inbox`, and `{PipeNamePrefix}.outbox.{Channel}` for a channel. A channel name has only ASCII letters, digits, and `_`, so each pipe name is valid on each platform.
   - `NotifyAsync` notifies the loops of its own process at once through an `InProcessDispatchSignal`, and returns null at once. When the process does not serve the pipe of the topic, it also gives the topic to the writer of that pipe. The writer holds one bounded queue of capacity 1 with `DropWrite`, so many notifications before one write become one byte.
   - The writer of a pipe keeps one client connection with `PipeDirection.Out` and `PipeOptions.CurrentUserOnly` (D191). The connection starts with the 16-byte id of the signal instance, and the writer then writes one byte for each notification. When no process serves the pipe, the connect fails with a `TimeoutException` after 100 ms, and the writer drops the notification. The next notification tries to connect again. A write error closes the connection, and the writer connects one more time and writes again. A lost notification only delays a send until the next poll (D102, D190).
   - At the first `WaitAsync` of a topic, the signal starts to serve the pipe of the topic: a loop of `NamedPipeServerStream` instances with `PipeDirection.In`, `MaxAllowedServerInstances`, and `PipeOptions.CurrentUserOnly`, and with no `PipeOptions.FirstPipeInstance` (D192). Each byte that arrives notifies the loops of the topic in the process. A server closes a connection that starts with the id of its own signal instance. `WaitAsync` then waits for a notification of the in-process signal.
   - When the server of a topic cannot start, or stops with an error, `WaitAsync` returns `Errors.Unavailable` at once, and the loop uses the fallback wait of item 1. The next `WaitAsync` tries to start the server again. The signal logs the error at the Warning level, one time for each outage, with the topic.
   - The signal reads no time. It is a thread-safe singleton, and `Dispose` closes each server instance, each connection, and each writer at once.
   - `UseNamedPipeDispatchSignal(Action<NamedPipeSignalOptions>? configure = null)` binds and validates the options, and selects the signal through `UseDispatchSignal` with its own name. The core method `UseDispatchSignal(Func<IServiceProvider, IDispatchSignal>)` gets the optional parameter `string? setupMethod = null`, as the store methods have it (D62). So a second signal setup names both setup methods in the startup validation.
3. Add the startup checks of `UseNamedPipeDispatchSignal`:
   - `EnablePolling` false in the `DispatchOptions` of the inbox or of the outbox fails the startup validation with an `OptionsValidationException` (D190).
   - On Linux and macOS, .NET makes the pipe of a name the Unix domain socket `{Path.GetTempPath()}CoreFxPipe_{name}`. A path of a topic of the host that is too long for the platform fails the startup validation, and the message names the topic. `UnixDomainSocketEndPoint` checks the limit of the platform, for example 107 characters on Linux. The topics of a host are the inbox topic and the topic of each channel with a registered transport.
4. In `ExampleApp.Tests.Unit`, add a test with two hosts on one SQLite file and the named pipe signal. The test builds both hosts from the setup methods, and the example app does not change, as in D174. `ExampleApp.Tests.Unit` references the package.
5. Section 4.9 gets the choice of a host (D102, D188):
   - One process: the default `InProcessDispatchSignal`. `EnablePolling` can be false.
   - Separate processes of one OS user on one machine: each process calls `UseNamedPipeDispatchSignal` with the same prefix. `EnablePolling` stays true (D190), and `MaxPollInterval` can be longer, because the signal wakes the loops.
   - Separate machines, or separate OS users: no signal call. The loops find new messages by the poll and by the next due time.

Tests:
- The fallback wait of item 1. All times come from a `FakeTimeProvider`. A substitute signal returns `Errors.Unavailable` from each `WaitAsync`:
  - `RunAsync_SignalThatDoesNotWorkAndATimeGivenDuringTheFallbackWait_ClaimsAgainAtTheGivenTime` in `OutboxDispatcherUnitTests.RunAsync.cs`: `EnablePolling` false, `MaxDegreeOfParallelism` 1, and one claimed message with a next due time of 60 seconds, the lease end. The send of the transport waits for the test. The test waits for the timer of the fallback wait, and then lets the send give a transient error with a next try time 5 seconds later. When the fake time moves 5 seconds, the loop claims again, with `nowUtc` 5 seconds after the start. On the code of phase 20, the next claim comes only after 60 seconds, so the test fails first.
  - The same case in the inbox loop, with a `FailAsync` that has a next try time 5 seconds later.
  - The phase 2 tests `RunAsync_SignalThatDoesNotWork_WaitsOnePollIntervalAndClaimsAgain` and `RunAsync_SignalThatFailsAfterTheDueTime_ClaimsAgainAtOnce` stay unchanged, and pass.
- The use cases of `DispatchSignalTestsBase` run on the named pipe signal. The subclass `NamedPipeDispatchSignalUnitTests : DispatchSignalTestsBase<IDispatchSignal>` builds the signal with `UseNamedPipeDispatchSignal`, because the signal class is internal. Each test class uses its own random prefix.
- Two signals, each from its own DI container, with the same prefix. The pipe between them goes through the operating system, the same as between two processes. The tests wait for the pipe with real time and `TestHost.HangGuard`:
  - A notification of a channel topic in the first container completes a wait of that topic in the second container.
  - A notification of the inbox topic in the first container does not complete a wait of a channel topic in the second container.
  - A notification in the first container while no container serves the topic returns at once with no error. After the second container starts to wait, the next notification completes the wait.
  - After the second container is disposed, and a third container with the same prefix starts to wait for the topic, a notification of the first container completes the wait of the third container.
- The error path. The test holds the pipe name of a topic before the wait: on Windows with a server of one instance, and on Linux and macOS with a folder at the socket path. `WaitAsync` then returns `Errors.Unavailable` at once, and the signal logs one Warning with the topic. After the test releases the name, the next `WaitAsync` serves the pipe, and a notification of another container completes it.
- The setup and the startup checks:
  - The options tests of `NamedPipeSignalOptions`, with the rows of section 5.5: no prefix, an empty prefix, 40 and 41 characters, a `.`, and a `/`.
  - `EnablePolling` false in the options of the inbox, and in the options of the outbox, each fails the startup validation with an `OptionsValidationException`. Both true pass.
  - `UseNamedPipeDispatchSignal` after `UseDispatchSignal` fails the startup validation, and the message names both methods.
  - On Linux and macOS, a registered channel with a name of 100 characters fails the startup validation, and the message names its topic. On Windows, the test is skipped.
- In `ExampleApp.Tests.Unit`: a consumer host and a publisher host on one SQLite file, each with `UseNamedPipeDispatchSignal` and the same random prefix, and with `EnablePolling` true. The fake time does not move after the first claim of the publisher, so no poll and no due time wakes its loop. An event that the consumer processes reaches the `LogEmailClient` of the publisher. The test fails first when the publisher host does not call `UseNamedPipeDispatchSignal`.

Checked facts (2026-11-14) for the named pipe signal. The Windows probe ran on Windows 11 build 26300 with .NET 10.0.15. The Linux probe ran on .NET 10.0.12 in the local image `mcr.microsoft.com/dotnet/sdk:10.0`, with no pull. The probe is a console app in a scratch folder, outside the repository:

| Fact | Source |
|---|---|
| On Linux, .NET makes the named pipe `n2` the Unix domain socket `/tmp/CoreFxPipe_n2`, in `Path.GetTempPath()`. | The probe, and `ls -l`, which shows the type `s` |
| On Windows, two processes start servers of one pipe name with `MaxAllowedServerInstances`. Of 4 clients, 2 reached each process, and each client reached one server only. | The probe |
| On Linux, a second process that starts a server of the same name with no `FirstPipeInstance` takes the socket path. All 4 clients reached the second process. The first process got no connection and no error. | The probe |
| `FirstPipeInstance` while a server of the name exists gives `UnauthorizedAccessException`, on Windows and on Linux. | The probe |
| On Linux, a process that is killed with `kill -9` leaves its socket file. A client then gets a `TimeoutException` after its connect timeout. A new server with `FirstPipeInstance` gives `UnauthorizedAccessException`, and a new server with no `FirstPipeInstance` takes over the path. | The probe |
| A client with no server gets a `TimeoutException` after about its timeout: on Windows after 7 ms with a timeout of 0 ms and 63 ms with 50 ms, and on Linux after 32 ms and 54 ms. | The probe |
| On Windows, the default DACL of a pipe server gives read access (`FR`) to Everyone and to Anonymous, and full access to SYSTEM, to the Administrators, and to the owner. With `CurrentUserOnly`, only the owner has access. The .NET source makes `CurrentUserOnly` a DACL of the owner only, and a .NET test shows that a client of another user gets `UnauthorizedAccessException`. | The probe with `GetAccessControl`, and the dotnet/runtime source through Context7 |
| On Linux, the socket file has the mode `srwxr-xr-x` with and with no `CurrentUserOnly`, with the umask 022. A client that runs as the user `nobody` gets a `SocketException` "Permission denied" for both. A client of the same user connects. | The probe with `runuser -u nobody` |
| On Linux, a pipe path of 107 characters works, and 108 characters give an `ArgumentOutOfRangeException` from the Unix domain socket endpoint. `UnixDomainSocketEndPoint` reads the limit of the platform at run time on Unix. | The probe, and the dotnet/runtime source through Context7 |
| A held name stops a new server: on Windows, a server with `maxNumberOfServerInstances` 1 gives a second server `IOException` "All pipe instances are busy". On Linux, a folder at the socket path gives `SocketException` "Address already in use". After the release, a new server starts. | The probe |
| On macOS, the temp folder is different for each user. The probe did not run on macOS, so the path limit and the behavior of the pipes there are not checked. | The .NET document `docs/design/security/unix-tmp.md` through Context7 |
| `MsgHatch.Dispatch.NamedPipes.Tests.Unit` passed 25 of 25 tests on Linux with .NET 10.0.12, with no skipped test, so the path limit test ran there. On Windows, it passed 24 tests and skipped the path limit test. | A run in the local image `mcr.microsoft.com/dotnet/sdk:10.0` on a copy of the branch, with the NuGet cache of the host read-only, and a run on Windows |
| At the tip of the branch, the 19 unit test projects passed 3,379 tests, and skipped 1 test: the path limit test on Windows. The solution built with no errors and no warnings. | `dotnet test` of each `tests/*.Tests.Unit` project, and `dotnet build MsgHatch.slnx`, in the worktree |
| The line coverage of the unit tests is 99.3 %. `MsgHatch.Dispatch.NamedPipes` has 83.8 % on Windows. The check of the Unix path runs only on Linux and macOS. The restart after a server that fails after its start has no test, because no test can make a started server fail: on Linux, each new instance of a running server uses the socket that is already bound. | `pwsh ./coverage.ps1` on Windows |
| Each new test failed first. On the code of phase 20, both fallback wait tests timed out at the wait for the given time. The pipe tests failed when the server did not notify (4 of 4), when the writer did not connect again after a broken write (1 of 1), when the signal logged each failed start (1 of 1), and with no poll check of the outbox (the row `Outbox`). The example test failed when the publisher host did not call `UseNamedPipeDispatchSignal`. | A run with each change of the code, which was then restored |

Commits:
1. "Record the decisions of the dispatch signal between processes in the plan (D188 to D192)"
2. "Obey a time that a worker gives during the fallback wait of the dispatch loop"
3. "Add the named pipe dispatch signal"
4. "Test the named pipe signal between two example hosts"
5. "Record the commits and the checked facts of phase 21 in the plan"
6. "Record phase 21 as done in README and AGENTS.md"

Commit 2 holds item 1 with its tests and the new text of sections 4.6 and 4.9. Commit 3 holds items 2, 3, and 5: the new parameter of `UseDispatchSignal` comes with the package that uses it, and the commit adds the package to sections 4.2, 4.7, 4.9, 5.5, 6, and 7. Commit 4 holds item 4. Each commit builds and passes its tests on its own: commit 2 changes only `MsgHatch.Domain` and its tests, and commit 4 only adds a test and a project reference to `ExampleApp.Tests.Unit`. Before the push, a worktree at each commit runs `dotnet build` of the changed projects and `dotnet test` of their test projects. At the time of this plan, `MsgHatch.slnx` has uncommitted work of another session. Commit 3 adds two projects to it, so the work starts after that work is committed, or commit 3 stages only its own lines.

The implementation changed the plan in these points:
- Item 1 has no test for a time that a worker gives after the due time. `Give` already ignores such a time, and the loop always waits for the earliest time, so no change of the fix can make that test fail.
- The writer has no reconnect delay: each notification that finds no connection tries to connect, with a connect timeout of 100 ms. The server has no restart delay either, because the fallback wait of the loop already paces the next `WaitAsync`. So the signal needs no `TimeProvider`, and the error path test moves no fake time.
- Each connection starts with the 16-byte id of its signal instance, and a server closes a connection of its own instance. Without it, a writer that connects while its own process starts to serve the topic wakes its own process a second time, and the contract test of two notifications before two waits can fail.
- A write that fails connects one more time and writes again, so the first notification after a restart of the waiting process reaches it.
- The signal implements `IDisposable`, not `IAsyncDisposable`. `Dispose` closes each pipe handle at once, so the next notification of another process reaches a new waiting process, and not the old one.
- The tests of two containers and of the error path are in `NamedPipeDispatchSignalUnitTests`, the subclass of the contract tests. The example test is in `MsgHatchWorkerUnitTests`, next to the two-host test with a poll.
- The work ran in the worktree `.claude/worktrees/phase-21` on the branch `phase-21`, because `MsgHatch.slnx` and `Directory.Packages.props` of the main checkout had uncommitted work of another session.

Done when: the build has no errors and no warnings, all tests pass, and `MsgHatch.Dispatch.NamedPipes.Tests.Unit` also passes on Linux in the image `mcr.microsoft.com/dotnet/sdk:10.0`.

### Phase 22: Razor email templates

Goal: a host renders the html of an email with a Razor component, and takes the subject and the text part from the template store (D45, D193). The template stores read the template of a company from a company folder, for both engines (D199).

1. The company folder in the template stores (D199, D201). `TemplateFiles.BaseName` in `src/MsgHatch.Email/Templates/TemplateFiles.cs` gives the name of a template with a scope as `{Scope}/{MessageType}.{Language}` for `FileSystemTemplateStore`, and as `{Segment}.{MessageType}.{Language}` after the prefix for `EmbeddedResourceTemplateStore`. The segment is the scope, with `_` before a scope that starts with a digit. A scope outside the rule of D201 gives a miss with no read, so the selector uses the template with no scope (D123). The language stays escaped with `Uri.EscapeDataString`. The two test files `TestEvent.en.acme.*` of `tests/MsgHatch.Email.Tests.Unit/TemplateFiles` move to `TemplateFiles/acme/TestEvent.en.*`. No other template file of the repository has a scope. Section 4.10 gets the new names.
2. The parts of a placeholder template (D197). `MsgHatch.Email.Engines` gets the public enum `PlaceholderParts` with `All` and `SubjectAndText`, and `PlaceholderEmailEngine<TPayload>` gets the public constructor `(ITemplateStore? tenantStore, ITemplateStore? sharedStore, string defaultLanguage, PlaceholderParts parts)`:
   - With `SubjectAndText`, the parser requires `subject`, allows `text`, and gives `Errors.TemplateInvalid` for an `html` part. The prepared template then renders a null html body.
   - The cache of the parsed templates keeps the two modes apart.
   - The existing constructor keeps `All`. A default language that is the language of the request gives no fallback to another language. This is the existing rule of the template selector.
3. Add `src/MsgHatch.Email.Razor` (D196), which references `MsgHatch.Email` and `Microsoft.AspNetCore.Components.Web`:
   - `RazorEmailComponent<TPayload> : ComponentBase` with the parameter `[Parameter, EditorRequired] public TPayload Payload`.
   - `UseRazorEmailTemplates(this MsgHatchBuilder builder, Assembly assembly, string rootNamespace)` records the assembly and the root namespace of the templates (D198). A second call fails the startup validation, and the message names both calls (D62).
   - `AsRazorEmail(this PayloadBuilder<TEvent, TPayload> payload, string name, Action<ChannelBuilder<EmailMessage>>? configure = null)`, with `TPayload : IPlaceholderPayload<TPayload>`, calls `AsEmail` with one static engine factory. So the email registrations of one payload type share one engine, and the existing check of two engines for one payload type applies (section 4.7).
   - The startup validation with the role `Consumer`: an `AsRazorEmail` registration fails with no `UseRazorEmailTemplates`, and with no template store, as an email registration with the placeholder engine does.
4. The internal `RazorEmailEngine<TPayload>`, a tenant service of the key of the request:
   - `PrepareAsync` tries the language of the request, and then the default language (D194). In each language, it finds the component and the store template. Both found give the template. `Errors.NotFound` of one of them goes to the next language. Another error is the result. With no language left, the result is `Errors.NotFound`.
   - The component of a language is the class `{rootNamespace}.{Segment}.{MessageType}_{Language}_body` for the scope of the request, and else `{rootNamespace}.{MessageType}_{Language}_body` (D195, D198). The language has `_` for `-`, and the engine compares the class names with no case. The segment follows D201. A class of this name that does not inherit `RazorEmailComponent<TPayload>` gives `Errors.TemplateInvalid`.
   - The engine finds the classes with one scan of the assembly at its first prepare, and keeps them for the life of the process: each class in the root namespace, or in one namespace below it, that inherits `RazorEmailComponent<T>` for some `T`.
   - The store template of a language comes from a `PlaceholderEmailEngine<TPayload>` with the stores of the key, `SubjectAndText`, and that language as its default language. So it keeps the lookups of D123 in that language (D195).
   - `RenderAsync` renders the subject and the text with the placeholder template, and the html with a new `HtmlRenderer` for each render (D202).
5. Sections 4.2, 4.7, 4.10, 4.11, 5.5, and 7 of the design get the package. Section 4.10 replaces the paragraph "Razor as a later engine" with the engine. Section 4.11 gets the allocation of a Razor render, about 4.7 KB for each email, as a measured cost outside the zero allocation target. Section 7 loses the item of the Razor engine.

Tests:
- The store layout of item 1, in `TemplateStoreTestsBase` for both stores:
  - A template of the scope `acme` in the folder `acme` is found, and the old name `TestEvent.en.acme.subject.txt` is not found.
  - The scope `42` finds the folder `42` of the file store and the resource segment `_42` of the embedded store.
  - The scopes `acme-1`, `..`, and `_x` give a miss.
- The parts of item 2, in `PlaceholderEmailEngineUnitTests`:
  - With `SubjectAndText`: a subject and a text render with a null html body. A subject only renders with a null html body and a null text body. An `html` part gives 422. No subject gives 422.
  - A default language `hu` and a store with only `en` give 404 for a request in `hu`.
  - The existing rows of `All` stay unchanged and pass.
- The engine contract: `RazorEmailEngineUnitTests : EmailTemplateEngineTestsBase<IEmailTemplateEngine<OrderEmail>>` builds the engine with `UseRazorEmailTemplates` and `AsRazorEmail`, because the engine class is internal. A substitute store holds the subject and the text of each `Seed`, and the test project holds the html as components. The base class names the message type of each test after its test method, not with a new GUID, because a Razor template needs a fixed class name. Each test method still has a message type of its own.
- The rules of the Razor engine, in `RazorEmailEngineUnitTests`:
  - The company (D195, D198): 4 rows for the request of the company `acme`: an override of both parts, of only the subject, of only the body, and of no part. Each row asserts the source of each part.
  - The company id (D201): `42` finds the folder `42`, and `acme-1` uses the template with no company.
  - The language (D194): a component and a subject in `hu` give `hu`. A component in `hu` with no subject in `hu`, and a subject in `hu` with no component in `hu`, each give `en` for all parts. Nothing in `en` gives 404.
  - A store template of a Razor email with an `html` part gives 422.
  - A class with the name of a template and another payload type gives 422.
  - The culture of the caller is the same after a render in another culture.
  - A component that throws gives the exception to the caller.
- The setup: `AsRazorEmail` with no `UseRazorEmailTemplates` fails the startup validation. Two calls of `UseRazorEmailTemplates` fail, and the message names both. `AsEmail` with the placeholder engine and `AsRazorEmail` for one payload type fail. Two `AsRazorEmail` registrations of one payload type pass.
- Through the pipeline: `INotificationService.ProcessAsync` with a Razor registration stores an email with the subject of the store and the html of the component.
- The base class tests of encoding and culture prove the encoder and the culture of D202: `RenderAsync_AccentedCharacters_RenderUnchangedInEachPart` fails with `HtmlEncoder.Default`.

Checked facts (2026-11-14 and 2026-11-15) for the Razor engine. The probe is a console app in a scratch folder, outside the repository, on Windows 11 build 26300 with the .NET SDK 10.0.404, the runtime 10.0.15, and `Microsoft.AspNetCore.Components.Web` 10.0.14:

| Fact | Source |
|---|---|
| Runtime compilation is obsolete from .NET 10, and does not support Razor components. So a component cannot load at run time. | The ASP.NET Core documentation "Razor file compilation" through Context7 |
| A call of `HtmlRenderer.RenderComponentAsync` must run in `Dispatcher.InvokeAsync`. | The ASP.NET Core documentation "Render Razor components outside of ASP.NET Core" through Context7 |
| `HtmlRenderer` needs no DI scope. It renders with the root provider of a container with no registration, and with a `HtmlRenderer` that a DI scope gives. The sync dispose of that scope works. `HtmlRenderer` implements `IDisposable` and `IAsyncDisposable`. | The probe |
| A console host with only the package reference needs only the runtime `Microsoft.NETCore.App`, in its `runtimeconfig.json`. The package brings 8 packages of the ASP.NET Core 10.0.14 release, each with the license MIT: `Microsoft.AspNetCore.Components.Web`, `Components`, `Components.Forms`, `Components.Analyzers`, `Authorization`, `Metadata`, `Microsoft.JSInterop`, and `Microsoft.Extensions.Validation`. | The probe, `project.assets.json`, and the `.nuspec` of each package |
| `HtmlRenderer` encodes a value with the `HtmlEncoder` of its service provider. With no encoder, `Ö` becomes `&#xD6;`. With `HtmlEncoder.Create(UnicodeRanges.All)`, `Ö` stays, and `<script>` becomes `&lt;script&gt;`. Literal markup in a component stays unchanged, for example `ő`, `&amp;`, and `Tom & Jerry`. | The probe |
| A culture that the code sets in `Dispatcher.InvokeAsync` applies to the render, also after an `await` in a component. The culture of the caller is the same after the render. A culture that the caller sets before the call also applies to the render. | The probe |
| An exception of a component reaches the caller of `RenderComponentAsync` with its own type, for example `FormatException`. A missing payload gives `NullReferenceException`, a payload of another type or an unknown parameter gives `InvalidOperationException`, and the renderer still renders after these errors. | The probe |
| 200 parallel renders on one renderer give the correct culture in each result. | The probe |
| One shared renderer keeps about 2 KB for each render until it is disposed: 39 MB after 20,000 renders, and 117 MB after 60,000. A new renderer for each render allocates about 4.7 KB and a shared renderer about 3.8 KB to 4.0 KB, and each takes about 5 µs. | The probe, with `GC.GetTotalMemory` and `GC.GetTotalAllocatedBytes` |
| A parameter of a base class works: a component with `@inherits RazorEmailComponent<Pay>` gets `Payload`. | The probe |
| The Razor SDK makes a class name from a file name and a namespace from a folder: `A.hu.body.razor` gives `A_hu_body`, `A.en-US.body.razor` gives `A_en_US_body`, and `42/A.hu.body.razor` gives `_42.A_hu_body`. Folder names change: `acme-1` to `acme_1`, `1acme` to `_1acme`, and `a.b` to `a_b`. | The probe |
| A component name that starts with a lowercase letter stops the build with RZ10011, for example `orderShipped.en.body.razor` and `hu.razor`. | The probe |
| The folders `acme-1` and `acme_1` with one file name each stop the Razor source generator with CS8785, and then no component of the project compiles. | The probe |
| MSBuild names an embedded resource in a folder in the same way: `42/A.hu.title.txt` gives `{prefix}._42.A.hu.title.txt`, and `acme-1` gives `acme_1`. | The probe |
| In `MsgHatch.Email.Tests.Unit`, the default resource names of MSBuild put the company folders at the place that `ScopeFolders.SegmentOf` gives: the embedded store finds `TemplateFiles/42/TestEvent.en.subject.txt` for the scope `42`. | The row `digits` of `FindAsync_ScopeFolder_GivesTheSubjectOfTheFolderOfTheScopeOrNull` |
| `IServiceProviderIsKeyedService.IsKeyedService(typeof(ITemplateStore), TenantKey.None)` is true for a store that `UseTenantTemplateStore` registers with `KeyedService.AnyKey`. | The row `a template store of each tenant` of `Validate_CompleteRazorSetup_Succeeds`, which fails when the check leaves out the keyed store |
| In xUnit v3, `TestContext.Current.TestMethod` is set when the test class is constructed, so a property initializer of a base class can read the name of the test method. | The engine contract tests of both engines, which use it for their message type |
| A Razor component of the test project renders `<p>@Payload.Name</p>` as exactly `<p>Client 1</p>`, with no whitespace before or after it. | The engine contract tests of `RazorEmailEngineUnitTests` |
| The 22 unit test projects pass 3,464 tests and skip 1 test: the path limit test of the named pipe signal on Windows. `MsgHatch.Email.Razor.Tests.Unit` passes 37 tests, and `MsgHatch.Email.Tests.Unit` 208. The solution builds with no errors and no warnings. | `pwsh ./coverage.ps1`, which runs each `tests/*.Tests.Unit` project, and `dotnet build MsgHatch.slnx` |
| Each of the commits 2 to 5 builds on its own with no errors and no warnings, and passes its unit tests: `MsgHatch.Email.Tests.Unit` (198 tests at commit 2, 208 at commits 3 to 5), `MsgHatch.Email.AmazonSES.Tests.Unit` (69), `MsgHatch.Email.Resend.Tests.Unit` (68), `MsgHatch.Subscriptions.Tests.Unit` at commit 2 (365), and `MsgHatch.Email.Razor.Tests.Unit` at commit 5 (37). | `dotnet build MsgHatch.slnx` and `dotnet test` in a temporary worktree at each commit, outside the repository |
| The line coverage of the unit tests is 99.3 %. `MsgHatch.Email` has 100 %, and `MsgHatch.Email.Razor` 98.2 %. The 2 lines with no test in `RazorEmailTemplate` give an error of the subject render to the caller. The placeholder template never gives an error at render, so no test can reach them. | `pwsh ./coverage.ps1` |
| Each new test failed first, or failed with a break of the code that it covers. The store rows failed on the code of phase 21 and with no rule of D201. The parts rows failed with no check of the `html` part, with one cache for both modes, and with the default language ignored. Each Razor test failed with one of 22 breaks, for example with no encoder, no culture, no default language, a subject with its own fallback, no company component, no rule of D201, no payload type check, no tenant store, no cancellation check, an engine that catches the exception of a component, and with each check of the startup validation left out. | A run of the tests with each break, after which the code was restored |

Commits:
1. "Record the decisions of the Razor email templates in the plan (D193 to D202)"
2. "Read the template of a company from its folder in the template stores"
3. "Prepare a placeholder template with only a subject and a text part"
4. "Name the message type of each engine contract test after its test method"
5. "Add the Razor email template engine"
6. "Record the commits and the checked facts of phase 22 in the plan"
7. "Record phase 22 as done in README and AGENTS.md"

Commit 2 holds item 1 with its tests and the new text of section 4.10. Commit 3 holds item 2. Commit 4 changes only `EmailTemplateEngineTestsBase`, and the placeholder tests pass with it. Commit 5 holds items 3, 4, and 5, the new projects in `MsgHatch.slnx`, and the pinned version in `Directory.Packages.props`. Each commit builds and passes its tests on its own: commits 2, 3, and 4 change only `MsgHatch.Email` and its test projects. Before the end of the phase, a worktree at each commit runs `dotnet build` of the changed projects and `dotnet test` of their unit test projects.

The implementation changed the plan in these points:
- The engine compares the class names exactly, not with no case. With no case, the companies `acme` and `ACME` share one template, and D201 does not allow that.
- The scan takes each class of the assembly that inherits `RazorEmailComponent<T>`, with no filter for the namespace and for an abstract class. The engine looks up only names in the root namespace and one segment below it, so such a filter changes no result, and no test can make it fail.
- The render also sets the UI culture of the route, for a component that reads resources. The test of the culture of the caller covers both cultures.
- The embedded templates of `MsgHatch.Email.Tests.Unit` get the default resource names of MSBuild, with no `LogicalName`, because a `LogicalName` of only the file name loses the company folder. The test data of the file store copies the folder `TemplateFiles` from the output folder. The scope rows also have a folder `acme-1`, a template in the folder above the root folder, and the scope `acme/../42`, so that each row fails when the rule of D201 is missing.
- The file store test `FindAsync_ScopeWithPathCharacters_FindsTheFileWithTheEscapedScope` becomes `FindAsync_TemplateWithTheScopeInItsFileName_IsNotRead`, because a scope with path characters has no folder (D201).
- The test of the pipeline uses the embedded store of the test project, with the subject files next to the components in the folder `EmailTemplates`, as in the layout of the owner (D198).
- More tests: the template store of a tenant, a cancelled render, the arguments of `UseRazorEmailTemplates`, the arguments of the new `PlaceholderEmailEngine` constructor, and a publisher host with a Razor registration and no templates. The setup tests are in `RazorEmailExtensionsUnitTests`.

Done when: the build has no errors and no warnings, all unit tests pass, and `pwsh ./coverage.ps1` passes.

After the phase, the owner required that a host adds email templates at run time, with no build and no deployment. A Razor component cannot meet this (D204), so the owner removed the Razor engine:
- `03ea3a7` "Remove the Razor email template engine" reverts commit 5.
- `c473fe8` "Remove the subject and text parts mode of the placeholder engine" reverts commit 3.
- The company folders of the template stores (commit 2, D199, D201) and the message types of the engine contract tests (commit 4) stay.
- The Liquid engine of D203 is the first item of "Later phases".

Checked facts (2026-11-15) for the removal and for the choice of the engine:

| Fact | Source |
|---|---|
| The newest version of `Microsoft.AspNetCore.Razor.Language`, the stand-alone Razor compiler, is 6.0.36, for `netstandard2.0`. `Microsoft.AspNetCore.Mvc.Razor.RuntimeCompilation` 11.0.0 depends on `Microsoft.CodeAnalysis.Razor` 6.0.0. `RazorLight` 2.3.1 targets at most `net6.0`, and has a license file, not a license expression. | The NuGet flat container API, with the `.nuspec` of each version |
| `Fluid.Core` 2.41.1 has the license MIT and targets `net10.0`. `Scriban` 7.6.1 has BSD-2-Clause and targets at most `net8.0`. `Handlebars.Net` 2.4.3 has MIT and targets `net10.0`. | The NuGet flat container API, with the `.nuspec` of each version |
| Fluid renders with a `TextEncoder`, for example an `HtmlEncoder`, which encodes each value. The filter `raw` and the tag `raw` turn this off. `TemplateContext.CultureInfo` sets the culture of one render, and the default is the invariant culture. A member access strategy controls which members of a model a template reads. `TemplateContext.CancellationToken` stops a render in Fluid 3, but 2.41.1 does not have it (checked facts of phase 23). | The Fluid documentation through Context7 |
| After the two reverts, the solution builds with no errors and no warnings. `MsgHatch.Email.Tests.Unit` passes 198 tests, `MsgHatch.Email.AmazonSES.Tests.Unit` 69, and `MsgHatch.Email.Resend.Tests.Unit` 68. | `dotnet build MsgHatch.slnx` and `dotnet test` after each revert |

### Phase 23: Liquid email templates

Goal: a host adds an email template, a language, or a company override at run time, with no build and no deployment: an operator copies a Liquid file into the template store (D203). The Liquid engine renders all parts of an email from `ITemplateStore`, next to the placeholder engine (D205, D206).

1. Make the template selector of `MsgHatch.Email` public (D205). `TemplateSelector` in `src/MsgHatch.Email/Templates/TemplateSelector.cs` becomes `public sealed class TemplateSelector(ITemplateStore? tenantStore, ITemplateStore? sharedStore, string defaultLanguage)` with `FindAsync(EmailTemplateRequest, CancellationToken)`. The constructor gives an `ArgumentException` for a default language that is null, empty, or only whitespace. The placeholder engine keeps it, and its fallback tests stay.
2. Change the base class test `PrepareAsync_TemplateWithAnUnknownPlaceholderName_GivesTemplateInvalid` of `EmailTemplateEngineTestsBase` into a test of the first error of the prepare and the render: `RenderAsync_TemplateWithAnUnknownName_GivesTemplateInvalidAtPrepareOrRender`. The placeholder engine finds an unknown name at prepare (D5), and the Liquid engine at render (D207). Both then pass the same test.
3. Add `src/MsgHatch.Email.Liquid` (D205), which references `MsgHatch.Email` and `Fluid.Core`:
   - `AsLiquidEmail(this PayloadBuilder<TEvent, TPayload> payload, string name, Action<ChannelBuilder<EmailMessage>>? configure = null)` calls `AsEmail` with one static engine factory, so the Liquid registrations of one payload type share one engine, and the check of two engines for one payload type applies (D62, D206). A payload type needs no `[PlaceholderPayload]` (D209).
   - The package needs no `Use` method, because its templates come from the template store of the setup methods of `MsgHatch.Email`. With the role `Consumer`, an `AsLiquidEmail` registration with no template store fails the startup validation, as a placeholder registration does.
   - The internal `LiquidEmailEngine<TPayload>` is a tenant service. `PrepareAsync` finds the source with `TemplateSelector` and the stores of its key (D123, D199). It parses the parts `subject` and `html`, which are required, and the optional part `text`, one time for each `TemplateKey` (D210). A missing part and a parse error give `Errors.TemplateInvalid`.
   - `RenderAsync` renders each part with the payload as the model (D209): the html with `HtmlEncoder.Create(UnicodeRanges.All)`, and the subject and the text with `NullEncoder.Default`. Each render gets the culture of the route, the time zone UTC, the `now` of the `TimeProvider`, and a limit of 100,000 steps (D210).
   - An unknown name (D207), the step limit, and a `render` or `include` tag (D208) give `Errors.TemplateInvalid`. An exception of the payload code reaches the caller.
   - The options of Fluid for a payload type are built one time, with the registered member types of D209.
4. Sections 4.1, 4.2, 4.7, 4.10, 4.11, and 5.5 of the design get the package. Section 4.10 replaces the paragraph "An engine with loops and conditions" with the Liquid engine. Section 4.11 gets the allocation of a Liquid render, about 700 B, as a measured cost outside the zero allocation target.

Tests:
- The selector of item 1: `TemplateSelector` with a default language of null, an empty string, or only whitespace gives an `ArgumentException`. The fallback tests of D123 in `PlaceholderEmailEngineUnitTests` stay unchanged and pass.
- The base class test of item 2 passes for the placeholder engine before and after the change.
- The engine contract: `LiquidEmailEngineUnitTests : EmailTemplateEngineTestsBase<IEmailTemplateEngine<OrderEmail>>` builds the engine with `AsLiquidEmail`, because the engine class is internal. A substitute store holds each `Seed`. The test data writes `{Name}` as `{{ Name }}`, and `{ShippedAt}` as `{{ ShippedAt | format_date: 'G' }}`, because Liquid writes a date in its own format.
- The rules of the Liquid engine, in `LiquidEmailEngineUnitTests`:
  - A parse error gives 422 at prepare. A missing `subject` or `html` part gives 422.
  - An unknown name gives 422 at render, and a property with a null value in `{% if Note %}` renders the `else` branch (D207).
  - A loop over the lines of an order renders each line, with no registration in the host (D209).
  - A template with 200,000 steps gives 422 (D210). A template with `render` and one with `include` each give 422 (D208).
  - The filter `raw` turns the encoding of the html off, and the subject and the text are not encoded.
  - `{{ 'now' | date: '%Y-%m-%d' }}` renders the date of the `FakeTimeProvider`, `2030-01-01`.
  - A source with the key of a parsed template uses the parsed template, and a source with a new version is parsed again.
  - The engine of a tenant takes the template from the template store of the tenant, and the request of the company `42` takes the template of the folder `42` (D123, D199).
- The setup: `AsLiquidEmail` with no template store fails the startup validation, and with a shared store or a store of each tenant it passes. A publisher host with an `AsLiquidEmail` registration and no template store passes. `AsEmail` with the placeholder engine and `AsLiquidEmail` for one payload type fail. Two `AsLiquidEmail` registrations of one payload type pass.
- Through the pipeline: `INotificationService.ProcessAsync` with an `AsLiquidEmail` registration and the embedded Liquid templates of the test project stores an email for each route, with a loop and a condition in the html.

Checked facts (2026-11-15) for the Liquid engine. The probe is a console app in a scratch folder, outside the repository, on Windows 11 build 26300 with the .NET SDK 10.0.404 and `Fluid.Core` 2.41.1:

| Fact | Source |
|---|---|
| `Fluid.Core` 2.41.1 targets `net10.0`, and depends there on `Parlot` 1.5.9 (BSD-3-Clause), `TimeZoneConverter` 7.2.0 (MIT), and `Microsoft.Extensions.FileProviders.Abstractions` 10.0.0 (MIT). The newest version is the prerelease 3.0.0-beta.9. | The NuGet flat container API, with the `.nuspec` of each version |
| The Fluid documentation of Context7 describes Fluid 3, not 2.41.1. Version 2.41.1 has a mutable `TemplateOptions`, no `TemplateOptionsBuilder`, no `ITemplateFileProvider`, and no `TemplateContext.CancellationToken`. So the fact of phase 22 that `TemplateContext.CancellationToken` stops a render is not true for 2.41.1. Its `FileProvider` is the synchronous `IFileProvider`. | A build of the probe against 2.41.1, and the XML documentation of the package |
| With the payload as the model, `{{Name}}` and `{{ Name }}` render the property. `{{ name }}` renders an empty text, so member names are case-sensitive. | The probe |
| With `HtmlEncoder.Create(UnicodeRanges.All)`, `Ödön Űr <script>` renders as `Ödön Űr &lt;script&gt;`. Literal text of the template stays unchanged, also `&amp;`. The filter `raw` turns the encoding off. With `NullEncoder.Default`, no value is encoded. | The probe |
| A `decimal` renders in the culture of the context: `1234,5` in `hu-HU`. A `DateTime` renders as `2030-01-02 15:04:05Z` in each culture. `format_date: 'G'` renders the same text as `DateTime.ToString(culture)` in `hu-HU` and `en-US`. | The probe |
| An unknown name renders an empty text by default. With `StrictVariables`, it gives a `FluidException`, and a property with a null value in `{% if Note %}` also gives a `FluidException`. The `Undefined` callback of `TemplateOptions` runs for the unknown name `Nmae`, and not for the null property `Note`. | The probe |
| `FluidParser.TryParse` gives false and a message with the position for `Hello {{ Name `. | The probe |
| `TemplateContext(model, options)` lets a template read the members of the model type with no registration. With `allowModelMembers: false`, nothing renders. The element type of a list property needs `MemberAccessStrategy.Register`, or each member renders an empty text. | The probe |
| `MaxSteps` 1,000 stops a loop of 100,000 steps with an `InvalidOperationException`. | The probe |
| `render` and `include` read a partial from `TemplateOptions.FileProvider`, which gets the names `Footer` and then `Footer.liquid`. A missing partial gives a `FileNotFoundException` at render. | The probe |
| 200 parallel renders of one parsed template, each with its own `TemplateContext`, give the correct culture and value in each result. | The probe |
| A render of a short html template allocates about 700 B and takes about 3 µs. | The probe, with `GC.GetTotalAllocatedBytes` |
| `TemplateOptions.Now` sets the value of `now`. | The probe |
| The `Undefined` callback also runs for an unknown member of an object, for example `{{ line.Prodcut }}` in a loop, and for each member of an object whose type has no registration. A callback that throws a `FluidException` stops the render with that exception. | A second probe (2026-11-15, during the build), and the rows of `RenderAsync_LiquidInTheHtml_GivesTheRuleOfTheRender` |
| Fluid writes a `Uri` and a `Version` as a string, so a member of them renders an empty text, with or without a registration. A `TimeZoneInfo`, a `CultureInfo`, and a `Type` stay objects: with no registration, a member read runs `Undefined`, and with a registration it renders the member. | The second probe |
| The step limit throws an `InvalidOperationException`, and a `render` or `include` tag with the default `NullFileProvider` throws a `FileNotFoundException`. The code of the assembly `Fluid` throws both, so `Exception.TargetSite` is in that assembly. An exception of a getter of the model reaches the caller unchanged, with the getter as its `TargetSite`. | The second probe |
| The default `TemplateOptions` has the local time zone, `MaxSteps` 0 (no limit), and a `NullFileProvider`. `TemplateContext.Now` sets the value of `now` for one context. The time zone changes a date with no zone, for example `'2030-06-01 10:00' \| date: '%z'`, and not a `now` in UTC. | The second probe, and the break of the time zone |
| Two renders with one `TemplateContext` share the steps of the step limit: two loops of 60,000 steps stop at the limit of 100,000. Each render has its own scope, so a variable of `{% assign %}` in the first render is unknown in the second. | The second probe |
| An unknown filter, for example `{{ Name \| nofilter }}`, writes the value with no filter and no error. | The second probe |
| `HtmlEncoder.Create(UnicodeRanges.All)` writes `+` as `&#x2B;`. `{{ Lines.size }}` gives the number of items of a list. | The rows of `RenderAsync_LiquidInTheHtml_GivesTheRuleOfTheRender`, and the pipeline test |
| The 22 unit test projects pass 3,464 tests and skip 1 test: the path limit test of the named pipe signal on Windows. `MsgHatch.Email.Liquid.Tests.Unit` passes 44 tests, and `MsgHatch.Email.Tests.Unit` 201. The solution builds with no errors and no warnings. | `pwsh ./coverage.ps1`, which runs each `tests/*.Tests.Unit` project, and `dotnet build MsgHatch.slnx` |
| The line coverage of the unit tests is 99.3 %. `MsgHatch.Email` and `MsgHatch.Email.Liquid` each have 100 %. | `pwsh ./coverage.ps1` |
| Each of the commits 2 to 4 builds on its own with no errors and no warnings, and passes its unit tests: `MsgHatch.Email.Tests.Unit` (201), `MsgHatch.Email.AmazonSES.Tests.Unit` (69), and `MsgHatch.Email.Resend.Tests.Unit` (68) at commits 2 and 3, and `MsgHatch.Email.Liquid.Tests.Unit` (44) and `MsgHatch.Email.Tests.Unit` (201) at commit 4. | `dotnet build MsgHatch.slnx` and `dotnet test` in a temporary worktree at each commit, outside the repository |
| Each new test failed first, or failed with a break of the code that it covers. The selector test failed with no check of the default language. The base class test failed with no check of an unknown placeholder name. Each Liquid test failed with one of 25 breaks, for example with no `Undefined` callback, no step limit, a step limit of 99,000, the local time zone, no element types, registered runtime types, no html encoder, the culture of the caller, the system clock, no parse cache, no tenant store, and no check of a template store. | The break scripts, outside the repository |

Commits:
1. "Record the decisions of the Liquid email templates in the plan (D205 to D210)"
2. "Make the template selector public for other engines"
3. "Check an unknown name of an engine contract test at prepare or at render"
4. "Add the Liquid email template engine"
5. "Record the commits and the checked facts of phase 23 in the plan"
6. "Record phase 23 as done in README and AGENTS.md"

Commit 2 holds item 1, and commit 3 holds item 2. Each changes only `MsgHatch.Email` or its test project, and the placeholder tests pass with it. Commit 4 holds items 3 and 4, the new projects in `MsgHatch.slnx`, and the pinned version in `Directory.Packages.props`. Before the end of the phase, a worktree at each commit runs `dotnet build MsgHatch.slnx` and `dotnet test` of the changed unit test projects.

The implementation changed the plan in these points:
- Commit 3 also changes the doc comment of `EmailTemplateEngineTestsBase`, which still named the removed Razor engine.
- The `Undefined` callback throws a `FluidException`, a type of Fluid, so the engine adds no exception type (section 4.12). The engine gives `Errors.TemplateInvalid` for a `FluidException`, and for an exception whose `TargetSite` is in the assembly `Fluid`: the step limit and a partial. An exception of a getter of the payload has the getter as its `TargetSite`, so it reaches the caller.
- The three parts of an email render with one `TemplateContext`, so the limit of 100,000 steps applies to all parts of the email together. Each part still renders in its own scope.
- D209 also registers a struct that is not a primitive type or an enum. A type of the .NET runtime is a type in the namespace `System` or in a namespace below it.
- The test of a runtime type reads a `TimeZoneInfo` and a `CultureInfo`. Fluid writes a `Uri` and a `Version` as a string, so a test with them passes also when the engine registers runtime types.
- More tests: the default language through `AsLiquidEmail`, a variable of the subject in the html, `now` and a date with no zone in UTC, a loop of 99,990 steps under the limit, and the encoded value in the html.

Done when: the build has no errors and no warnings, all unit tests pass, and `pwsh ./coverage.ps1` passes.

After the build, the owner asked that an unknown filter of a Liquid template gives an error (D211). Phase 23 has no tag yet, so these commits are part of phase 23:

1. `LiquidOptions` in `src/MsgHatch.Email.Liquid/LiquidOptions.cs` sets `StrictFilters = true`. Fluid then throws a `FluidException` for an unknown filter, and `LiquidEmailTemplate` already gives `Errors.TemplateInvalid` for it.
2. Section 4.10 of the design replaces the sentence "An unknown filter is not an error" with the rule of D211.

Tests, as new rows of `RenderAsync_LiquidInTheHtml_GivesTheRuleOfTheRender`:
- `{{ Name | upcse }}` gives 422 at render.
- `{{ Name | Upcase }}` gives 422, because filter names are case-sensitive.
- `{% assign x = Name | upcse %}{{ x }}` gives 422.
- `{% if Note %}{{ Note | upcse }}{% endif %}` with no note renders an empty text, because the branch does not run.
- `{{ Name | upcase }}` renders the name in upper case, encoded, so a known filter still works.

Checked facts (2026-11-16) for unknown filters. The probe is a console app in a scratch folder, outside the repository, with `Fluid.Core` 2.41.1:

| Fact | Source |
|---|---|
| With `TemplateOptions.StrictFilters`, an unknown filter throws a `FluidException` with the message `Undefined filter 'nofilter'` at render, from the assembly `Fluid`. The XML documentation of the option names an `InvalidOperationException`, but the probe gets a `FluidException`. | The probe |
| A filter in a branch that does not run gives no error. An unknown filter in `{% assign %}` gives the error. Filter names are case-sensitive, so `Upcase` is unknown. | The probe |
| The default filter collection of `TemplateOptions` has 72 filters, among them `raw` and `format_date`. | The probe |
| `Fluid.Ast.AstVisitor` is public. It finds the filters of an output, `if`, `unless`, `for`, `case`, `assign`, and `capture`, but not of the `{% liquid %}` tag. Liquid allows no filter in the condition of `if`. | The probe |
| The 22 unit test projects pass 3,469 tests and skip 1 test: the path limit test of the named pipe signal on Windows. `MsgHatch.Email.Liquid.Tests.Unit` passes 49 tests. The solution builds with no errors and no warnings. The line coverage is 99.3 %, and `MsgHatch.Email.Liquid` has 100 %. | `pwsh ./coverage.ps1` and `dotnet build MsgHatch.slnx` at commit 8 |
| Commit 8 builds on its own with no errors and no warnings, and passes `MsgHatch.Email.Liquid.Tests.Unit` (49) and `MsgHatch.Email.Tests.Unit` (201). | `dotnet build MsgHatch.slnx` and `dotnet test` in a temporary worktree at commit 8, outside the repository |
| The 3 rows of an unknown filter failed first, and they fail again with no `StrictFilters`. The row of a known filter fails with an empty filter collection. The row of a branch that does not run passes before and after the change: it records the limit of D211, and no break of the engine makes it fail. | The break script, outside the repository |

Commits:
7. "Record the decision of unknown Liquid filters in the plan (D211)"
8. "Give 422 for an unknown filter of a Liquid template"
9. "Record the checked facts of the unknown Liquid filters in the plan"

Commit 7 holds D211, this plan, and the decision range of AGENTS.md. Commit 8 holds items 1 and 2 with the tests. Commit 9 records the test results, the coverage, and the check of commit 8 in a temporary worktree. Each new test fails first, or fails with a break of the code that it covers.

Done when: the build has no errors and no warnings, all unit tests pass, and `pwsh ./coverage.ps1` passes.

### Phase 24: Template library

Goal: a template library that knows no channel, as `MsgHatch.Subscriptions` knows no channel (D212). Each channel renders its texts through one engine contract that another implementation can replace (D213), and the email channel is a thin layer on the library (D215). No package is released yet, so the phase changes the public API of `MsgHatch.Email` with no compatibility types.

1. Add `src/MsgHatch.Templates` (D212). It references `MsgHatch.Domain`, and its package includes `MsgHatch.SourceGeneration` as an analyzer, as `MsgHatch.Email` does today:
   - The template code of `MsgHatch.Email` moves there, in the namespaces `MsgHatch.Templates`, `MsgHatch.Templates.Placeholders`, and `MsgHatch.Templates.DependencyInjection`: `ITemplateStore`, `TemplateLookup`, `TemplateSource`, `TemplateKey`, `TemplatePartKind`, `ScopeFolders`, the file and embedded stores with `FileTemplateOptions` and its validator, `TemplateStoreLoggingWrapper`, `TemplateSelector`, the placeholder parser, renderer, cache, and payload types, and their log events with their event ids.
   - The generator reads the attribute `MsgHatch.Templates.Placeholders.PlaceholderPayloadAttribute` and writes `global::MsgHatch.Templates.Placeholders`.
   - `UseTemplateStore`, `UseEmbeddedTemplates`, `UseFileTemplates`, and `UseTenantTemplateStore` move to `MsgHatch.Templates.DependencyInjection`, with their checks of D62. With the role `Consumer`, each registration of a template engine needs a template store.
2. Change the contract to one text for each template (D213, D214):
   - `TemplateRequest(MessageType Type, string Language, string? Scope, string Part, TemplatePartKind Kind)`. `TemplateLookup` gets the same part and kind, and `TemplateSource` becomes `TemplateSource(TemplateKey Key, string Text)`.
   - `ITemplateEngine<TPayload>.PrepareAsync(TemplateRequest, CancellationToken)` gives `ValueTask<ErrorOr<ITemplate<TPayload>>>`, or `Errors.NotFound` when no template exists. `ITemplate<TPayload>.RenderAsync(TPayload, CultureInfo, CancellationToken)` gives `ValueTask<ErrorOr<string>>`. A template of the kind `Html` encodes each value. The route is no longer an argument, because no engine reads it.
   - The file store reads only `{RootPath}/[{CompanyFolder}/]{MessageType}.{Language}.{Part}.txt` or `.html`, and the embedded store reads the resource of the same name. `TemplateKey` is the key of one file. `TemplateSelector` finds one part with the lookups of D123, so each part falls back on its own.
   - `PlaceholderTemplateEngine<TPayload>` parses one text for each `TemplateKey`. A cache hit of a prepare allocates nothing, and a render allocates only its output string (section 4.11). `TemplateEngineLoggingWrapper<TPayload>` replaces the email engine wrapper.
3. The email layer (D215, D216):
   - `MsgHatch.Email` references `MsgHatch.Templates`. The email composer prepares `subject` (`PlainText`), `body` (`Html`), and `body` (`PlainText`) one time for each group of routes, and renders the three parts of each email into `RenderedEmail`. `Errors.NotFound` of the text body gives no text body. Each other error is the error of the email.
   - `AsEmail(name)` keeps the placeholder engine. `AsEmail(name, ITemplateEngineFactory engine)` replaces the overload with a factory delegate. Two registrations of one payload type with two engines fail the startup validation, as today.
   - `IEmailTemplateEngine`, `IEmailTemplate`, `EmailTemplateRequest`, `PlaceholderEmailEngine`, and `PlaceholderEmailTemplate` are removed.
4. Move the Liquid engine (D216). `src/MsgHatch.Email.Liquid` becomes `src/MsgHatch.Templates.Liquid`, which references only `MsgHatch.Templates` and `Fluid.Core`. `LiquidTemplateEngine<TPayload>` renders one text with the rules of D207 to D211, so the step limit applies to each part. `LiquidTemplates.Engine` is its `ITemplateEngineFactory`. `AsLiquidEmail` and the Liquid setup check are removed, because the check of item 1 covers them.
5. The examples get the new namespaces. Sections 4.1, 4.2, 4.7, 4.10, 4.11, and 5.5 of the design get the library. Section 4.11 keeps the measured numbers of phase 13, with a note that a template is now one part.

Tests:
- `tests/MsgHatch.Templates.Tests.Unit` gets the tests of the stores, the selector, and the placeholder engine from `MsgHatch.Email.Tests.Unit`, with `TemplateStoreTestsBase<TStore>` and `TemplateEngineTestsBase<TEngine>`, which replaces `EmailTemplateEngineTestsBase` and checks one part. The fallback rows of D123 check one part. A company folder with only `subject.txt` gives the subject of the company and the body of the default folder (D214). A part with no translation takes the default language.
- `tests/MsgHatch.Templates.Liquid.Tests.Unit` replaces the Liquid test project: the engine contract, the rows of the Liquid rules, and `LiquidTemplates.Engine`.
- `tests/MsgHatch.Email.Tests.Unit` keeps the email layer: the three parts of an email, no text body for a missing text part, `Errors.NotFound` for a missing subject or html body, the error of one part as the error of the email, `AsEmail` with a factory, the startup check of two engines for one payload type, and a pipeline test with the Liquid templates of the test project.
- The generator tests use the new namespace. The template benchmarks move to `tests/MsgHatch.Templates.Tests.Performance` and build. They do not run in this phase.
- Each new test fails first, or fails with a break of the code that it covers. Each moved test passes before and after its move.

Checked facts (2026-11-16). The probes are console apps in a scratch folder, outside the repository, with the .NET SDK 10.0.404:

| Fact | Source |
|---|---|
| A generic method with a constraint cannot implement an interface method with no constraint: CS0425. So the placeholder engine, whose writer needs `IPlaceholderPayload<TPayload>`, cannot implement `ITemplateEngineFactory.Create<TPayload>`. | A probe |
| C# cannot infer the type argument of a generic method group from the return type of the delegate: `AsEmail("x", Liquid.Engine)` gives CS0411. So an engine is selected with a factory object, not with a generic method. | A probe |
| Outside `MsgHatch.Email`, the examples and `MsgHatch.Subscriptions.Tests.Unit` use `MsgHatch.Email.Placeholders` in 4 files and `UseEmbeddedTemplates` in 4 setups. The generator names `MsgHatch.Email.Placeholders` in 2 constants. `tests/MsgHatch.Email.Tests.Performance` has 5 files with template code. | A search of the repository |
| Each of the 9 breaks of the contract change fails the right test, for example a missing text part as an error, the html of a plain text route, one cache entry for both kinds, the file of each kind as `.txt`, a scoped lookup with no part, and the Liquid encoder for each kind. Each of the 2 breaks of the move fails the right test: no store check for an engine registration, and a selector with no tenant store. The 2 breaks of the render errors fail the new test. | The break scripts, outside the repository |
| Each of the commits `dcc5e0a`, `b52e686`, and `52ac7d5` builds on its own with no errors and no warnings, and passes its unit tests: at `dcc5e0a` `MsgHatch.Email.Tests.Unit` (219), `MsgHatch.Email.Liquid.Tests.Unit` (48), `MsgHatch.Subscriptions.Tests.Unit` (365), `MsgHatch.Email.AmazonSES.Tests.Unit` (69), and `MsgHatch.Email.Resend.Tests.Unit` (68); at `b52e686` `MsgHatch.Templates.Tests.Unit` (136), `MsgHatch.Email.Tests.Unit` (83), `MsgHatch.Email.Liquid.Tests.Unit` (48), and `MsgHatch.SourceGeneration.Tests.Unit` (24); at `52ac7d5` `MsgHatch.Templates.Liquid.Tests.Unit` (48), `MsgHatch.Templates.Tests.Unit` (136), and `MsgHatch.Email.Tests.Unit` (83). | `dotnet build MsgHatch.slnx` and `dotnet test` in a temporary worktree at each commit, outside the repository |
| The 23 unit test projects pass 3,489 tests and skip 1 test: the path limit test of the named pipe signal on Windows. `MsgHatch.Templates.Tests.Unit` passes 136 tests, `MsgHatch.Email.Tests.Unit` 86, and `MsgHatch.Templates.Liquid.Tests.Unit` 48. The solution builds with no errors and no warnings. The line coverage is 99.3 %, and `MsgHatch.Templates`, `MsgHatch.Templates.Liquid`, and `MsgHatch.Email` each have 100 %. | `pwsh ./coverage.ps1` and `dotnet build MsgHatch.slnx` at `e32aa14` |

Commits:
1. "Record the decisions of the template library in the plan (D212 to D217)"
2. "Move the template code of MsgHatch.Email into MsgHatch.Templates"
3. "Render one text for each template with a replaceable engine"
4. "Move the Liquid engine into MsgHatch.Templates.Liquid"
5. "Record the commits and the checked facts of phase 24 in the plan"
6. "Record phase 24 as done in README and AGENTS.md"

Commit 2 holds item 1 and its moved tests and benchmarks, and changes no behavior. Commit 3 holds items 2 and 3, and the Liquid engine of `MsgHatch.Email.Liquid` implements the new contract in it. Commit 4 holds item 4. Item 5 goes with the commit whose code it describes. Before the end of the phase, a worktree at each commit runs `dotnet build MsgHatch.slnx` and `dotnet test` of the changed unit test projects.

The implementation changed the plan in these points:
- The commits 2 and 3 change places. The contract change comes first, as `dcc5e0a` "Render one text for each template with a replaceable engine", because the placeholder engine implemented the email contract with internal parser types, so a move with no change of behavior was not possible. The move follows as `b52e686`, and the Liquid move as `52ac7d5`. A test commit `e32aa14` "Test the render error of each part of an email" follows, because the coverage showed that no test gave a render error of the html body or of the text body.
- The first try of the contract commit made a partial commit `9d51d31`, because `git add` stopped at a path that `git rm` had staged. That commit did not build. It was local and not pushed, so it was amended to `dcc5e0a`.
- `RenderedEmail` is removed, because the composer builds the `EmailMessage` from the three output strings.
- The library gives a channel the public method `AddTemplateEngine<TPayload>(registration, engine)`, which registers the engine of a payload type with its logging wrapper and its startup checks. `TemplateSelector.For(tenantServices, key)` and `PlaceholderTemplates.Engine<TPayload>` build an engine from a container with no channel. The email setup check `EmailSetup` moves into the library as `TemplateSetup`.
- With the role `Consumer`, each registration of an engine needs a template store, also with a custom engine factory (item 1). The test of a custom engine with no store now expects the error.
- The startup check of the Liquid package goes away in commit 3 already, because the check of `AddTemplateEngine` failed the same setup a second time.
- The tests of the template setup methods stay in `EmailExtensionsUnitTests`, because they check the methods with an email registration. The template benchmarks stay in `MsgHatch.Email.Tests.Performance`, because the benchmark of the email composer uses the same store and payload.
- The route is no longer an argument of a render, so the composer test of the route trace is removed. The engine tests of a missing part move to the email layer, and the Liquid row of a variable of the subject is removed, because each part is a template of its own.
- D214 shows in three tests: a Hungarian email with no Hungarian text part now gets the English text body (`NotificationServiceUnitTests`, `OutboxDispatcherUnitTests`, and the example P2 of `docs/subscription-domain.md`, whose text now says so).

Done when: the build has no errors and no warnings, all unit tests pass, and `pwsh ./coverage.ps1` passes.

After the phase, the owner asked for two more changes. The tag `phase-24` includes both commits:
- `5f969b0` "Share the log level rule of the wrappers from MsgHatch.Domain". `ErrorLogLevels` in `MsgHatch.Domain.Failures` is now public (section 4.15). The copies in `MsgHatch.Email`, `MsgHatch.Templates`, and `MsgHatch.Subscriptions` are removed. The private `LevelOf` of the broker client wrapper is removed too.
- `6878fa2` "Cache only the found sources in the file template store". A missing file has no read to skip, so the file store does not cache a miss (section 4.10). The contract test of a missing template now also checks that the result is not an error, because `ErrorOr.Value` gives null for an error too.
- After both commits, 3,492 unit tests pass, 1 is skipped, and the line coverage is 99.3 %.

### Phase 25: HTTP API of the templates

Goal: an operator lists, reads, writes, and deletes the templates of a store over HTTP, with no build, no deployment, and no access to the folders of the host (D217). The engine of the payload type checks each written text before the store keeps it, so a bad text gives 422 and the store keeps the old text (D219). `MsgHatch.Templates.AspNetCore` maps the endpoints, as `MsgHatch.Subscriptions.AspNetCore` does for the subscriptions. No package is released yet, so the phase changes the public API of `MsgHatch.Templates` with no compatibility types.

1. Check a template text (D219):
   - `ITemplateEngine<TPayload>` gets `ValueTask<Error?> CheckAsync(TemplateLookup lookup, string text, CancellationToken ct)`. It checks the text of one part as `PrepareAsync` does after a store read, with no store read and no cache entry. A bad text gives `Errors.TemplateInvalid`.
   - `PlaceholderTemplateEngine<TPayload>` parses and binds the text with `TemplateParser`, so a syntax error and an unknown placeholder give the error (D5).
   - `LiquidTemplateEngine<TPayload>` parses the text, and walks the parsed tree with `Fluid.Ast.AstVisitor`. A filter that the filter collection of `LiquidOptions<TPayload>` does not have (D211), and a `render` or `include` tag (D208), give the error. An unknown name stays an error at render (D207), because the check has no payload. A filter or a tag in a `{% liquid %}` tag stays an error at render, because the visitor does not enter that tag (checked facts of phase 23).
   - `TemplateEngineLoggingWrapper<TPayload>` logs each check with the next event ids of the area 2000 to 2099. A check that passes logs at the Debug level. The test engines of the email tests implement the new method.
2. Write the templates of a file template store (D218, D223):
   - `ITemplateWriter` in `MsgHatch.Templates`: `ListAsync(TemplateQuery query, CancellationToken ct)` gives `ErrorOr<IReadOnlyList<TemplateEntry>>`, `SaveAsync(TemplateLookup lookup, string text, long expectedVersion, CancellationToken ct)` gives `ErrorOr<TemplateEntry>`, and `DeleteAsync(TemplateLookup lookup, CancellationToken ct)` gives `Error?`. `TemplateEntry(TemplateLookup Lookup, long Version)`. `TemplateQuery(MessageType? Type = null, string? Scope = null)`, where a null value matches each value.
   - A store is writable when it implements `ITemplateWriter`. `FileSystemTemplateStore` implements it. `EmbeddedResourceTemplateStore` does not. For a writable store, the logging wrapper also implements `ITemplateWriter`. It logs each save and each delete at the Information level, and each list at the Debug level, never with the text.
   - A save writes the file of `TemplateFiles.PathOf`. So the company folder comes from `ScopeFolders.FolderOf` (D201), and no request can leave the template folder. The store creates a missing company folder. It writes the text into a temporary file in the same folder, and moves that file over the file of the lookup.
   - The version is the last write time of the file in ticks. When it is not later than the version before the save, the store sets it one tick after that version. So each save gives a new `TemplateKey`, and the parse caches of both engines parse the new text.
   - `expectedVersion` is the version that the caller read, or 0 for a new file. Another version gives `Errors.Conflict` (D79). One write lock for each store makes the check of the version and the move atomic in one process. The lock has the comment `ponytail: one write lock for each store, and two processes on one folder can race between the check and the move; a lock file if two operators write one part at the same time`.
   - `DeleteAsync` deletes the file. A missing file is not an error.
   - `ListAsync` reads the root folder and each company folder, or only the folder of `query.Scope`. It gives one entry for each file whose name `TemplateFiles` makes. The new public method `ScopeFolders.ScopeOf(folder)` gives the scope of a folder name, the reverse of `FolderOf`. The store skips each folder and each file whose name the library does not make from its own parts, for example the temporary file of a save, or a folder `Acme` with a capital letter.
3. Manage the templates of a tenant (D220, D222):
   - `PayloadBuilder<TEvent, TPayload>` gets the public property `MessageType Type`.
   - `AddTemplateEngine` becomes an extension method of `PayloadBuilder<TEvent, TPayload>`: `AddTemplateEngine(string registration, IReadOnlyList<TemplatePart> parts, Func<IServiceProvider, TenantKey, ITemplateEngine<TPayload>> engine)`, with `TemplatePart(string Name, TemplatePartKind Kind)`. A part list that is empty, or a part name that is not a name of ASCII letters, digits, and `_` that starts with a letter, gives an `ArgumentException`. The email layer declares `subject` (`PlainText`), `body` (`Html`), and `body` (`PlainText`).
   - `ITemplateManager` in `MsgHatch.Templates.Management` is a tenant service. Each template setup method and `AddTemplateEngine` registers it one time. The manager of `TenantKey.None` uses the shared store. The manager of a tenant uses only the template store of that tenant. Its methods:
     - `GetTemplatesAsync(TemplateQuery query, CancellationToken ct)` calls `ITemplateWriter.ListAsync`.
     - `GetTemplateAsync(TemplateLookup lookup, CancellationToken ct)` calls `ITemplateStore.FindAsync` with the exact lookup, with no fallback, so it works also on the embedded store. A miss gives `Errors.NotFound`.
     - `SaveTemplateAsync(TemplateLookup lookup, string text, long expectedVersion, CancellationToken ct)` validates the request, checks the text with the engine of each payload type that has a registration of the message type, and then calls `ITemplateWriter.SaveAsync`.
     - `DeleteTemplateAsync(TemplateLookup lookup, CancellationToken ct)` validates the lookup, and calls `ITemplateWriter.DeleteAsync`. It accepts each part, also a part that no registration declares (D220).
   - Validation gives `Errors.ValidationFailed`, and calls no store, in these cases:
     - The language is not a culture that `CultureInfo.GetCultureInfo` knows, as for a subscription (section 4.17).
     - The scope is not a valid `CompanyId`, or its folder name has more than 255 characters.
     - The part is not a name.
     - A save has a part and a kind that no registration of the message type declares (D220).
     - A save has a text with more than 1,000,000 characters.
     - The store of the key is not an `ITemplateWriter`, for a list, a save, or a delete.
   - A save of a message type with no registration of a template engine gives `Errors.NotFound`. A key with no template store gives `Errors.NotFound`.
   - The manager has no logging wrapper of its own: the store wrapper logs each change, and the engine wrapper logs each check.
4. Add `src/MsgHatch.Templates.AspNetCore` (D224). It references `MsgHatch.Templates` and the framework `Microsoft.AspNetCore.App`. `MapMsgHatchTemplates(this IEndpointRouteBuilder routes, string prefix = "/templates")` maps these endpoints, and returns the `RouteGroupBuilder`. The library adds no authorization.

   | Method | Path | Body | Success |
   |---|---|---|---|
   | GET | `{prefix}?messageType=&companyId=` | none | 200 with the entries: `messageType`, `language`, `companyId`, `part`, `kind`, and `version` |
   | GET | `{prefix}/{messageType}/{language}/{part}/{kind}?companyId=` | none | 200 with the entry and its `text` |
   | PUT | `{prefix}/{messageType}/{language}/{part}/{kind}?companyId=` | `text` and `version` | 200 with the saved entry |
   | DELETE | `{prefix}/{messageType}/{language}/{part}/{kind}?companyId=` | none | 204 |

   - Each route takes the optional query parameter `tenantId`. The endpoint resolves `ITemplateManager` with `TenantKey.For(tenantId)`, and with `TenantKey.None` when the parameter is missing (D126).
   - `kind` is `PlainText` or `Html`. An invalid message type, part, kind, company id, or tenant id gives 400, and calls no manager.
   - The endpoints read and write each body with their own source-generated `TemplateEndpointJson`: camelCase names, enum values as strings, and the required properties `text` and `version`. A `PUT` with a content type that is not JSON gives 415 (D156). Invalid JSON and a missing required property give 400.
   - `Errors.ValidationFailed` gives 400, `Errors.NotFound` gives 404, `Errors.Conflict` gives 409, `Errors.TemplateInvalid` gives 422, and each other error gives 500. The body is a `ProblemDetails` with the error name as the title and the error message as the detail.
   - A response never has the template id, because the id of the file store is a path on the host.
5. The example app (D221, D225):
   - The build copies `examples/ExampleApp/Templates` to the output folder, in place of the embedded resources. The app selects `UseFileTemplates` on the folder `Templates` of `AppContext.BaseDirectory`.
   - The app maps `MapMsgHatchTemplates("/templates")` with the policy `TemplateAdmin`, which needs the role of its name.
   - `tests/ExampleApp.Tests.Unit` copies the templates into its temporary folder, so a test write never changes the build output.
6. Sections 4.2, 4.7, 4.10, 4.15, 4.16, 5.1, and 5.5 of the design get the writer, the check, the manager, and the package. A new section 4.22 "Template administration" describes the manager and the endpoints, as section 4.20 does for the registry.

Tests:
- The check, in `TemplateEngineTestsBase<TEngine>`: a valid text gives null, and a text with a syntax error gives 422. The placeholder engine: an unknown placeholder gives 422, and a check reads no store.
- The Liquid check, in `LiquidTemplateEngineUnitTests`: `{{ Name | upcse }}`, `{{ Name | Upcase }}`, `{% assign x = Name | upcse %}`, `{% render 'Footer' %}`, and `{% include 'Footer' %}` give 422. `{{ Name | upcase }}` gives null. `{{ Nmae }}` and `{% liquid echo Name | upcse %}` give null, and the next render of them gives 422, so the tests record the limits of D219.
- The logging wrapper logs a check that passes at the Debug level, and a failed check with the error code, and never the text.
- The writer contract, in `TemplateWriterTestsBase<TStore>`, which `FileSystemTemplateStoreWriterUnitTests` builds on a temporary folder:
  - A save with the version 0 makes the file, and `FindAsync` then gives the text with the new version.
  - A save with an old version, and a save with the version 0 of an existing file, give 409 and do not change the file.
  - A save after the last write time of the file is set one hour into the future gives a version later than that time.
  - Ten parallel saves with the same expected version give one entry and nine conflicts.
  - A delete removes the file, and a delete of a missing file gives null.
  - The list gives the entries of the root folder and of the company folders, filters by message type and by scope, and skips other files, the temporary file of a save, and a folder `Acme`.
  - The company ids `ACME`, `acme-1`, `..`, and a GUID write into their escaped folders, and no file is written outside the root folder.
- `ScopeFolders.ScopeOf` gives back each scope of the rows of `FolderOf`, and null for a name that `FolderOf` does not make.
- The setup: the shared file store and a file store of each tenant resolve as an `ITemplateWriter` with and without logging. The embedded store does not. `AddTemplateEngine` with no parts, or with a part name that is not a name, gives an `ArgumentException`.
- The manager, in `TemplateManagerUnitTests`, with a file store on a temporary folder and the placeholder engine:
  - A save gives the entry, and the next prepare of the engine renders the new text.
  - A save with an unknown placeholder gives 422, and writes no file.
  - A save of a part or a kind that no registration declares gives 400. A delete of such a part removes the file.
  - A save of a message type with no registration gives 404.
  - An unknown language, an invalid company id, a company id whose folder name is too long, and a text of 1,000,001 characters each give 400.
  - A list, a save, and a delete on the embedded store give 400, and a read of an embedded template gives its text.
  - The manager of a tenant writes into the store of the tenant, and not into the shared store. A tenant with no template store gives 404.
- The Liquid manager check, in `MsgHatch.Templates.Liquid.Tests.Unit`: a save of a text with an unknown filter gives 422, and writes no file.
- The endpoints, in `tests/MsgHatch.Templates.AspNetCore.Tests.Unit`, on a `TestServer` with an `ITemplateManager` substitute for each key:
  - Each route calls the matching manager method one time, with the lookup of the path and the query.
  - `tenantId` selects the manager of the tenant.
  - A `PUT` with `text/plain` gives 415. Invalid JSON and a missing `version` give 400.
  - An invalid path value or query value gives 400, and calls no manager.
  - Each error type gives its status code and a `ProblemDetails` with the error name.
  - The JSON of a list, a read, and a save has the exact field names and enum values, and no template id.
- The example app: a token with no role `TemplateAdmin` gives 403. With the role, a `PUT` of a template followed by a `GET` gives the new text.
- Each new test fails first, or fails with a break of the code that it covers. Each changed test passes before and after its change.

Checked facts (2026-11-17). The probes are console apps in a scratch folder, outside the repository, on Windows 11 build 26300 with the .NET SDK 10.0.404 and `Fluid.Core` 2.41.1:

| Fact | Source |
|---|---|
| `Fluid.Ast.AstVisitor` has the protected virtual methods `VisitFilterExpression`, `VisitRenderStatement`, and `VisitIncludeStatement`, and the public `VisitTemplate(IFluidTemplate)`. `FilterExpression.Name` gives the name of a filter, and `FilterCollection.TryGetValue` finds a filter of the options. | A probe, with reflection on the assembly `Fluid` |
| The walk finds a filter in an output, an `assign`, a branch of `if` that does not run, `unless`, `for`, `capture`, `case`, `echo`, and the second filter of a chain. It finds no filter in `raw` and `comment`, and none in a `{% liquid %}` tag. Liquid allows no filter in the condition of `if`, of `for`, or of `cycle`: each one is a parse error. | The probe, and the rows of `CheckAsync_LiquidInAnHtmlPart_GivesTheRuleOfTheCheck` |
| With the default `FluidParser`, a `{% liquid %}` tag runs no statement: `{% liquid echo Name %}` and `{% liquid render 'Footer' %}` render an empty text with no error. A tag of several lines with `assign` and a filter is a parse error. | A second probe, and the rows of `RenderAsync_LiquidInAnHtmlPart_GivesTheRuleOfTheRender` |
| `CultureInfo.GetCultureInfo(name, predefinedOnly: true)` gives the invariant culture for an empty text, and the names `hu`, `hu-HU`, and `en-US` for `HU`, `hu-hu`, and `en-US-x-test`. It throws `CultureNotFoundException` for `xx`, `xx-ZZ`, `hu-HUU`, and `iv`. With no `predefinedOnly`, `xx` and `xx-ZZ` are cultures. | A probe |
| `File.Move(source, target, overwrite: true)` replaces a file, and the file then has the last write time of the moved file. `File.SetLastWriteTimeUtc` sets the exact ticks. After a time one hour in the future, a move gives an earlier time, so the version needs the rule of one tick after the version before the save. | A probe, and `SaveAsync_FileWithALastWriteTimeInTheFuture_GivesTheVersionOneTickAfterThatTime` |
| On Windows, a move over a file that a reader holds open with `FileShare.Read`, also with `FileShare.Delete`, throws `UnauthorizedAccessException`. | A probe, and `SaveAsync_FileThatAReaderHoldsOpen_GivesUnavailableAndLeavesNoTemporaryFile` |
| `ScopeFolders.FolderOf` writes the hex digits of an escape as capital letters, so it writes them with `^`: `../outside` has the folder `%2E%2E%2^foutside`. `ScopeOf` gives back each scope. | The rows of `SaveAsync_CompanyId_WritesIntoItsEscapedFolderInsideTheRootFolder` and `ScopeFoldersUnitTests` |
| On Windows, `Directory.CreateDirectory("Acme")` gives the existing folder `acme`. | The first run of `ListAsync_FolderThatNoCompanyHas_IsSkipped` |
| MSBuild copies the `None` items with `CopyToOutputDirectory` of the referenced `ExampleApp` into the output folder of `ExampleApp.Tests.Unit`. | The build output of the test project |
| Each of the commits `7b33ee8`, `9e9b890`, `321dd82`, `719bdd5`, `52f7687`, and `a7ed8cf` builds on its own with no errors and no warnings, and passes its unit tests: at `7b33ee8` `MsgHatch.Templates.Tests.Unit` (167), `MsgHatch.Templates.Liquid.Tests.Unit` (73), and `MsgHatch.Email.Tests.Unit` (87); at `9e9b890` `MsgHatch.Templates.Tests.Unit` (234); at `321dd82` `MsgHatch.Templates.Tests.Unit` (280), `MsgHatch.Templates.Liquid.Tests.Unit` (77), `MsgHatch.Email.Tests.Unit` (92), and `MsgHatch.Domain.Tests.Unit` (1,449); at `719bdd5` `MsgHatch.Templates.AspNetCore.Tests.Unit` (46); at `52f7687` `ExampleApp.Tests.Unit` (39); at `a7ed8cf` `MsgHatch.Templates.Tests.Unit` (283). | `dotnet build MsgHatch.slnx` and `dotnet test` in a temporary worktree at each commit, outside the repository |
| The 24 unit test projects pass 3,724 tests and skip 1 test: the path limit test of the named pipe signal on Windows. `MsgHatch.Templates.Tests.Unit` passes 283 tests, `MsgHatch.Templates.Liquid.Tests.Unit` 77, `MsgHatch.Templates.AspNetCore.Tests.Unit` 46, `MsgHatch.Email.Tests.Unit` 92, and `ExampleApp.Tests.Unit` 39. The solution builds with no errors and no warnings. The line coverage is 99.3 %. `MsgHatch.Templates` has 99.5 %, and `MsgHatch.Templates.AspNetCore`, `MsgHatch.Templates.Liquid`, and `MsgHatch.Email` each have 100 %. | `pwsh ./coverage.ps1` and `dotnet build MsgHatch.slnx` at `a7ed8cf` |
| Each new test failed first, or failed with one of 76 breaks of the code that it covers: 11 breaks of the check, 23 of the writer, the scope folders, and the file names, 25 of the manager, the setup, and the email parts, 12 of the endpoints, 2 of the example app, and 3 of the test commit. For example: no tree walk, an empty filter collection, no version check, no write lock, no tick after the version, no round trip of a folder name, no check of a part, the shared store for a tenant, the engine of `TenantKey.None` for a tenant, no 422, no 415, a kind with no case, and no template policy. The break of the configured template folder of the example wrote its text into the build output of the test project. The file was deleted, and the build copied it again. | The break scripts, outside the repository |

Commits:
1. "Record the decisions of the template HTTP API in the plan (D218 to D225)"
2. "Check a template text with the engine of its payload type"
3. "Write the templates of a file template store"
4. "Manage the templates of a tenant with a check before each write"
5. "Add the HTTP endpoints of the templates"
6. "Use a file template store and the template endpoints in the example app"
7. "Record the commits and the checked facts of phase 25 in the plan"
8. "Record phase 25 as done in README and AGENTS.md"

Commit 2 holds item 1, commit 3 item 2, commit 4 item 3, commit 5 item 4 with the new projects in `MsgHatch.slnx`, and commit 6 item 5. Item 6 goes with the commit whose code it describes. Before the end of the phase, a worktree at each of the commits 2 to 6 runs `dotnet build MsgHatch.slnx` and `dotnet test` of the changed unit test projects. The build first checks `Fluid.Ast.AstVisitor`, the move of a file over another file, and the change of a last write time with probes in a scratch folder, outside the repository.

The implementation changed the plan in these points:
- Fluid 2.41.1 runs no statement of a `{% liquid %}` tag with the parser of the engine: also `{% liquid echo Name %}` renders an empty text. So the plan sentence "a filter or a tag in a `{% liquid %}` tag stays an error at render" was not true. Commit 2 changes D219 and section 4.10, and the rows of the Liquid tests record that such a tag renders an empty text, also with an unknown filter or a `render` tag in it.
- The engine wrapper logs a rejected text (`Errors.TemplateInvalid` of `CheckAsync`) at the Information level, because it is the input of an operator, not a fault of the system. Section 4.15 has this as a second exception of the log level rule.
- The manager checks the language more strictly than a subscription: the language is not empty, and is the name of its predefined culture. `CultureInfo.GetCultureInfo(name, predefinedOnly: true)` gives the invariant culture for an empty text, and accepts `HU`, `hu-hu`, and `en-US-x-test` with the names `hu`, `hu-HU`, and `en-US`. A send looks for the file of the language as written, so these spellings give 400.
- A save checks the text only with the engines of the registrations that declare the part and the kind, not with each engine of the message type. An engine of another part never renders that text.
- The endpoints check only the values that need a type: the message type, the kind, and the tenant id. The manager checks the language, the part, and the company id, so an invalid part or company id gives 400 from the manager, and each rule has one place.
- A list of the file store also skips a file name with an empty language or an empty part.
- The email channel holds its part names and its part list in `EmailChannel`, and the composer uses the same constants, so the parts of an email are in one place.
- `AddTemplateEngine` moved to the payload builder, so `TemplateEngineLoggingWrapperUnitTests` and `EngineHost` register the engine with the new test helper `AddOrderEmailEngine`, which adds a message type with a substitute loader.
- The test of ten parallel saves starts each save with `Task.Run`, because a save of the file store completes synchronously, so `Task.WhenAll` alone ran them one after another. With no write lock, the test then fails.
- The test of a folder that no company has uses the folder `Initech`. On Windows, `Directory.CreateDirectory("Acme")` gives the folder `acme` of another test of the class, because the file system ignores the case of a name.
- The other example tests read the templates of the build output of `ExampleApp.Tests.Unit`, where MSBuild copies the `Templates` folder of the referenced example app. Only the tests that write a template use a copy in a temporary folder.
- More tests: the Liquid manager test with a parse error, the email parts test in `EmailExtensionsUnitTests`, and the one-time registration of the manager for each template setup method.
- The row of `TemplateWriterTestsBase` in section 5.5 went with commit 4, not commit 3.
- Section 5.1 gets no line: its tree has no project of the phases 21 to 24, so one line of phase 25 alone would not make it complete. A later change can bring the tree up to date.
- A test commit `a7ed8cf` "Test a blocked delete, a read with an empty scope, and a store error of the template manager" follows commit 6, because the coverage showed three paths with no test. The catch of an I/O error in the list of the file store still has no test: a unit test cannot make a folder that the operating system refuses to list on each platform.

Done when: the build has no errors and no warnings, all unit tests pass, and `pwsh ./coverage.ps1` passes.

### Phase 26: query and command interfaces

Goal: each management API gets a query interface and a command interface (D231), one error contract (D233), and stateless rules that run first (D234). The HTTP bodies move into contracts packages (D227, D228), an error type gets its identity from its code (D238), and the packages of the API boundary become AOT-compatible (D237). So the HTTP clients of phase 27 need no change of a core package. No package is released yet, so the phase changes the public API with no compatibility types. The first two commits of this phase hold the plan of phases 27 and 28.

1. Split the subscription manager (D231):
   - `ISubscriptionQueries` and `ISubscriptionCommands` in `MsgHatch.Subscriptions.Management` get the methods of `ISubscriptionManager`, with the same signatures and documentation. `ISubscriptionManager` goes away.
   - `SubscriptionManager` implements both interfaces. The logging wrapper becomes one wrapper for each interface, with the same event ids.
   - The endpoints of `MsgHatch.Subscriptions.AspNetCore` use the queries for a read. An update and a delete of a `/me` route also use the queries, because they read the owner first (D154).
   - `ExampleApp`, `WolverineExample.Consumer`, and the tests use the new interfaces.
2. Split the template manager (D231): `ITemplateQueries` and `ITemplateCommands` in `MsgHatch.Templates.Management` get the methods of `ITemplateManager`. `ITemplateManager` goes away, `TemplateManager` implements both interfaces, and the template endpoints use them.
3. Give the template queries the parts and the check of a draft (D240, D241):
   - Check first, before the code: the parse error of Fluid 2.41.1 has a line and a column that the engine can read with no parse of the message text.
   - `ITemplateEngineFactory` gets `string Name`: `placeholder` for the placeholder engine, and `liquid` for `LiquidTemplates.Engine`.
   - `ITemplateEngine<TPayload>.CheckAsync` gives `ErrorOr<IReadOnlyList<TemplateIssue>>`. The placeholder engine and the Liquid engine give one issue for each problem that they find today, and the Liquid engine adds the line and the column of a parse error.
   - `ITemplateQueries` gets `GetTemplatePartsAsync(MessageType? type, CancellationToken ct)`, which gives `TemplatePartInfo(MessageType Type, TemplatePart Part, IReadOnlyList<string> Engines)` for each declared part (D220), and `CheckTemplateAsync`. A save with an issue gives `Errors.TemplateInvalid` with the message of the first issue, as today.
   - The template endpoints map `GET {prefix}/parts` and `POST {prefix}/{messageType}/{language}/{part}/{kind}/check`.
4. Select an implementation of each interface (D231):
   - `UseSubscriptions` registers the in-process `ISubscriptionQueries`, `ISubscriptionCommands`, and `IRoutingVerifier` as the defaults. Each template setup method and `AddTemplateEngine` register the in-process `ITemplateQueries` and `ITemplateCommands` as the defaults, one time.
   - `UseSubscriptionQueries`, `UseSubscriptionCommands`, `UseRoutingVerifier`, `UseTemplateQueries`, and `UseTemplateCommands` take a factory `Func<IServiceProvider, TenantKey, TService>`. Each one replaces the default of its interface only, adds the logging wrapper of its package, and calls `Setup.Select`.
   - So two selections of one interface give the existing setup error "… select an implementation of …". The order of the setup calls does not matter.
   - Each interface stays a scoped tenant service (D126).
5. Run the stateless rules first (D234):
   - `SubscriptionDraftRules.Check(SubscriptionDraft draft)` in `MsgHatch.Subscriptions.Management` gives `Error?` for these rules: the owner matches its level. An opt-out has no settings, is for the scope users, and is not mandatory. A channel subscription has a channel and settings. A user subscription is for the scope users. A mandatory subscription is a default or company subscription for the scope users. Named users are 1 to 100 different users.
   - `TemplateLookupRules` in `MsgHatch.Templates.Management` has `Check(TemplateLookup lookup)` and `CheckText(string text)`: the scope is a valid `CompanyId`, its folder name has at most 255 characters, the part is a name, and the text has at most 1,000,000 characters.
   - A null argument gives an `ArgumentNullException` in each implementation.
   - The managers run these rules first. Then the template manager checks the language. Then each manager runs the checks that need the registry, the directory, the store, or the engines, in their current order. So an input that breaks a rule and another check gives the error of the rule.
6. Give each error type its identity from its code (D238): `ErrorType` compares and hashes by `Code` only. `Errors.Find(int code)` gives the type of a code of `Errors`, or null.
7. Write the errors of the HTTP APIs (D233):
   - Add `src/MsgHatch.Api.Contracts`. It references `MsgHatch.Domain`, and has the record `ErrorTypeBody(int Code, string Name, bool IsTransient)` with `From(ErrorType type)`, `ToErrorType()`, and its source-generated JSON context. `ToErrorType()` gives the type of `Errors.Find` for a known code.
   - `src/Shared/ErrorProblems.cs` is the internal class `ErrorProblems`, with `int StatusCodeOf(ErrorType type)`, and `Error ErrorOf(int statusCode, ErrorTypeBody? errorType, string? detail)` with the rules of D233 for a body with no `errorType`. `MsgHatch.Subscriptions.AspNetCore` and `MsgHatch.Templates.AspNetCore` compile it, and reference `MsgHatch.Api.Contracts`.
   - The routes of `MsgHatch.Subscriptions.AspNetCore` and `MsgHatch.Templates.AspNetCore` write each error with `title`, `detail`, the status of `StatusCodeOf`, and the extension member `errorType`. `Unavailable` then gives 503 in place of 500, and `Rejected`, `Expired`, and `RateLimited` give 403, 410, and 429.
   - The delivery and registry endpoints of `MsgHatch.AspNetCore` keep their table. A later phase changes them.
8. Move the HTTP contract (D227, D228, D229):
   - Add `src/MsgHatch.Subscriptions.Api.Contracts` and `src/MsgHatch.Templates.Api.Contracts`. Each one references its core package and `MsgHatch.Api.Contracts`, and the `.AspNetCore` package of its API references it.
   - The body records, the JSON contexts `SubscriptionEndpointJson` and `TemplateEndpointJson`, and `SettingsJson` move into the contracts packages. The template records become public.
   - The route paths move into the internal classes `SubscriptionApiRoutes` and `TemplateApiRoutes` in `src/Shared`, which the `.AspNetCore` packages compile. No contracts package has a route path, a status code, an HTTP type, or an exception type.
   - Each record gets public mappings in both directions. A mapping from the wire checks each string with `Create`, and gives `Errors.SerializationFailed` for a value that is not valid.
   - `JsonChannelSettings(JsonElement Json)` in `MsgHatch.Subscriptions.Api.Contracts` is a `ChannelSettings`. The mapping of a response gives it for a channel with no settings type in the registry, and the mapping of a request writes its JSON with no change. The server still gives `Errors.ValidationFailed` for the settings of a channel with no settings type.
   - `RequestValues` and `Caller` stay in `MsgHatch.Subscriptions.AspNetCore`.
9. Allow a host with no role (D230): `MsgHatchOptions` accepts `MsgHatchRoles.None`. The setup check gives an error for `None` with a registered message type.
10. Make the packages of the API boundary AOT-compatible (D237):
   - Check first, before the code: set `IsAotCompatible` on each package of D237 that exists after step 8, and record the warnings of each package in the checked facts. Also check that `EnableRequestDelegateGenerator` works in a class library with the framework reference `Microsoft.AspNetCore.App`.
   - `MsgHatch.Domain` replaces its 4 `MakeGenericType` calls with code that the compiler sees, for example a generic method of the registration that knows `TEvent`.
   - `MsgHatch.Subscriptions.AspNetCore` and `MsgHatch.Templates.AspNetCore` set `EnableRequestDelegateGenerator`.
   - Each package of D237 builds with `IsAotCompatible` and no warning.
11. Sections 4.2, 4.7, 4.12, 4.15, 4.16, 4.17, 4.18, 4.22, 5.1, 5.2, and 5.5 of the design get the contracts packages, the interfaces, the selections, the parts and the check of a draft, the rules, the error contract, the identity of an error, and the AOT setting.

Tests:
- The test base classes `SubscriptionQueriesTestsBase<T>`, `SubscriptionCommandsTestsBase<T>`, `RoutingVerifierTestsBase<T>`, `TemplateQueriesTestsBase<T>`, and `TemplateCommandsTestsBase<T>` hold the use cases of the current tests of the managers and the verifier. The in-process subclass of each one only builds the implementation.
- The selection:
  - The defaults resolve with no selection.
  - A selection replaces only its interface, before and after the setup method of the defaults.
  - Two selections of one interface give the setup error.
  - Each selection has its logging wrapper with `EnableLogging`, and none without.
- The parts and the check of a draft: `GetTemplatePartsAsync` gives each declared part with the names of its engines. `CheckTemplateAsync` gives no issue for a valid text, the issues of each engine for a text that is not valid, the line and the column of a Liquid parse error, and stores nothing. A save of a text with an issue still gives `TemplateInvalid` and 422.
- The rules: a row for each rule of each rule class. An input that breaks a rule and a check with state gives the error of the rule. An unknown language with a part that is not a name gives the error of the part.
- The identity of an error: two types with one code and other names are equal and have one hash. `Errors.Find` gives each type of `Errors` for its code, and null for an unknown code. `ErrorTypeBody.From(type).ToErrorType()` gives the same instance for each type of `Errors`, and an equal type for a type of the consumer.
- The contracts packages: no contracts assembly references an assembly whose name starts with `Microsoft.AspNetCore` or is `System.Net.Http`, and none has a public type that derives from `Exception`.
- `ErrorProblems`:
  - Each type of `Errors` gives the status of D233.
  - `ErrorOf(StatusCodeOf(type), body, detail)` gives an error equal to the original error, for each type of `Errors` and for a type of the consumer.
  - The rows of a body with no `errorType` give the types of D233.
- The endpoints: each error type gives its status, its `ProblemDetails`, and the member `errorType`.
- The contract records: the existing JSON tests of the endpoints pass with no change. A domain value mapped to a response and back gives an equal value, with typed settings and with `JsonChannelSettings`. A response with an invalid id gives `SerializationFailed`.
- `MsgHatchRoles.None` starts a host with no message type, and gives the setup error with one.
- AOT: the build of each package of D237 is the test, because `IsAotCompatible` turns on the analyzers, and each warning is an error.
- Each new test fails first, or fails with a break of the code that it covers. Each changed test passes before and after its change.

Checked facts (2026-11-18). The probes are console apps in a scratch folder, outside the repository, on Windows 11 build 26300 with the .NET SDK 10.0.404 and `Fluid.Core` 2.41.1:

| Fact | Source |
|---|---|
| `FluidParser.TryParse` and `Parse` give a parse error only as text: the message, then ` at (line:column)` at the end of its first line, and for most errors the lines `Source:` and the line of the text. `Fluid.ParseException` has no position, no inner exception, and no data. | A probe with 6 texts |
| `FluidParser.Grammar.TryParse(new FluidParseContext(text), ...)` gives a Parlot `ParseError` with a `TextPosition` for a grammar error, for example `{% for %}` at 1:7. An unknown tag, for example `{% endif %}` with no `if`, throws `Fluid.ParseException` from the parser with only a message (D243). | The probe |
| The positions of Fluid start at 1: `a\n\nb {{ x \| }}` gives 3:9, `{% for %}` 1:7, `ab\ncd {% endif %}` 2:12, `line1\nline2 {% if x %}` 2:17, and `{{ 'x }}` 1:3. | The probe, and the rows of `CheckTemplateAsync_LiquidHtmlBody_GivesTheLineAndTheColumnOfAParseErrorOfFluid` |
| `IsAotCompatible` on the 8 packages of D237 that exist after step 8 gave these warnings before the fixes. `MsgHatch.Domain`: IL2026 for 10 `[Range(typeof(TimeSpan), ...)]` and `[MaxLength]` attributes of options, IL2091 for 12 calls of `ActivatorUtilities.CreateInstance<T>` and `ServiceDescriptor.Singleton<TService, TImplementation>` with a type parameter, IL2055, IL2072, and IL3050 for the closed open router of `MessageRegistration`, IL2070 and IL3050 for the router type check of `UseRouter`, and IL3050 for the message shapes of `MsgHatchJson`. `MsgHatch.Subscriptions`: IL2026 for 1 range and IL2091 for 3 calls. `MsgHatch.Templates`: IL2091 for 2 calls. `MsgHatch.Subscriptions.AspNetCore` and `MsgHatch.Templates.AspNetCore`: IL2026 and IL3050 for each of their 8 and 6 `Map…(string, Delegate)` calls. The three contracts packages: none. | The build of each package with `-p:TreatWarningsAsErrors=false` |
| `EnableRequestDelegateGenerator` works in a class library with `<FrameworkReference Include="Microsoft.AspNetCore.App" />`: with it, both `.AspNetCore` packages build with no warning of their own, also for a handler cast to `Delegate`. | The builds of the two packages |
| The options validator generator writes the file-local copies `__SourceGen__RangeAttribute` and `__SourceGen__MaxLengthAttribute`, and the generated validators check the rules with these copies, with no reflection on the `System.ComponentModel.DataAnnotations` attributes. | The generated `Validators.g.cs` of `MsgHatch.Domain` with `EmitCompilerGeneratedFiles` |
| `PlaceholderTemplates.Engine<TPayload>` needs `TPayload : IPlaceholderPayload<TPayload>`, so it cannot implement `ITemplateEngineFactory.Create<TPayload>`, which has no constraint. | The compiler |
| A substitute of an interface whose method returns `ValueTask<ErrorOr<T>>` gives `default(ErrorOr<T>)` for an unconfigured call, which is the error `Uninitialized`. The template tests configure each engine substitute to give no issue. | The first run of the template tests after step 3 |
| The 27 unit test projects pass 4,024 tests and skip 1 test: the path limit test of the named pipe signal on Windows. `MsgHatch.Domain.Tests.Unit` passes 1,455 tests, `MsgHatch.Subscriptions.Tests.Unit` 408, `MsgHatch.Templates.Tests.Unit` 357, `MsgHatch.Subscriptions.AspNetCore.Tests.Unit` 147, `MsgHatch.Templates.AspNetCore.Tests.Unit` 69, `MsgHatch.Templates.Liquid.Tests.Unit` 91, `MsgHatch.Api.Contracts.Tests.Unit` 60, `MsgHatch.Subscriptions.Api.Contracts.Tests.Unit` 50, and `MsgHatch.Templates.Api.Contracts.Tests.Unit` 14. The line coverage of the production code is 99.1 %. | `pwsh ./coverage.ps1` on the content of `898899d` |
| Each new test failed first, or failed with a break of the code that it covers: the routes of the parts and the check (14 tests failed with no routes), the position of a Liquid parse error (3 rows), the default rule of `AddDefaultTenantService` (3 rows), the order of the rules of the subscription manager (4 rows) and of the template manager (3 tests), the identity of an error type by its code (2 tests), the member `errorType` of the template endpoints (13 tests), two mappings of the subscription contracts (2 tests), and the 3 tests of the role `None` before the change. | The breaks, each one reverted after its run |
| `MsgHatch.Data.MongoDb.Tests.Integration` passes 335 tests and `MsgHatch.Subscriptions.Data.MongoDb.Tests.Integration` 50, on the MongoDB of the local settings. The first run of the store tests failed 1 test, because its entry of `NumbersEvent` came from the plain constructor and had no shape (D245), so the commit `Build the numbers entry of the MongoDB tests with its shape` follows commit 14. The EF Core integration tests did not run: their local settings name a SQL Server that is not available, because the container `dev-mssql` exited before the phase, and the phase starts or stops no container. | `dotnet test` of each integration project |

Commits:
1. "Record the decisions of the HTTP API clients in the plan (D227 to D235)"
2. "Align the plan of the HTTP APIs with contracts packages, generated clients, AOT, and admin UIs (D236 to D242)"
3. "Split the subscription manager into queries and commands"
4. "Split the template manager into queries and commands"
5. "Give the template queries the parts and the check of a draft"
6. "Select the implementation of each management interface"
7. "Run the stateless rules of the managers first"
8. "Compare error types by their code"
9. "Write each error of the management APIs with its error type"
10. "Move the HTTP bodies of the management APIs to contracts packages"
11. "Allow a host with no role and no message type"
12. "Make the packages of the API boundary AOT-compatible"
13. "Record the commits and the checked facts of phase 26 in the plan"
14. "Record phase 26 as done in README and AGENTS.md"

Commit 3 holds item 1 (`c995fb1`), commit 4 item 2 (`6980149`), commit 5 item 3 (`25ad7df`), commit 6 item 4 (`b8c3eea`), commit 7 item 5 (`b5cc2e8`), commit 8 item 6 (`0416280`), commit 9 item 7 (`9eab401`), commit 10 item 8 (`e69cbfa`), commit 11 item 9 (`c31b4e9`), and commit 12 item 10 (`898899d`). Item 11 goes with the commit whose code it describes. The solution build had no errors and no warnings at the commits 3 to 10 and 12, and the unit test projects of the changed code passed at each commit. At commit 11, only the domain projects were built and tested. Commits 9 and 10 add the projects of the contracts packages and their test projects to `MsgHatch.slnx`.

The implementation changed the plan in these points:
- Fluid 2.41.1 gives a parse error only as text, with ` at (line:column)` at the end of the first line of its message. The grammar of `FluidParser` gives a Parlot `ParseError` with a position for most errors, but an unknown tag, for example `{% endif %}` with no `if`, throws `Fluid.ParseException` with only a message. So the check-first item of step 3 fails, and the Liquid engine reads the position from the text of the message (D243, Recommended).
- The placeholder engine has no factory object, because its payload type needs the constraint `IPlaceholderPayload<TPayload>`. So `PlaceholderTemplates.EngineName` is the constant `placeholder`, and `AddTemplateEngine` takes the name of the engine as a parameter. `AsEmail` gives `PlaceholderTemplates.EngineName` or `ITemplateEngineFactory.Name`.
- Each engine gives one issue for the first problem that it finds, as each engine finds one problem today. A check with issues logs the event 2016 with the number of the issues, at the Information level, and no message of an issue.
- `Setup.Select` is internal to `MsgHatch.Domain`, so the builder gets the public methods `AddDefaultTenantService`, which registers a default only when no registration of the service type exists, and `UseTenantService`, which records the selection, removes each registration of the service type, and registers the factory. The selection methods of the packages call them.
- Each selection method also takes `string? setupMethod = null`, as `UseSubscriptionStore` does, so that a client package of phase 27 gives its own name to the setup error.
- The template package had no logging wrapper of the manager (section 4.22). The selections need one (step 4), so `TemplateQueriesLoggingWrapper` and `TemplateCommandsLoggingWrapper` wrap the default and each selection, with the event ids 2017 to 2028 (D244, Recommended).
- `TemplateLookupRules` also has `Check(TemplateQuery)`, which checks the scope of a list, because `GetTemplatesAsync` takes a query and no lookup.
- `SubscriptionManager.GetSubscriptionsAsync` gives an `ArgumentNullException` for a null query, as the other methods do. Before, the store got the null.
- `TemplateSaveRequest` and `TemplateCheckRequest` hold only the text and the version, which are domain values already, so they get no mapping. Each other body record gets a mapping in both directions.
- `ChannelResponse.ToChannelDescriptor(registry)` gives a private descriptor type of the contracts package, with the settings type of the newest entry `Settings:{channel}`, or `ChannelSettings` (D229). So the client of phase 27 can use this mapping in place of its own `HttpChannelDescriptor`.
- `RoutingCheckResponse.ToCheck(registry)` reads the trace with the entry `Trace:Subscription` of the registry of the host. A host with no such entry, for example a host with only API clients and no `UseSubscriptions`, gets each row with no trace.
- `SettingsJson` is public, because the server reads the settings of a request with it, and the server is in another assembly. Its server read keeps `Errors.ValidationFailed`, and the mappings from the wire give `JsonChannelSettings` or `Errors.SerializationFailed`.
- The contracts tests are in `tests/MsgHatch.Api.Contracts.Tests.Unit`, `tests/MsgHatch.Subscriptions.Api.Contracts.Tests.Unit`, and `tests/MsgHatch.Templates.Api.Contracts.Tests.Unit`, one for each contracts package. The first one compiles `src/Shared/ErrorProblems.cs` to test the internal class with no `InternalsVisibleTo`.
- The 4 `MakeGenericType` calls of `MsgHatch.Domain` close an open generic type that only a `Type` object names: the open router of `UseRouter`, and the message type of a content type entry. So `UseRouter` takes an `IOpenRouterFactory`, whose generic method `Create<TEvent>` makes the router, and the entries of messages come from `ContentTypeEntry.ForReceivedMessage<TEvent>` and `ForOutgoingMessage<TEnvelope>`, which give each entry an internal shape with the typed code (D245, Recommended). The open router types of the tests become `TestOpenRouter.Factory` and `TestOpenRouter.Failing`. The test of an open router with a constraint becomes a test of a factory that cannot make the router, and the test of a type that is not an open generic router becomes a test of a null factory.
- A test that builds the entry of a message with the plain constructor of `ContentTypeEntry` gets an entry with no shape, so the test entries of `TestContentTypes` and of the numbers event of the MongoDB tests use `ForReceivedMessage` and `ForOutgoingMessage`.
- The type parameters that reach `ActivatorUtilities.CreateInstance<T>` or `ServiceDescriptor.Singleton<TService, TImplementation>` get `[DynamicallyAccessedMembers(PublicConstructors)]`, for example `UseInboxStore<TStore>` and `WithRouter<TRouter>`.
- The `[Range(typeof(TimeSpan), ...)]` and `[MaxLength]` attributes of the options give IL2026, because their constructors need reflection. The source-generated validators check these rules with their own generated copies of the attributes, `__SourceGen__RangeAttribute` and `__SourceGen__MaxLengthAttribute`, with no reflection. So each such property gets `[UnconditionalSuppressMessage("Trimming", "IL2026")]` with this reason.

Done when: the build has no errors and no warnings, all unit tests pass, and `pwsh ./coverage.ps1` passes.

### Phase 27: HTTP API clients

Goal: a host calls the subscription and template management APIs of another host through the interfaces of phase 26 (D227). A consumer cannot see which implementation it uses: the same input gives the same result and the same error (D233, D234). A host can read over HTTP and write in process, or the reverse, or use one implementation for both (D231).

1. Check first that a routing verification changes no stored subscription (D232). If it does, the verifier goes with the commands, and the plan changes before the code.
2. Add the generator of the HTTP clients to `MsgHatch.SourceGeneration` (D236):
   - The internal attributes, which the generator adds with `RegisterPostInitializationOutput`: one on an internal interface with the type of a JSON context, and one on each method with the HTTP method and the route.
   - A parameter whose name is in the route is a route value. One parameter with the body attribute is the body. Each other parameter, except the last `CancellationToken`, is a query value, which a request leaves out when it is null. A route value or a query value is a string, a `Guid`, a number, a `bool`, or an enum, which the request writes with its name.
   - A method returns `Task<ErrorOr<TResponse>>`, or `Task<Error?>` for a success with no body. The generator writes an internal sealed class with a constructor that takes the `HttpClient`. It finds the `JsonTypeInfo` of each body in the JSON context, and calls `ErrorProblems.ErrorOf` for each failure (D233).
   - An interface or a method that the generator cannot write gives an error diagnostic with its own id, for example a route value with no parameter, a second body, or a type that is not in the JSON context.
3. Add `src/MsgHatch.Templates.Api.Client` (D227, D236). It references `MsgHatch.Templates.Api.Contracts`, the package `Microsoft.Extensions.Http`, and `MsgHatch.SourceGeneration` as an analyzer. It compiles `src/Shared/TemplateApiRoutes.cs` and `src/Shared/ErrorProblems.cs`, and sets `IsAotCompatible` (D237):
   - `TemplateApiClientOptions` from the section `MsgHatch:TemplateApiClient`, with a source-generated validator: `BaseAddress`, a required absolute URI with no default, `Prefix`, with the default `/templates` of `MapMsgHatchTemplates`, and `Timeout`, from 1 second to 10 minutes, with the default 30 seconds.
   - `UseTemplateApiClient` selects the queries and the commands. `UseTemplateQueriesApiClient` selects the queries, and `UseTemplateCommandsApiClient` selects the commands. Each method takes `Action<TemplateApiClientOptions>? configure = null` and `Action<IHttpClientBuilder>? configureHttp = null`, and has an overload with `Uri baseAddress`. The host adds its handlers with `configureHttp`, for example the authentication. The name of the HTTP client stays internal. Each method calls the selection methods of phase 26.
   - The internal interface `ITemplateApi` has a method for each route of D224, D240, and D241, and the generator writes `TemplateApi`.
   - The internal adapters `HttpTemplateQueries` and `HttpTemplateCommands` implement the interfaces of phase 26. Each method runs `TemplateLookupRules` first, maps the domain values to the bodies, adds `tenantId` when the key has a tenant, calls `TemplateApi`, and maps the response back.
   - The API has no template id (D224), so `TemplateSource.Key.Id` is a stable id from the lookup. A caller reads it as opaque, and sends back only the version.
4. Add `src/MsgHatch.Subscriptions.Api.Client` (D227, D236) in the same way:
   - `SubscriptionApiClientOptions` from the section `MsgHatch:SubscriptionApiClient`, with the default `Prefix` `/subscriptions` of `MapMsgHatchSubscriptions`. It compiles `src/Shared/SubscriptionApiRoutes.cs`.
   - `UseSubscriptionApiClient` selects the queries, the commands, and the verifier. `UseSubscriptionQueriesApiClient` selects the queries and the verifier. `UseSubscriptionCommandsApiClient` selects the commands.
   - The internal interface `ISubscriptionApi` has the routes of section 4.17 with no `/me`. A `/me` route narrows each query to the signed-in user, and a browser calls it (D154). The internal adapters `HttpSubscriptionQueries`, `HttpSubscriptionCommands`, and `HttpRoutingVerifier` call the generated `SubscriptionApi`. Each command runs `SubscriptionDraftRules` first.
   - `GetChannelsAsync` gives an internal `HttpChannelDescriptor`, with the settings type of the registry entry of the channel, or `typeof(ChannelSettings)` (D229).
   - A create is not idempotent. The design tells the host not to retry a `POST`.
5. Logging: `IHttpClientFactory` logs the URI of each request, and the query can hold a user id or a company id. A test checks the log of .NET 10. If the log holds the query, the setup method calls `RemoveAllLoggers()` on its HTTP client, and the logging wrappers of phase 26 log each call.
6. Add the section 4.23 "HTTP API clients" to the design, with the generator and the setup of a Blazor admin UI (D235): `AddMsgHatch` with `MsgHatchRoles.None`, `UseSubscriptionApiClient()`, `UseTemplateApiClient()`, and a token handler through `configureHttp` of both. In Interactive Server mode, a handler of `IHttpClientFactory` runs in its own DI scope, so it reads the token through a circuit services accessor. Phase 28 adds the admin UIs. Sections 4.2 and 5.1 get the two packages.

Tests, in `tests/MsgHatch.SourceGeneration.Tests.Unit`, `tests/MsgHatch.Templates.Api.Client.Tests.Unit`, and `tests/MsgHatch.Subscriptions.Api.Client.Tests.Unit`:
- The generator: a row for each diagnostic. An interface of each supported shape compiles with no warning, also with `IsAotCompatible`.
- The public types of each client package are only its options, their validator, and its setup class. No public member has a type of `System.Net.Http`.
- The HTTP subclass of each test base class of phase 26. A `TestServer` maps the endpoints on a real store, and the HTTP client of the client host uses the handler of the `TestServer` as its primary handler.
- Parity: the same failing inputs run on both implementations, and `local.Error with { Exception = null }` equals the error of the client. No test asserts the text of a message.
- The mixed hosts: reads over HTTP and writes in process on one store, and the reverse. A write in process followed by a read over HTTP gives the new version.
- Validation before HTTP: a handler counts the requests, and each rule gives `ValidationFailed` with 0 requests.
- The errors of D233:
  - A body with `errorType`.
  - A 401 and a 403 with a default problem body.
  - A 404 of a wrong prefix gives `Exception`.
  - A handler that throws `HttpRequestException` gives `Unavailable`.
  - A cancelled call gives `OperationCancelled`.
  - A 200 with a body that does not parse gives `SerializationFailed`.
- A service of a tenant sends `tenantId`, and the service of `TenantKey.None` sends none.
- The settings: typed settings make a round trip. A channel with no settings type gives `JsonChannelSettings`, and an update sends its JSON back with no change.
- The setup:
  - No base address, and a relative base address, give an options error at start.
  - Two selections of one interface give the setup error.
  - A host with `MsgHatchRoles.None` and only the clients starts.
- No log record holds a user id, a company id, or a template text.
- Each new test fails first, or fails with a break of the code that it covers.

Checked facts (2026-11-18). The checks ran on Windows 11 build 26300 with the .NET SDK 10.0.404 and `Microsoft.CodeAnalysis.CSharp` 5.0.0:

| Fact | Source |
|---|---|
| A routing verification changes no stored subscription. `RoutingVerifier` calls only `ISubscriptionStore.QueryAsync`, and runs the routing on the `InMemorySubscriptionStore` copy of `VerificationRun`. So the verifier goes with the queries (D232), and the check-first item of step 1 holds. | `RoutingVerifier.cs` and `VerificationRun.cs`, and the example X7 over HTTP |
| `IHttpClientFactory` of .NET 10 logs the URI of each request with the query as `*`, for example `Start processing HTTP request PUT http://localhost/templates/Requests/en/subject/PlainText?*`. So step 5 adds no `RemoveAllLoggers()`. With the switch `System.Net.Http.DisableUriRedaction`, the log holds the query, and the log test of the template client fails. | The log tests of both clients, and one run with the switch |
| An HTTP route cannot hold an empty segment. The in-process template manager gives `ValidationFailed` for an empty language, and a request with an empty language gets the 404 of the framework, so the client gave `Exception` (D246). | The row "an empty language" of `TemplateManagementTestRows.InvalidLookupRows` |
| The JSON of the settings has no type. Before D247, the server read the settings of the type of another channel as the settings of the channel, so the HTTP subclass of `SubscriptionCommandsTestsBase` failed 2 rows of rule 2.3.4: `M11` and the email settings on the channel `Pager`. | The first run of `HttpSubscriptionCommandsUnitTests` |
| The endpoint of the verification rejected an empty language, but the in-process verifier gave a report for it (D248). | The first run of `SubscriptionApiClientParityUnitTests` |
| `AddEmbeddedAttributeDefinition` of `IncrementalGeneratorPostInitializationContext` exists in `Microsoft.CodeAnalysis.CSharp` 5.0.0, and adds the source `Microsoft.CodeAnalysis.EmbeddedAttribute.cs`. | The hint names of the generator tests |
| A source-generated JSON context has a `JsonTypeInfo<T>` property also for each type that its body types reach, for example `String` in `TemplateEndpointJson`. So the rows of `MSGHATCH010` use `Uri`. The generator finds the properties only in the metadata of a referenced assembly, because one generator does not see the output of the System.Text.Json generator in the same compilation. | The generator tests |
| Both client packages, with the generated code, build with `IsAotCompatible` and no warning. The generator tests check the errors and the warnings of the C# compiler, with no trim analyzer. | The build of each client package |
| A minimal API route `/templates` matches the generated URI `templates` relative to the base address `http://localhost/`, and a base address with a path, for example `https://api.example.com/api/`, keeps its path. | The HTTP subclasses, and `UseTemplateApiClient_OptionsFromTheConfiguration_SendsEachRequestToTheBaseAddressAndThePrefix` |
| The unit test projects pass 4,310 tests and skip 1 test: the path limit test of the named pipe signal on Windows. `MsgHatch.SourceGeneration.Tests.Unit` passes 62 tests, `MsgHatch.Templates.Tests.Unit` 360, `MsgHatch.Templates.Api.Client.Tests.Unit` 103, `MsgHatch.Subscriptions.Tests.Unit` 418, `MsgHatch.Subscriptions.Api.Contracts.Tests.Unit` 56, `MsgHatch.Subscriptions.AspNetCore.Tests.Unit` 150, and `MsgHatch.Subscriptions.Api.Client.Tests.Unit` 123. The line coverage of the production code is 99.0 %. | `pwsh ./coverage.ps1` on the content of `0150113` |
| The client packages compile `src/Shared/ErrorProblems.cs` and use only `ErrorOf`, so `StatusCodeOf` has 12 lines with no test in each client assembly. The adapters and the setup classes have no line with no test, and the generated code is not part of the coverage, as each `*.g.cs` file. | The coverage report of `pwsh ./coverage.ps1` |
| Each new test failed first, or failed with a break of the code that it covers: the 16 diagnostic rows (no report of a diagnostic), the compile test of the shapes (no `#nullable enable`), the 21 tests of the generated client (a wrong separator, a wrong prefix, no `errorType`, no `detail`, the status 500, no catch of `JsonException`, and no mapping of a cancellation, a timeout, or an `HttpRequestException`), the 3 rows of the empty language of `TemplateLookupRules` before the rule, the tests of both clients (no selection, a wrong prefix, no rules, no tenant, no options rules, an internal validator, a changed default prefix, and no check of a null item), the endpoint rows and the contract tests of `settingsType` before D247, the rows of the empty language of the verifier and the parity row before D248, and the log tests (the switch `System.Net.Http.DisableUriRedaction`). | The breaks, each one reverted after its run |

Commits:
1. "Add the generator of the HTTP API clients"
2. "Add the HTTP client of the template management API"
3. "Name the settings type in a subscription request"
4. "Check a routing verification request with rules first"
5. "Add the HTTP client of the subscription management API"
6. "Describe the HTTP clients and the setup of an admin UI in the design"
7. "Record the commits and the checked facts of phase 27 in the plan"
8. "Record phase 27 as done in README and AGENTS.md"

Commit 1 holds item 2 (`a484703`), commit 2 item 3 with D246 (`d24513d`), commit 3 D247 (`f0fb4e6`), commit 4 D248 (`4f8c81b`), commit 5 item 4 (`23ba5f3`), and commit 6 item 6 (`0150113`). Item 1 and item 5 are checks, and their results are in the checked facts. The unit test projects of the changed code passed at each commit, and the solution build had no errors and no warnings at commit 6. Commits 2 and 5 add the client projects and their test projects to `MsgHatch.slnx`.

The implementation changed the plan in these points:
- The generated class takes the `HttpClient` and the prefix of the route group, because the prefix is an option of the host. The relative URI is the prefix and the route, so a base address with a path keeps its path.
- The attributes of the generator are `HttpApi`, `HttpCall`, and `HttpBody` in the namespace `MsgHatch.Http`, with `Microsoft.CodeAnalysis.EmbeddedAttribute`. The package `MsgHatch.Templates` gives the generator to each consumer, so each consumer compilation gets its own copy, and two assemblies with `InternalsVisibleTo` get no conflict.
- The generator gives the diagnostics `MSGHATCH002` to `MSGHATCH010`, one for each cause (section 4.23). The interface must not be generic or nested, and the JSON context comes from a referenced assembly.
- The test "An interface of each supported shape compiles with no warning, also with `IsAotCompatible`" checks the compiler errors and warnings of a Roslyn compilation. The trim and AOT analyzers run in the build of each client package, which sets `IsAotCompatible`, as for phase 26.
- The errors of D233 that need no server are tests of the generated client `ShapesApi` of the generator tests: a body with `errorType`, an error type of the consumer, a 401 and a 403 with a default problem body, a 404 with a default problem body, a body that is not a problem object, `HttpRequestException`, a timeout, a cancelled token, and a success body that does not parse. The client tests check the 404 of a wrong prefix against a real server.
- The internal source `src/Shared/ApiResults.cs`, which both client packages compile, maps a generated result with the mapping of a contract record, and gives `SerializationFailed` for a null item of a list.
- Each interface has its own named HTTP client, so a host that calls `UseTemplateQueriesApiClient` and `UseTemplateCommandsApiClient` does not add its handlers two times to one client. The subscription verifier uses the HTTP client of the queries.
- `GetChannelsAsync` of the subscription client uses `ChannelResponse.ToChannelDescriptor`, as phase 26 recorded, so the client has no `HttpChannelDescriptor`.
- `TemplateLookupRules.Check(TemplateLookup)` also rejects a null or empty language, because an HTTP route cannot hold an empty segment (D246, Recommended). `TemplatePartResponse.ToPartInfo` checks a part with the language `und`.
- `SubscriptionRequest` gets the optional field `settingsType`, and the server reads the settings with it, so the manager checks the settings type of each request (D247, Recommended). Commit 3 holds this change.
- `RoutingVerificationRules.Check` runs first in each verifier, because the endpoint rejected an empty language and the in-process verifier did not (D248, Recommended). The endpoint keeps its check of the body, with the same message. Commit 4 holds this change, and `RoutingVerifierTestsBase` gets the test of an empty language.
- The test bases of phase 26 run over HTTP on a `WebApplication` with a `TestServer`. The server removes `IStartupValidator`, because the in-process host of the test bases builds its services with no setup check, and some test setups have no transport. The template client host has `MsgHatchRoles.None` and only the client. The subscription client host has the services of the server and the client, so it has the settings types and the trace type of the server.
- `IHttpClientFactory` logs the query as `*` (step 5), so the setup methods call no `RemoveAllLoggers()`.
- Section 4.7 gets the setup methods of both client packages, and sections 4.17, 4.18, and 4.22 get D246 to D248.

Done when: the build has no errors and no warnings, all unit tests pass, and `pwsh ./coverage.ps1` passes.

### Phase 28: admin UIs

Goal: MsgHatch ships the list and edit pages of the subscriptions and the templates as Razor class libraries (D239). A host adds them in its setup, selects the HTTP clients or the in-process implementations (D235), and adds its own authorization. The template text has the editor of its engine, and the Liquid editor is a package of its own (D240, D242).

1. Check first, before the code:
   - A Razor class library with `IsAotCompatible` builds with no warning, and a WebAssembly host with `PublishTrimmed` renders its components with no trim warning, also with `DynamicComponent` and a registered editor type.
   - The current version and the license of bUnit.
2. Add `src/MsgHatch.AdminUI` (`Microsoft.NET.Sdk.Razor`). It references `MsgHatch.Api.Contracts` and the package `Microsoft.AspNetCore.Components.Web`. It has the parts of both admin UIs: the list layout with the states loading, error, and empty, the pager, the delete dialog, and the error text of each error type (D239).
3. Add `src/MsgHatch.Templates.AdminUI`. It references `MsgHatch.Templates.Api.Contracts` and `MsgHatch.AdminUI`:
   - The template list, with filters for the message type and the company, and a new template from the declared parts of `GetTemplatePartsAsync` (D240).
   - The edit page of one part: the editor of its engine, the version, a save with the expected version, and a delete after a question. `TemplateInvalid` shows its message next to the text, and `Conflict` loads the stored version again.
   - `TemplateEditorBase`, the plain editor, `AddTemplateEditor<TEditor>(string engine)`, and the setup method `AddMsgHatchTemplatesAdminUI()` (D240).
   - The public route builders `TemplateAdminRoutes`, with the pages under `/msghatch/templates`.
4. Add `src/MsgHatch.Templates.Liquid.AdminUI` (D242). It references `MsgHatch.Templates.AdminUI` only:
   - `LiquidTokenizer`, `LiquidTemplateEditor` with its JavaScript module for the scroll, and `AddLiquidTemplateEditor()`.
   - The editor marks an open `{{` or `{%` and a `{% liquid %}` tag with no call. It calls `CheckTemplateAsync` 500 ms after the last key and before a save, and marks the line and the column of each issue (D241).
5. Add `src/MsgHatch.Subscriptions.AdminUI`. It references `MsgHatch.Subscriptions.Api.Contracts` and `MsgHatch.AdminUI`:
   - The message types with their states, the subscriptions with filters for the owner level, the message type, and the channel, and the edit page of a subscription with a create, an update, and a delete.
   - The page edits the settings of a channel as JSON text, with the entry `Settings:{channel}` of the content type registry, or as `JsonChannelSettings` (D229).
   - A page runs a routing verification and shows its report (D163).
   - The public route builders `SubscriptionAdminRoutes`, with the pages under `/msghatch/subscriptions`, and the setup method `AddMsgHatchSubscriptionsAdminUI()`.
6. Add `examples/AdminUiExample`, an Interactive Server host. It uses `AddMsgHatch` with `MsgHatchRoles.None`, `UseSubscriptionApiClient`, `UseTemplateApiClient`, both admin UIs, and the Liquid editor. It calls the APIs of `ExampleApp` with a token from its configuration, which git ignores. It loads Bootstrap 5.3 from a pinned CDN address, so the repository holds no copy and no step downloads a file. It has no sign-in, and listens only on localhost.
7. Add the section 4.24 "Admin UIs" to the design, with the editor extension point. Sections 4.2 and 5.1 get the packages, and `AGENTS.md` gets the command that runs the example.

Tests, with bUnit, in `tests/MsgHatch.AdminUI.Tests.Unit`, `tests/MsgHatch.Templates.AdminUI.Tests.Unit`, `tests/MsgHatch.Templates.Liquid.AdminUI.Tests.Unit`, `tests/MsgHatch.Subscriptions.AdminUI.Tests.Unit`, and `tests/AdminUiExample.Tests.Unit`:
- Each page with substitutes of the interfaces of phase 26: the rows of a list, the empty state, and the text of `Unavailable` and `Rejected`. A save sends the expected version. `Conflict` loads the stored version again. `ValidationFailed` and `TemplateInvalid` show their message next to the form. A delete runs only after the question.
- The editors: a part with one engine and a registered editor gets that editor. A part with two engines, or an engine with no editor, gets the plain editor. No page type of a library sets a render mode.
- The Liquid editor: a row of `LiquidTokenizer` for each kind of span. The marks of an open delimiter and of a `{% liquid %}` tag come with no call. An issue with a line and a column gets its mark, and an issue with no position shows only its message. The editor calls the check one time after a pause in typing. A test that references `MsgHatch.Templates.Liquid` checks that the engine name of the editor equals `LiquidTemplates.Engine.Name`.
- The example host resolves each interface to its HTTP client.
- Each new test fails first, or fails with a break of the code that it covers.

Checked facts (2026-11-18). The probes are projects in a scratch folder, outside the repository, on Windows 11 build 26300 with the .NET SDK 10.0.404 and `Microsoft.AspNetCore.Components.Web` 10.0.14:

| Fact | Source |
|---|---|
| bUnit 2.15.2 is the current version, from 2026-11-10, with the license MIT. For `net10.0` it needs `Microsoft.AspNetCore.Components`, `Microsoft.AspNetCore.Components.Web`, and the packages of WebAssembly and authorization 10.0.13 or later, and AngleSharp, which has the license MIT. | The NuGet registration of `bunit` |
| A Razor class library with `IsAotCompatible` and `TreatWarningsAsErrors` builds with no warning, also with a setup method whose type parameter has `DynamicallyAccessedMembers(All)`, except IL2111 for each `DynamicComponent` in its markup: the generated `OpenComponent<DynamicComponent>` keeps all members of `DynamicComponent`, and its setter of `Type` has `DynamicallyAccessedMembers`. `UnconditionalSuppressMessage` for IL2111 on a partial class of the page removes the warning (D250). | The build of a probe library |
| A Blazor WebAssembly host with `PublishTrimmed` publishes with no .NET workload, because the runtime pack comes from the NuGet restore. Its default `TrimMode` is `partial`, so the trimmer trims each assembly with `IsTrimmable`, which `IsAotCompatible` sets. The trimmed probe library had no page type and no plain editor, and the router of the host gave "Not found". | `dotnet msbuild -getProperty:TrimMode`, the linked assembly of the probe, and the page in the browser pane |
| With `DynamicDependency(All)` of the page and of the plain editor on the setup method of the probe library, the trimmed host published with no trim warning, and the page showed the registered editor and the plain editor through `DynamicComponent` (D250). | The publish output, and the DOM of the page in the browser pane, from a static file server on `127.0.0.1` |
| A `[SupplyParameterFromQuery]` property of .NET 10 is no component parameter, so a bUnit test sets its value through the address of `BunitNavigationManager`. | The bUnit documentation through Context7, and `Render_CompanyInTheQuery_ReadsTheTemplateOfTheCompany` |
| The event triggers of bUnit return while an event handler waits for the pause of `FakeTimeProvider`. After `Advance`, the rest of the handler runs on the renderer, and `WaitForAssertion` sees the check of the Liquid editor. | `Input_ThreeChangesAndAPause_CallsTheCheckOneTimeWithTheLastText` |
| In the example host, each selection of a client has its logging wrapper (D244), so the services of `TenantKey.None` resolve to `SubscriptionQueriesLoggingWrapper` and the other wrappers, and not to the internal client types. So the test of the example host checks that the call of each interface goes over HTTP to the prefix of its API with the token. | The first run of `AdminUiExample.Tests.Unit` |
| `MapStaticAssets` and `@Assets` work in the example host on a `TestServer` in the environment `Testing`, and the prerender of an admin page calls the API clients: with no API, the template list shows the text of `Unavailable`. | `Get_TemplateListWithNoApi_ShowsTheTextOfUnavailable` |
| The 34 unit test projects pass 4,460 tests and skip 1 test: the path limit test of the named pipe signal on Windows. `MsgHatch.AdminUI.Tests.Unit` passes 24 tests, `MsgHatch.Templates.AdminUI.Tests.Unit` 45, `MsgHatch.Templates.Liquid.AdminUI.Tests.Unit` 42, `MsgHatch.Subscriptions.AdminUI.Tests.Unit` 36, and `AdminUiExample.Tests.Unit` 3. The line coverage of the production code is 98.8 %: `MsgHatch.AdminUI` 100 %, `MsgHatch.Subscriptions.AdminUI` 97.0 %, `MsgHatch.Templates.AdminUI` 96.2 %, and `MsgHatch.Templates.Liquid.AdminUI` 98.3 %. The lines with no test are the loading state of the edit pages, the guards of a save or a delete with no loaded item, a part index and a channel name that the selects cannot give, the save of company recipients, the badge of a skipped check, the catch of a closed circuit, and the result of a check that a new key cancelled. `AdminUiExample` is not part of the coverage, because the report includes only the assemblies `MsgHatch.*`. | `pwsh ./coverage.ps1` on the content of `ac7e30c` |
| Each new test failed with a break of the code that it covers: the shared parts (24 tests, with an empty markup, a render mode, and an empty error text), the template admin UI (44 tests, with empty pages, a render mode, other route templates, a route builder with no values, and no checks of the setup method), the later editor of one engine (1 test, with the first editor), the Liquid editor (38 tests, with an empty editor, a render mode, another engine name, and a tokenizer with no spans and a wrong issue), the pause of the check (1 test, with no pause), the subscription admin UI (34 tests, with empty pages, a render mode, other route templates, and a route builder with no id), the example host (3 tests, with no start check of the options, no token handler, and no admin assemblies), and the 6 tests of commit 7 (the class of each span kind, a position after the end of the text, no guard of a tag at the end of a text, the text of the company recipients, and no guard of empty settings). Two tests of a null service collection passed with the break, because the DI method that follows throws the same exception, so the phase removed them. | The breaks, each one reverted after its run |

Checks that the phase did not do:
- A trimmed WebAssembly host of the four real admin packages. The probe used a library of its own with the same patterns, and the real packages build with `IsAotCompatible` and no warning.
- A run of `AdminUiExample` against a live `ExampleApp`. The phase starts no host, and the test of the example host runs the host on a `TestServer` with a fake API.
- The integrity hash of Bootstrap 5.3.3 in `App.razor` comes from the Bootstrap documentation. The phase downloads no file, so it did not compute the hash. A browser checks it when it loads the page, and refuses the style sheet when the hash is wrong.

Commits:
1. "Add the shared parts of the admin UIs"
2. "Add the admin UI of the templates with the editor extension point"
3. "Add the Liquid editor of the template admin UI"
4. "Add the admin UI of the subscriptions"
5. "Add the example host of the admin UIs"
6. "Describe the admin UIs in the design"
7. "Test the behaviors of the admin pages that the coverage showed"
8. "Record the commits and the checked facts of phase 28 in the plan"
9. "Record phase 28 as done in README and AGENTS.md"

Commit 1 holds item 2 (`b6fbe83`), commit 2 item 3 (`811ddd2`), commit 3 item 4 (`3d40f59`), commit 4 item 5 (`2e105e1`), commit 5 item 6 (`bf71132`), commit 6 item 7 (`fd721b6`), and commit 7 the tests of the lines that the first coverage report showed with no test (`ac7e30c`). Item 1 is a check, and its results are in the checked facts. Commits 1 to 5 add their projects and test projects to `MsgHatch.slnx`, and commit 1 adds `Microsoft.AspNetCore.Components.Web` 10.0.14 and `bunit` 2.15.2 to `Directory.Packages.props`. The unit test project of each new package passed at its commit, and the solution build with `--no-incremental` had no errors and no warnings at commit 6 and at commit 7.

The implementation changed the plan in these points:
- A library page with `DynamicComponent` gives IL2111, and a trimmed WebAssembly host removes the pages of a library with `IsAotCompatible`. So each setup method keeps the pages of its package with `DynamicDependency`, and the template edit page suppresses IL2111 with its reason (D250, Recommended).
- The pages resolve the services of `TenantKey.None` through the `IServiceProvider` of their scope, because `[Inject]` takes only a constant key, and the plan has no tenant selection (D249, Recommended).
- The save button is on the edit page, so `TemplateEditorBase` has `CanSaveAsync`, which the page calls before each save, and the protected `CheckAsync`. The Liquid editor runs its check before a save there (D251, Recommended).
- The setup methods `AddMsgHatchTemplatesAdminUI`, `AddTemplateEditor<TEditor>`, `AddLiquidTemplateEditor`, and `AddMsgHatchSubscriptionsAdminUI` extend `IServiceCollection`, as their names start with `Add`, so a host adds the pages with no MsgHatch builder.
- `SubscriptionQuery` has no channel, so the subscription list applies the filter of the channel to the result in the page. The lists page their rows in the page, 25 rows on one page, because the APIs give each list in full.
- The template edit page reads the template with no fallback, and `NotFound` gives a new template with the version 0, so the new template of the list opens the same edit page.
- The subscription edit page decides the type of the settings with `ChannelDescriptor.SettingsType` of `GetChannelsAsync`: a settings type of the host gives `SettingsJson.Read`, and `ChannelSettings` gives `JsonChannelSettings` (D229). So the page never calls `SubscriptionRequest.From` with typed settings that the client host does not register.
- The links and the navigation of the pages use the addresses of the route builders with no leading `/`, so a host with a base path keeps its path.
- The span kind of a quoted text is `LiquidSpanKind.Quoted`, because the analyzer rule CA1720 rejects a member name that is a type name, for example `String`.
- The styles of the Liquid editor are scoped CSS, so a host loads its bundle `{assembly of the host}.styles.css`, and the JavaScript module is a static web asset under `_content/MsgHatch.Templates.Liquid.AdminUI/`.
- The example host reads the token from the required option `AdminUiExample:ApiToken`, and `ApiTokenHandler` adds it to each request. The example has no sign-in, so the handler needs no circuit services accessor of section 4.23.
- The first coverage report showed lines of the admin packages with no test, for example the class of each span kind and the save of an opt-out. So commit 7 adds their tests, and the commits of the plan and of README and AGENTS.md follow it as commits 8 and 9.
- The test of the example host checks the calls over HTTP, because each selection wraps its client in its logging wrapper (D244). The test uses a hand-written fake primary HTTP handler, as the Resend tests do, because NSubstitute cannot configure the protected `SendAsync` (section 5.5).

Done when: the build has no errors and no warnings, all unit tests pass, and `pwsh ./coverage.ps1` passes.

### Phase 29: template preview

Goal: an operator sees a template as it renders, with sample data from the setup of the host, in a read-only view and next to the editor (D254 to D257). The template pages use less vertical space.

Starting point: after the tag `phase-28`, the commits `168e0a8` to `1ee5060` added the development settings and the README of the example app, the console titles of the example apps, the HTML highlight of each html part (D252), and the Liquid password reset email of the example app (D253).

1. Check first, before the code:
   - The placeholder engine and the Liquid engine can render a draft text with a payload through the code of their prepare and render, with no store. If they cannot, the plan changes before the code.
   - An `iframe` with `sandbox=""` and `srcdoc` shows an HTML text with no script in an Interactive Server host, and bUnit renders its `srcdoc` attribute.
2. Add the render of a draft to the engines (D255):
   - `ITemplateEngine<TPayload>.RenderAsync(TemplateLookup lookup, string text, TPayload payload, CancellationToken ct)` gives `ErrorOr<string>`. It renders with the culture of the language of the lookup, the html part with the HTML encoder, and a text part with no encoder (D210). A text that does not parse gives `Errors.TemplateInvalid` with the first issue.
   - The placeholder engine and the Liquid engine implement it. The logging wrapper of an engine logs each render with a new event id, and never logs the text or the payload.
3. Add the sample payload of a registration (D254):
   - `WithTemplateSample<TEvent, TPayload>(this PayloadBuilder<TEvent, TPayload> payload, TPayload sample)` in `MsgHatch.Templates` stores the sample for the template registrations of the payload type and the message type. A second sample of one payload type and one message type gives a setup error (D62).
   - `TemplatePartInfo` gets `HasSample`, so a page shows "No sample data" with no call. `TemplatePartResponse` gets the same field.
4. Add the preview query (D256):
   - `ITemplateQueries.PreviewTemplateAsync(TemplateLookup lookup, string text, CancellationToken ct)` gives `ErrorOr<IReadOnlyList<TemplatePreview>>`, with `TemplatePreview(string Registration, string Text)` for each registration of the part with a sample. It runs `TemplateLookupRules` first (D234), and saves nothing, so it is a query, as the check of D241 is.
   - A part with no sample gives an empty list. A text that does not parse gives `Errors.TemplateInvalid`.
   - The logging wrapper logs it with the next event id after D244. `TemplateQueriesTestsBase` gets its use cases.
5. Add the preview to the HTTP API and the client:
   - `POST {prefix}/{messageType}/{language}/{part}/{kind}/preview` with the text as the body gives a list of `TemplatePreviewResponse` of `MsgHatch.Templates.Api.Contracts`. `TemplateApiRoutes.Preview` holds the route.
   - `ITemplateApi` gets the method, and `HttpTemplateQueries` maps it.
6. Show the metadata of a template on one line: the edit page shows the message type, the language, the company, the part with its kind, and the version in one row of small labels and values, in place of five rows (D257).
7. Add the read-only view page and the buttons of the list (D257):
   - Each row of the template list has the buttons View and Edit.
   - `TemplateViewPage` at `/msghatch/templates/{messageType}/{language}/{part}/{kind}/view?companyId=`, with the route builder `TemplateAdminRoutes.View(TemplateLookup)`, shows the one-line metadata and the stored text read-only with the highlight of D252. It has the buttons Edit and Back. `AddMsgHatchTemplatesAdminUI` keeps the page with `DynamicDependency` (D250).
8. Show the live preview on the view page and the edit page (D257):
   - On a wide screen, the text is on the left and the preview on the right. On a narrow screen, the preview is under the text.
   - The edit page calls the preview 500 ms after the last change of the text, through `TimeProvider`, and a new change cancels the call before it. The view page calls it one time for the stored text.
   - An html preview is an `iframe` with `sandbox=""` and `srcdoc`, so no script of a template runs. A text preview is a `pre`. A part with more than one registration with a sample gets a select of the registration. A part with no sample shows "No sample data". An error of the preview shows its text in place of the preview.
9. Give each email of the example app a sample with `WithTemplateSample`, and add the preview to the README of the example app.
10. Describe the preview in the design: sections 4.10, 4.23, and 4.24.

Tests:
- The engines: a render of a draft with each engine gives the values of the payload, the HTML encoding of an html part, and the culture of the language. A text that does not parse gives `TemplateInvalid`.
- The sample: a second sample of one payload type and one message type gives the setup error. `HasSample` of each part, also over HTTP.
- The preview query, in `TemplateQueriesTestsBase`: a preview for each registration with a sample, an empty list with no sample, `TemplateInvalid`, `ValidationFailed` before any engine call, and no change of the store.
- The HTTP preview: the route, the body, the errors of D233, and the parity of the in-process and the HTTP implementations.
- The pages, with bUnit:
  - The View and Edit buttons of a row, and the addresses of their route builders.
  - The view page with the read-only text and the preview.
  - The edit page with one preview call after a pause.
  - The `sandbox` and the `srcdoc` of the iframe, the select of two registrations, "No sample data", and the error of a preview.
  - The one-line metadata.
- The example app: the preview of the password reset email gives the link of its sample.
- Each new test fails first, or fails with a break of the code that it covers.

Checked facts (2026-11-18), on Windows 11 build 26300 with the .NET SDK 10.0.404:

| Fact | Source |
|---|---|
| The placeholder engine and the Liquid engine render a draft with a payload through the code of their prepare and render, with no store: `TemplateParser.Parse` and `PlaceholderTemplate`, and `LiquidTemplateCache.Parse` and `LiquidTemplate`. A parse error of a draft has the message of the first issue of the check, because the check gives the message of the parse error as its issue. | The code of both engines, and `RenderAsync_DraftThatDoesNotParse_GivesTemplateInvalidWithTheMessageOfTheFirstIssue` |
| In a Blazor Interactive Server app, an `iframe` with `sandbox=""` and `srcdoc` showed the HTML of each version of its text, also after an update of `srcdoc` through the renderer. The script in the HTML did not run: the text that it writes did not show, the title of the page stayed the same, and the page cannot read the document of the frame. bUnit renders `sandbox` with the empty value and `srcdoc` with the text. | A probe app of `dotnet new blazor --interactivity Server` in a scratch folder on `localhost`, in the browser pane, and `Render_HtmlPart_ShowsThePreviewInAnIframeWithAnEmptySandboxAndTheTextAsSrcdoc` |
| The HTTP client implements `ITemplateQueries`, so a new member of the interface needs the client in the same commit, and the use cases of `TemplateQueriesTestsBase` run on the client against the endpoints. | The build of `MsgHatch.Templates.Api.Client` and `HttpTemplateQueriesUnitTests` |
| `TemplateEndpointJson` escapes `é` and `<` in a response, for example `Rendelés`, so the test of the preview route reads the body with the JSON context. | `PostPreview_PathQueryAndBody_Gives200WithThePreviewsOfTheLookupAndTheText` |
| The solution build with `--no-incremental` gave 3 warnings in the new tests of the template admin UI: xUnit1051 two times and CA1826 one time. Commit 8 removes them. | `dotnet build MsgHatch.slnx --no-incremental` at commit 7 |
| The 34 unit test projects pass 4,614 tests and skip 1 test: the path limit test of the named pipe signal on Windows. At `1ee5060`, they passed 4,496 tests. `MsgHatch.Templates.Tests.Unit` passes 398 tests, `MsgHatch.Templates.Api.Client.Tests.Unit` 132, `MsgHatch.Templates.AdminUI.Tests.Unit` 104, `MsgHatch.Templates.Liquid.Tests.Unit` 98, `MsgHatch.Templates.AspNetCore.Tests.Unit` 79, `ExampleApp.Tests.Unit` 43, and `MsgHatch.Templates.Api.Contracts.Tests.Unit` 18. The line coverage of the production code is 98.8 %: `MsgHatch.Templates` 100 %, `MsgHatch.Templates.Liquid` 100 %, `MsgHatch.Templates.Liquid.AdminUI` 99.3 %, `MsgHatch.Templates.Api.Contracts` 97.2 %, `MsgHatch.Templates.AdminUI` 96.7 %, `MsgHatch.Templates.AspNetCore` 95.0 %, and `MsgHatch.Templates.Api.Client` 89.9 %. The solution build with `--no-incremental` has no errors and no warnings at commit 8. | `pwsh ./coverage.ps1` on the content of commit 9, and `dotnet build MsgHatch.slnx --no-incremental` |
| Each new test failed with a break of the code that it covers: the render of a draft in both engines and its logging wrapper (20 tests), the sample and `HasSample` (7 tests, in two runs), the preview query, its wrapper, its route, its bodies, and its client (74 test rows, in three runs), the metadata line (1 test), the view page, its route builder, the buttons of the list, and `ReadOnly` (13 tests, in two runs), the preview pane and the pages with the preview (15 tests, in three runs), and the samples of the example app (2 tests). | The breaks, each one reverted after its run |

Checks that the phase did not do:
- A run of `AdminUiExample` against a live `ExampleApp`. The probe app checked the `iframe`, and the bUnit tests check the pages with substitutes.
- A trimmed WebAssembly host of the template admin UI. `AddMsgHatchTemplatesAdminUI` keeps `TemplateViewPage` with `DynamicDependency`, as phase 28 checked for the other pages.

Commits:
1. "Render a draft text with a payload in the template engines"
2. "Add the sample payload of a template registration"
3. "Add the preview of a template draft to the queries, the HTTP API, and the client"
4. "Show the metadata of a template on one line"
5. "Add the read-only view page and the View and Edit buttons of the template list"
6. "Show the live preview on the template view page and edit page"
7. "Give the emails of the example app their samples"
8. "Remove the analyzer warnings of the template admin UI tests"
9. "Describe the template preview in the design"
10. "Record the commits and the checked facts of phase 29 in the plan"
11. "Record phase 29 as done in README and AGENTS.md"

Commit 1 holds item 2 (`a09761d`), commit 2 item 3 (`6267027`), commit 3 the items 4 and 5 (`7f8c3f7`), commit 4 item 6 (`0383a21`), commit 5 item 7 (`271dd81`), commit 6 item 8 (`9a5c885`), commit 7 item 9 (`5a318a9`), commit 8 the fix of the warnings of the commits 5 and 6 (`aab863f`), and commit 9 item 10 (`0d6f603`). Item 1 is a check, and its results are in the checked facts. The unit test projects of the changed code passed at each commit. The phase adds no project and no package.

The implementation changed the plan in these points:
- The plan had the preview query and its HTTP API in two commits. The HTTP client implements `ITemplateQueries`, so the build needs the new member in the client in the same commit, and the shared use cases run on the client against the endpoints. So commit 3 holds both items, and each commit stays green. Commit 8 removes the analyzer warnings that the first solution build showed, so the phase still has 11 commits.
- The preview query logs with the events 2029 and 2030, the next ids after D244, and the render of a draft in the engine wrapper with the events 2031 and 2032.
- Both wrappers log `Errors.TemplateInvalid` of a draft at the Information level, because the edit page asks for a preview after each pause in typing (D258, Recommended).
- `ITemplateEngine<TPayload>.RenderAsync` gives a `CultureNotFoundException` for a language that is not the name of a culture, as an argument error, because the template queries check the language before they call an engine.
- A part with no sample gives an empty list with no parse of the text. The check of the editor shows the problems of such a text.
- `TemplatePartInfo` and `TemplatePartResponse` get `HasSample` as a required positional field, so the JSON of a part has the required property `hasSample`.
- The preview pane asks for the first text at once, and for each later text after the pause. So the view page calls one time, and the edit page shows the preview of the stored text with no wait.
- The view page reads the parts of the message type for `HasSample`, so an error of the parts is an error of the page, as on the edit page. A missing template shows the text of `NotFound` and the link back to the list.
- The view page shows the stored text in `HighlightedTextArea` with the new parameter `ReadOnly`, so the text has the same look and the same scroll as in the editor. A text part is one segment with no class. The internal `TextSegments` gives the segments to the plain editor and the view page.
- `TemplateMetadata` and `TemplatePreviewPane` are public components of `MsgHatch.Templates.AdminUI`, as `HighlightedTextArea` is, so the view page and the edit page share them, and a host can use them on a page of its own.

Done when: the build has no errors and no warnings, all unit tests pass, and `pwsh ./coverage.ps1` passes.

### Phase 30: layout of the admin pages

Goal: the admin pages of the subscriptions and the templates have one layout (D259 to D262). A list scrolls in its own area, a new item opens in a dialog from a button above the list, each dialog and each page has Cancel or Back on the bottom left and its main action on the bottom right, and a delete shows the details of the item before it runs.

1. Check first, before the code:
   - A Razor component can be internal. If it cannot, the create form of a subscription is one public component with the id of the subscription as its parameter, because the form model `SubscriptionForm` is internal.
   - In a host whose layout has the height of the window, a list page with a fixed header and a table area with `overflow-y: auto` and `min-height: 0` scrolls only the table, and a `th` with `position: sticky` stays visible.
2. Add the shared parts to `MsgHatch.AdminUI` (D261):
   - `AdminActions` puts its `Start` content on the bottom left and its `End` content on the bottom right.
   - `AdminDialog` is a Bootstrap modal with a title, a body, and a footer of `AdminActions`.
   - `DeleteDialog` uses `AdminDialog`, with Cancel on the left and Delete on the right.
3. Put the actions of the pages into `AdminActions` (D261): the view page has Back on the left and Edit on the right. The template edit page and the subscription edit page have Back on the left, and Delete and Save on the right.
4. Show the details of an item in the delete question (D262): `DeleteDialog` gets the content `Details`, and says that the delete cannot be undone. The template pages show the metadata line of the template and what a send uses after the delete. The subscription page shows the owner, the message type, the kind, the channel, the recipients, the mandatory flag, and the revision.
5. Add the list layout (D259):
   - `AdminListPage` of `MsgHatch.AdminUI` has a header with the title, a toolbar with the filters on the left and the actions on the right, and the list.
   - `AdminList` puts its table in an area that scrolls by itself, with a sticky row of column names, and its pager under the area.
   - The template list, the subscription list, and the message types page use `AdminListPage`.
   - `AdminUiExample` gets a layout with the height of the window, and its main area fills the rest.
6. Open a new template in a dialog (D260): the button "+ New template" on the right of the toolbar opens a dialog with the part, the language, and the company. Cancel is on the left, and "Open the editor" on the right.
7. Create a subscription in a dialog (D260):
   - The public component `SubscriptionEditor` holds the form, the save, and the delete of one subscription. The edit page shows it, and the button "+ New subscription" on the right of the toolbar shows it in a dialog with Cancel on the left and Create on the right.
   - A create in the dialog closes the dialog and loads the list again.
   - `SubscriptionAdminRoutes.New` gives the address of the list with the query `new=true`, which opens the dialog. The page address `/msghatch/subscriptions/new` goes away. The HTTP API does not change.
8. Describe the layout in section 4.24 of the design, with the layout that a host gives its main area.

The owner added these items during the phase:
9. The titles "Editor" and "Live preview" over the two columns of the template edit page.
10. Delete on each row of the template list and of the subscription list, with the question of D262 (D263).
11. The actions of an edit page and of the view page on screen: `AdminEditPage` with a body that scrolls by itself and the bar of the actions under it (D264).
12. The filters of a list in a framed bar with small uppercase labels (D265).
13. The dark mode of the example host, and a white background of the html preview (D266).
14. `ITemplateStore.RenderVersion`, so the store that knows the format of its versions gives the text of a version for a user, through the HTTP API too (D267).

Tests, with bUnit:
- `AdminActions`, `AdminDialog`, and `DeleteDialog`: the content on the left and on the right, the title, and the details. A delete runs only after the user confirms it.
- The buttons of each page in their places, with their addresses.
- The details of a template and of a subscription in the delete question.
- `AdminList` and `AdminListPage`: the scroll area, the pager under it, the toolbar with the actions on the right.
- The dialog of a new template: the navigation to the edit page, Cancel, and the error of a lookup that breaks a rule.
- The dialog of a new subscription: a create closes the dialog and loads the list, Cancel, an error of the create, and the query `new=true`.
- Each new test fails first, or fails with a break of the code that it covers.

Checked facts (2026-11-18), on Windows 11 build 26300 with the .NET SDK 10.0.404:

| Fact | Source |
|---|---|
| A Razor component is always public. A code-behind `internal partial class` gives CS0262, and a public parameter of an internal type gives CS0053. So the create form of a subscription is the public component `SubscriptionEditor` with the parameter `Guid? Id`, and `SubscriptionForm` stays internal. | The build of a probe component in a scratch folder |
| In a window of 916 px, a layout of one column with `vh-100`, a main area with `flex-grow: 1`, `min-height: 0`, and `overflow-y: auto`, a list page column, and a table area with `overflow-y: auto` and `min-height: 0` scrolled only the table area, with a height of 743 px. The document and the main area did not scroll, the header stayed under the navigation bar, and the pager ended at the bottom of the window. After a scroll of 2,000 px, the `th` with `position: sticky` stayed at the top of the table area. | A static page of the probe app on `localhost`, measured in the browser pane |
| In the probe app, the script of the color mode set `data-bs-theme` from the system setting when the local storage had no choice (dark on the probe machine). A click switched to light and stored it, a new apply kept the stored choice, and a second click gave dark. | A static page of the probe app on `localhost`, in the browser pane |
| A test server in the environment `Testing` answers 200 with an empty body for the fingerprinted address of `theme.js`, because the static files of the app project are not in the content root of the test. So the test of the example host checks the page: the script tag before the styles of Bootstrap, and the button of the color mode. | `Get_Page_LoadsTheThemeScriptBeforeTheStylesAndHasTheThemeSwitch` |
| The 34 unit test projects pass 4,670 tests and skip 1 test: the path limit test of the named pipe signal on Windows. At `224c695`, they passed 4,614 tests. `MsgHatch.Templates.Tests.Unit` passes 409 tests, `MsgHatch.Templates.Api.Client.Tests.Unit` 134, `MsgHatch.Templates.AdminUI.Tests.Unit` 118, `MsgHatch.Subscriptions.AdminUI.Tests.Unit` 48, `MsgHatch.AdminUI.Tests.Unit` 40, and `AdminUiExample.Tests.Unit` 4. The line coverage of the production code is 98.8 %: `MsgHatch.AdminUI` 100 %, `MsgHatch.Templates` 100 %, `MsgHatch.Templates.Api.Contracts` 97.2 %, `MsgHatch.Templates.AdminUI` 97.0 %, `MsgHatch.Subscriptions.AdminUI` 96.1 %, `MsgHatch.Templates.AspNetCore` 95.0 %, and `MsgHatch.Templates.Api.Client` 89.9 %. The solution build with `--no-incremental` has no errors and no warnings at commit 15. | `pwsh ./coverage.ps1` on the content of commit 15, and `dotnet build MsgHatch.slnx --no-incremental` |
| Each new test failed with a break of the code that it covers, or with the code before its commit: the shared dialog and bottom bar (6 tests, in two runs), the buttons of the pages (3 tests), the details in the delete question (4 tests), the list layout (6 tests, in two runs), the dialog of a new template (2 tests), the dialog of a new subscription (7 tests, in two runs), the column titles (1 test), the delete on a list row (8 tests), the actions on screen (6 tests), the filter bar (2 tests), the dark mode (1 test), and the version text (14 tests and test rows). | The breaks, each one reverted after its run |

Checks that the phase did not do:
- A run of `AdminUiExample` against a live `ExampleApp`. The probe app checked the scroll of the layout and the script of the color mode, and the bUnit tests check the structure of the pages.
- The bar of the editor in the wide dialog of a new subscription with Bootstrap in a browser. The body of `AdminDialog` is a flex column, and the structure is the one that the probe checked for a page.
- The look of each page in the dark mode in a browser. The parts use only the color variables of Bootstrap.

Commits:
1. "Plan phase 30: the layout of the admin pages"
2. "Add the shared dialog and the bottom bar of the admin UIs"
3. "Put the actions of the admin pages into the bottom bar"
4. "Show the details of an item in the delete question"
5. "Scroll only the list on the admin list pages"
6. "Open a new template in a dialog from the button above the list"
7. "Create a subscription in a dialog from the button above the list"
8. "Describe the layout of the admin pages in the design"
9. "Add the titles Editor and Live preview on the template edit page"
10. "Delete a template or a subscription from its row of the list"
11. "Keep the actions of the edit pages on screen"
12. "Set the filters of a list apart in a framed bar"
13. "Add the dark mode to the example host of the admin UIs"
14. "Render the version of a template in the store that knows its format"
15. "Describe the later additions of the owner to phase 30 in the design"
16. "Record the commits and the checked facts of phase 30 in the plan"
17. "Record phase 30 as done in README and AGENTS.md"

Commit 1 holds the plan and the decisions (`674003a`), commit 2 item 2 (`bf82497`), commit 3 item 3 (`be85e26`), commit 4 item 4 (`3bb4179`), commit 5 item 5 (`2f751f8`), commit 6 item 6 (`0b1fea4`), commit 7 item 7 (`71abdcf`), commit 8 item 8 (`4179493`), commit 9 item 9 (`f92f3b4`), commit 10 item 10 (`534d38a`), commit 11 item 11 (`b020bcc`), commit 12 item 12 (`df1365c`), commit 13 item 13 (`5d36aee`), commit 14 item 14 (`05caa12`), and commit 15 the decisions D263 to D267 in the design (`91aa64b`). Item 1 is a check, and its results are in the checked facts. The unit test projects of the changed code passed at each commit. The phase adds no project and no package.

The implementation changed the plan in these points:
- `AdminDialog` has no footer when a dialog gives it no `Start` and no `End`, because `SubscriptionEditor` has its own bar of `AdminActions`, also in the dialog.
- `SubscriptionEditor` has the parameters `Cancelled` and `Created`. With no `Cancelled`, its left button is the link back to the subscriptions. With no `Created`, a create opens the edit page of the new subscription. The edit page gives neither, and the dialog gives both.
- The parameter `Id` of `SubscriptionEditPage` is a `Guid` now, because the page has only the address with an id. The two tests of a create moved from the edit page to the dialog of the list.
- A Cancel of the dialog that the query `new=true` opened gives the list address with no query, so a reload of the page does not open the dialog again.
- The bar of the editor shows Save and Delete only when the load had no error, because the editor makes an empty form also after a load error.
- The link back to the subscriptions of the message types page is a link next to its title. The Edit link of a subscription row is a small button, as on the template list. The filters of the toolbars use the small Bootstrap controls.
- The verification page keeps its layout, because it is a form with a report and no list page. The scroll area of `AdminList` grows only in a flex column, so on that page it is a normal block.
- The dialog of a new template shows an error of the parts, or no declared part, in its body, and then has no "Open the editor".
- The owner added the items 9 to 14 during the phase, so the phase has 17 commits in place of 10.
- The view page has no column titles, because the owner asked for them on the editor pages.
- `ITemplateStore.RenderVersion` is a default interface member, so a store of a host needs no change, and gives the number. The logging wrappers forward it, because the default of a wrapper would hide the text of the inner store.
- A new template on the edit page shows the version 0, because no store rendered a text for it.

Done when: the build has no errors and no warnings, all unit tests pass, and `pwsh ./coverage.ps1` passes.

### Phase 31: registry queries and pages

Goal: an operator sees the channels of a host with the message types of each channel, and the list of the message types, in the admin UI (D268 to D273). The registry gets a query interface, contracts, and an HTTP client, in the same way as the subscriptions and the templates in phases 26 to 28.

Starting point: after the tag `phase-30`, the commits `094e690` to `79c69d5` (tag `phase-30.1`) added these changes:
- A border on the list area of the admin pages.
- The mark of the open page in the menu of the example host.
- More list filters: the language, the part, and the kind of a template, and the kind and the mandatory flag of a subscription. The filters apply to the loaded list in the page.

The owner decided that the lists need no filters and no paging on the server, because each filter works in the page.

1. Check first, before the code:
   - `MsgHatch.AspNetCore` references only `MsgHatch.Domain`. A reference to `MsgHatch.Api.Contracts` gives no cycle, and the generator of D236 finds the list properties of `RegistryEndpointJson` in the contracts assembly. If it does not, the plan changes before the code.
   - The router of a host finds the pages of `MsgHatch.AdminUI` when the host adds its assembly to `AdditionalAssemblies`, and the shared parts with no route do not change.
2. Add the registry query interface (D268, D269):
   - `IRegistryQueries`, `RegistryChannel`, and `RegistryMessageType` in `MsgHatch.Domain.Management`.
   - `RegistryManager` joins `IMessageRegistry` with the revisions of `IRegistryWriter.GetEntriesAsync`. With no writer, each revision is 0. An error of the writer is the error of the query.
   - The setup registers it with `AddDefaultTenantService` and a selection method of D231.
   - The logging wrapper logs each call with its count or its error and its duration, as the other query wrappers do (D244). It uses the events 2909 to 2912, the next ids after 2908.
3. Move the registry bodies and route paths to the shared contracts (D270):
   - The six registry bodies and `RegistryEndpointJson` move to `MsgHatch.Api.Contracts`, with public `From` methods. The two GET bodies get their mappings back to the domain types.
   - `RegistryApiRoutes` in `src/Shared` holds `/channels`, `/channels/{channel}`, `/message-types`, and `/message-types/{type}`. `MsgHatch.AspNetCore` compiles it.
   - The GET routes call `IRegistryQueries` of `TenantKey.None`. The paths and the bodies do not change.
4. Write the errors of the registry routes with `ErrorProblems` (D233):
   - The problem body gets `errorType` and `detail`.
   - `ValidationFailed`, `NotFound`, and `Conflict` keep their status codes. The other error types get the status of `ErrorProblems.StatusCodeOf` in place of 500, for example 503 for `Unavailable`.
5. Add the client package `MsgHatch.Api.Client` (D271):
   - `IRegistryApi` with `[HttpApi(typeof(RegistryEndpointJson))]`, the adapter `HttpRegistryQueries`, `RegistryApiClientOptions` with its validator, and `UseRegistryApiClient`.
   - The package has only the package `Microsoft.Extensions.Http`, and sets `IsAotCompatible` (D237).
   - The solution gets the package and `tests/MsgHatch.Api.Client.Tests.Unit`.
6. Add the channel pages to `MsgHatch.AdminUI` (D272):
   - `RegistryAdminRoutes`, `ChannelListPage` with `AdminListPage`, and `ChannelViewPage` with `AdminEditPage`.
   - The features show as Bootstrap badges, and the enabled flag as "Yes" or "No".
   - `AddMsgHatchAdminUI` keeps both pages in a trimmed host with `DynamicDependency` (D250).
7. Add the message types page to `MsgHatch.AdminUI` (D273):
   - `MessageTypeListPage` at `/msghatch/message-types`, with the route builder `RegistryAdminRoutes.MessageTypes`, uses `AdminListPage`.
   - Each row shows the message type, its display name, its description, its enabled flag, and its channels. Each channel links to its view page, and a channel in `DisabledChannels` has the mark "disabled".
   - `AddMsgHatchAdminUI` keeps the page with `DynamicDependency` (D250).
8. Rename the subscription page "Message types" to "Applied subscriptions" (D273): its title, the link on the subscription list, and the links of the example host. The address, the class `MessageTypesPage`, and `SubscriptionAdminRoutes.MessageTypes` stay.
9. Show the registry pages in the example admin host:
   - `UseRegistryApiClient` with the token handler, and the section `MsgHatch:RegistryApiClient` with `http://localhost:5080/` and the prefix `/api/registry`.
   - `AddMsgHatchAdminUI`, and the assembly of `MsgHatch.AdminUI` in `AdminAssemblies`.
   - The menu and the home page get the links "Channels" and "Message types" after "Templates". The menu marks "Channels" on the list and on the view page.
   - The registry routes of `ExampleApp` need the role `RegistryAdmin` (D170). So the token command in the README of the example app gets `--role RegistryAdmin`, and its table of problems names the 403 of a token with no such role. AGENTS.md says the same.
10. Describe the phase in the design: the sections 4.20, 4.23, and 4.24, and the filters of `phase-30.1` in section 4.24.

Tests:
- `RegistryQueriesTestsBase<T>` in `MsgHatch.Domain.Tests.Unit`:
  - The channels and the message types of the code, each with the revision 0.
  - The stored display name, description, and enabled flag, with their revisions.
  - The disabled channels of a message type.
  - The error of the writer.
  - `RegistryManager` gets the base with one subclass, and the HTTP client against the registry routes gets it with another one.
- The logging wrapper: one event for each call, with the count or the error type.
- The contracts: each GET body maps to its domain type and back, and a name that is not valid gives `SerializationFailed`.
- The registry routes: the problem body of D233 for each error type, and the GET routes through `IRegistryQueries`. The existing tests of the paths and the status codes stay green.
- The client: the options and their validation, the setup error of a second selection, `Unavailable` for a network error, and `Rejected` for 401 and 403.
- The pages, with bUnit:
  - The rows of the list, with the address of View, the empty state, and the texts of `Unavailable` and `Rejected`.
  - The fields and the badges of the view page, and the three states of a message type on the channel.
  - `NotFound` with the link back, and the addresses of `RegistryAdminRoutes`.
  - The rows of the message types page, the links of the channels, and the mark of a disabled channel.
  - The title "Applied subscriptions" of the subscription page, and its link on the subscription list.
- The example host: the registry client sends its calls with the token, and the menu marks each new page and "Applied subscriptions".
- Each new test fails first, or fails with a break of the code that it covers.

Checked facts (2026-11-18), on Windows 11 build 26300 with the .NET SDK 10.0.404:

| Fact | Source |
|---|---|
| `MsgHatch.AspNetCore` referenced only `MsgHatch.Domain`, and `MsgHatch.Api.Contracts` references only `MsgHatch.Domain`, so the new reference gives no cycle. The generator of D236 found the properties `IReadOnlyList<RegistryChannelResponse>` and `IReadOnlyList<RegistryMessageTypeResponse>` of a public JSON context in a referenced assembly: a client project with `IsAotCompatible` and an `[HttpApi]` interface built with no warning. With one list removed from the context, it gave `MSGHATCH010`. | Two probe projects in a scratch folder with the SDK of `global.json`, and the project files |
| A Blazor Interactive Server host on .NET 10 found the page of each of two libraries in `AdditionalAssemblies`, also of the library that holds the shared parts. A shared part with no route showed on a page of the host and on the pages of both libraries, and an unknown address gave 404. In the example host, the addresses `/msghatch/channels`, `/msghatch/channels/Email`, and `/msghatch/message-types` show their pages with the menu link of the page marked. | A probe app in a scratch folder on `localhost`, and `Get_Page_MarksOnlyTheMenuLinkOfItsPageAsActive` |
| A scratch folder with no `global.json` uses the SDK 11.0.100 of the machine, and `dotnet new blazor` then makes a `net11.0` project. So the probes ran again with the `global.json` of the repository. | `dotnet --list-sdks` and the project file of the probe |
| Over HTTP, an error of the registry writer gives 503 with the member `errorType` of `Unavailable`, and the client gives `Errors.Unavailable`. So the use cases of `RegistryQueriesTestsBase` give the same result for `RegistryManager` and for the client. | `Queries_WriterError_GiveTheErrorOfTheWriter` in `RegistryManagerUnitTests` and in `HttpRegistryQueriesUnitTests` |
| The Razor compiler removes the white space between the elements of a loop, so the text of a cell with two channel links is `EmailSms`. The margin class `me-2` separates them on screen, and the test of the message types page reads the channel elements. | `Render_MessageTypes_ShowsEachRowWithItsDisplayNameItsDescriptionItsEnabledFlagAndItsChannels` |
| A copy of `AdminUiExample` on port 5091 called a copy of `ExampleApp` on port 5081 with a token of the roles `TemplateAdmin` and `RegistryAdmin`. The channel list showed Email, SignalR, and Broker with their features as badges and 6, 2, and 2 message types. The view page of Email showed its six message types. After a PUT that disabled the message type B, and a PUT that disabled the channel Email for C, the view page showed "Message type disabled" for B and "Disabled on this channel" for C, and the message types page showed the mark "disabled" on Email of C. A channel link of the message types page opened the view page of SignalR. The menu marked "Channels" on the list and on the view page, "Message types" on the message types page, and "Applied subscriptions" on the renamed subscription page. | The browser pane, on copies of both apps that ran from a scratch folder with their own SQLite file |
| The 35 unit test projects pass 4,779 tests and skip 1 test: the path limit test of the named pipe signal on Windows. The phase adds 99 tests and test rows. `MsgHatch.Domain.Tests.Unit` passes 1,467 tests, `MsgHatch.AspNetCore.Tests.Unit` 121, `MsgHatch.Api.Contracts.Tests.Unit` 72, `MsgHatch.AdminUI.Tests.Unit` 58, `MsgHatch.Subscriptions.AdminUI.Tests.Unit` 51, `MsgHatch.Api.Client.Tests.Unit` 25, and `AdminUiExample.Tests.Unit` 13. The line coverage of the production code is 98.7 %: `MsgHatch.AdminUI` 100 %, `MsgHatch.Api.Contracts` 100 %, `MsgHatch.Domain` 99.6 %, `MsgHatch.AspNetCore` 97.9 %, `MsgHatch.Subscriptions.AdminUI` 96.2 %, and `MsgHatch.Api.Client` 80.5 %. Each new class has 100 %. The lines with no test in `MsgHatch.Api.Client` are the shared sources `ErrorProblems.StatusCodeOf` and `ApiResults.One`, which have no caller in the package, as `ErrorProblems` has 29.4 % in `MsgHatch.Templates.Api.Client` too. The solution build with `--no-incremental` has no errors and no warnings at commit 10. | `pwsh ./coverage.ps1` on the content of commit 10, and `dotnet build MsgHatch.slnx --no-incremental` |
| The new tests failed with a break of the code that they cover, or before the code of their commit existed. The breaks failed: the registry queries, the default, the selection, and the logging wrapper (12 tests, in three runs), the mappings of the bodies and the GET routes through the queries (8 tests and test rows), the problem bodies of the registry routes (26 test rows, in two runs), the client (20 tests and test rows, in two runs), the channel pages (6 tests), and the message types page (5 tests). The title "Applied subscriptions" (3 tests) and the example host (4 tests and test rows) failed with the files before their commit. | The breaks, each one reverted after its run |

Checks that the phase did not do:
- A trimmed WebAssembly host of the core admin UI. `AddMsgHatchAdminUI` keeps the three pages with `DynamicDependency`, as phase 28 checked for the other packages, and a test checks that the attributes name each routed page of the assembly.
- The registry pages in the dark mode in a browser. They use only the color variables of Bootstrap.
- A token with no role `RegistryAdmin` against a live `ExampleApp`. The bUnit tests check the text of `Rejected`, and the client tests check that 403 gives `Rejected`.

Commits:
1. "Plan phase 31: the registry queries and pages"
2. "Add the registry query interface"
3. "Move the registry bodies and route paths to the shared contracts"
4. "Write the errors of the registry endpoints with ErrorProblems"
5. "Add the HTTP client of the registry queries"
6. "Add the channel list and view pages to the core admin UI"
7. "Add the message types page to the core admin UI"
8. "Rename the subscription message types page to Applied subscriptions"
9. "Show the registry pages in the example admin host"
10. "Describe the registry queries and pages in the design"
11. "Record the commits and the checked facts of phase 31 in the plan"
12. "Record phase 31 as done in README and AGENTS.md"

Commit 1 holds the plan and the decisions (`2d8a9bc`), commit 2 item 2 (`cc72c44`), commit 3 item 3 (`fc69e91`), commit 4 item 4 (`486a0f3`), commit 5 item 5 (`bdaa806`), commit 6 item 6 (`2b7a438`), commit 7 item 7 (`4679f4a`), commit 8 item 8 (`5016572`), commit 9 item 9 (`d36332c`), and commit 10 item 10 (`62d5ee6`). Item 1 is a check, and its results are in the checked facts. The unit test projects of the changed code passed at each commit. The phase adds the package `MsgHatch.Api.Client` and the test project `MsgHatch.Api.Client.Tests.Unit`.

The implementation changed the plan in these points:
- `RegistryQueriesTestsBase<T>` starts its hosts through `IRegistryQueriesTestHost<T>` of the domain tests, and not through a type with the name `IManagementTestHost<T>`. The template tests import the test types of the domain and of the templates, so a second type of that name gives an ambiguous name. `RegistryTestHost.AddRegistry` adds the registry of the tests to a given service collection, so the web server of the client tests uses the same registry.
- The default of `AddMsgHatch` and the selection of `UseRegistryQueries` are scoped tenant services, as the template queries are, because the HTTP client needs a DI scope for its handlers.
- The events 2909 to 2912 are in a second part of the class `Log` of the namespace `MsgHatch.Domain.Management`, in `Log.Registry.cs`, because the wrapper is in that namespace.
- `DeliveryRoutes.WithBodyAsync` gets an optional writer of the problem, so the 400 of a registry body that is not valid JSON also has `errorType`. The delivery routes keep their problems until their own phase.
- Item 4 changes the status of `Unavailable` from 500 to 503. So three tests of the registry routes changed: the rows of the error statuses have each error type, `Delete_WriterError_GivesItsStatus` expects 503, and `Get_WriterError_Gives500` is now `Get_WriterUnavailable_Gives503`. The tests of the paths and of the other status codes did not change.
- The view page finds the channel of its address in the result of `GetChannelsAsync` by its name, because the queries have no read of one channel. An unknown channel gives a `NotFound` error that the page makes. A page that needs the channels and the message types calls both queries, and an error of either query is the error of the page.
- A disabled message type has the state "Message type disabled" also when the channel is in its `DisabledChannels`, because a disabled message type sends on no channel.
- A channel with no feature shows no badge. A test checks that the `DynamicDependency` attributes of `AddMsgHatchAdminUI` name each routed page of the assembly, so a new page with no attribute fails the test.
- Commit 10 also changes the sections 4.2, 4.7, and 5.1 of the design and the list of the AOT packages, because they name the packages, the setup methods, and the files.

Done when: the build has no errors and no warnings, all unit tests pass, and `pwsh ./coverage.ps1` passes.

### Phase 32: channel state and page order

Goal: an operator sees if each channel is up or down, since when, and the state changes of the last 30 days. The admin menu has the order Channels, Message types, Subscriptions, Templates, and Verification. The message types page shows the number of subscriptions of each owner level, and the page "Applied subscriptions" goes away (D274 to D279).

Starting point: the commits of phase 31, `2d8a9bc` to `df73dab`. The owner looked at the pages of phase 31 and asked for these changes:
- "change page order to: Channels, Message Types, Subscriptions, Templates and Verification".
- The applied subscriptions as a column of the message types page, with "one number per each SubscriptionLevel".
- An up or down indicator, an "up since" time with the time since the last down state, and a button History with the down and restored events "in a dialog, or a timeline with segments colored red where the channel was down".

The owner chose "Registry queries" for the channel state, and "Timeline and list" for the history. Then the owner asked to "add the count links to the filtered subscription list and the channel state to the channel view page". So the plan has two commits: `0a0b933` and the commit after it.

The check of item 1 found two limits. MongoDB has no transaction on a standalone server ("MongoDB standalone deployments do not support transactions", the MongoDB manual), and the stores use no transaction (D186). A file system cannot change two files in one atomic step. The owner chose: "detect whether the Mongo connection supports transactions and use the best option for the circumstances, transaction if available". Items 3 and 6 and D277 have the result.

Then the owner changed the design of the channel state: "Refactor the ChannelDown in a way that we have ChannelState records, each recorded only if the state changed from the previous one, so when it got down or get back up. By such an insert-only table we can track history of each channel." And: "Each channel state change record should store not just the timestamp, but the duration from the previous state change event of the same channel, so it would be easy to query and report the availability time percentage." The owner chose to update `NextCheckAtUtc` on the latest row, to keep all rows, to do no data migration ("the library is still in beta"), and to rebuild the commits of the phase after `aeb6c50`. So items 2 to 9 and D277 to D279 describe the insert-only rows, and no store needs a transaction.

1. Check first, before the code:
   - Each of the five outbox stores can write or remove the down state of a channel, and add its event, in one atomic operation: the in-memory store, the file store, a SQLite transaction, an EF Core transaction on SQL Server, and MongoDB. For MongoDB, the check finds how the store keeps two writes atomic now, also on a server with no replica set. If a store cannot do it, the plan changes before the code.
   - The SQLite and EF Core stores add a table to an existing database with their current schema setup, and keep the data. The check names the step of the schema version that each store needs.
   - Bootstrap 5.3.3 of the example host has the class `progress-stacked`.
2. Keep the state of a channel as insert-only rows in the outbox dispatch store (D277):
   - `ChannelState` and `ChannelStateKind` with `Up` and `Down` in `MsgHatch.Domain.Dispatch`. A row has the channel, its version, the kind, `SinceUtc`, `PreviousKind`, `PreviousDuration`, and for `Down` the reason, `NextCheckAtUtc`, the error code, the error name, and the note. `ToDown()` gives the `ChannelDown` of a `Down` row. `ChannelDown` stays as the view of the current down state.
   - The version of the first row of a channel is 1, and each next row has the version of the latest row plus 1. A store keeps a unique key on the channel and the version. `PreviousKind` is the kind of the previous row, and `PreviousDuration` is `SinceUtc` minus the `SinceUtc` of the previous row in whole milliseconds, 0 for a negative difference. Both are null for the version 1. So a report of the up time is `SUM(PreviousDurationMs) WHERE PreviousKind = 'Up'`.
   - A store adds a row only when the state changes (`ChannelState.AfterDown` and `ChannelState.AfterUp`): `SetChannelDownAsync` with the reason `Errors` only on an up channel, with the reason `Operator` unless the channel is paused, and `SetChannelUpAsync` only on a down channel with the given reason. `SetChannelUpAsync` gets `DateTime upAtUtc`.
   - A change is one insert. When another caller added the same version first, the insert adds nothing, and the store reads the new latest row and tries the change again, at most `ChannelState.ChangeTries` times, 3 (`ChannelState.Change` and `ChangeAsync`). After the last try, it gives `Errors.Conflict`.
   - The current state is the latest row. `ClaimDueAsync` and `GetDownChannelsAsync` read it. `TryStartChannelCheckAsync` updates only `NextCheckAtUtc` of the latest row.
   - The new `GetChannelStatesAsync(DateTime fromUtc, CancellationToken ct)` gives the rows of all channels at or after `fromUtc`, and the row of each channel that was current at `fromUtc`, newest first. A store keeps all rows.
   - The in-memory store, `TenantOutboxDispatchStore`, the logging wrapper with the events 1320 and 1321, `OutboxChannelWork`, and `DeliveryManager` change. `TenantOutboxDispatchStore` calls the system store. The callers give the time of `TimeProvider`.
3. Keep the channel states in the file store: one file `{RootPath}/outbox/{channel}/states/{version:D10}.json` for each row, which the store creates with `FileMode.CreateNew`, so of two parallel inserts of one version only the first succeeds. The file `down.json` goes away (D277).
4. Keep the channel states in the SQLite store, in the new table `MsgHatchChannelState` with the primary key `(Channel, Version)` and `INSERT OR IGNORE`. The table `MsgHatchChannelDown` goes away (D277).
5. Keep the channel states in the EF Core store, in the same table on SQL Server, with an insert `WHERE NOT EXISTS` with `UPDLOCK, HOLDLOCK` (D277).
6. Keep the channel states in the MongoDB store, in the new collection `MsgHatchChannelState` with the unique index `UX_MsgHatchChannelState_Version` on `(channel, version)` and one `insertOne`, with no transaction. The collection `MsgHatchChannelDown` goes away (D277).
7. Add the channel state to the registry queries (D278):
   - `RegistryChannel` gets `ChannelState? Current`, the latest row of the channel, with its kind, its start, and the kind and the duration of the previous state. It is null for a channel with no row, which was never down.
   - `IRegistryQueries.GetChannelHistoryAsync(ChannelId channel, CancellationToken ct)` gives the rows of one channel in the window of `ChannelState.HistoryWindow`, 30 days, and the row that was current at the start of the window, newest first. A channel that is not registered gives `Errors.NotFound`.
   - `RegistryManager` reads `GetChannelStatesAsync` of `IOutboxDispatchStore` with the start of the window from `TimeProvider`. An error of the store is the error of the query.
   - The logging wrapper logs the history call with the events 2913 and 2914.
8. Add the channel history to the registry contracts, route, and client (D278):
   - `ChannelDownResponse` moves from `MsgHatch.AspNetCore` to `MsgHatch.Api.Contracts`, with a public `From` and the mapping back. The delivery body `ChannelStatusResponse` keeps it.
   - `RegistryChannelResponse` gets `current`, the latest row as a `ChannelStateResponse`. The new `ChannelStateResponse`, with `previousKind`, and `previousDurationMs` as a number, and its list go into `RegistryEndpointJson`.
   - `RegistryApiRoutes.ChannelHistory` holds `/channels/{channel}/history`. The GET route calls `IRegistryQueries` of `TenantKey.None`, in the registry group with its policy.
   - `IRegistryApi` and `HttpRegistryQueries` get the history call.
9. Show the channel state and history on the channel pages (D279):
   - The column "State" shows the badge "Up" with `text-bg-success`, or "Down" with `text-bg-danger`. A down channel also shows its reason: the error name for `Errors`, or "Paused" and the note for `Operator`.
   - The column "Since" shows the start of the current state in UTC and the time since then, for example "2026-11-18 13:32 UTC (3 d 4 h)", and the previous state with its duration, for example "after Down for 4 min". A channel with no row shows "No down state recorded".
   - The page reads the current time from `TimeProvider`. `AddMsgHatchAdminUI` adds `TimeProvider.System` when the host has none.
   - The button "History" opens `AdminDialog`. The dialog shows a timeline bar of the last 30 days with `progress-stacked`: red with `bg-danger` where the channel was down, and green with `bg-success` where it was up. Under the bar, it lists the rows, newest first: the time, "Down" or "Up", the reason, the error name, the note, and the duration of the previous state.
   - The row that was current at the start of the window gives the state at the start of the bar. With no such row, the channel was up. An error shows in the dialog, and the dialog has Close on the left (D261).
   - `ChannelViewPage` shows the same "State" and "Since" fields. "History" is the main action on the right of `AdminActions`, and opens the same dialog. The list and the view page use the same parts for the state and the dialog.
   - `AddMsgHatchAdminUI` keeps the pages with `DynamicDependency` (D250).
10. Add message type columns and the subscription counts of each level (D275, D276):
    - `MsgHatch.AdminUI` gets `IMessageTypeColumn` with `Header` and `GetCellsAsync(CancellationToken ct)`, which gives `ErrorOr<IReadOnlyDictionary<MessageType, IReadOnlyList<MessageTypeCellItem>>>`. `MessageTypeCellItem(string Text, string? Href)` is one badge of a cell. `AddMessageTypeColumn<TColumn>()` registers a column, with `DynamicallyAccessedMembers(PublicConstructors)` on `TColumn`.
    - `MessageTypeListPage` shows each registered column after its own columns, in the order of registration, and each item of a cell as a badge. An item with an address is a link. An error of a column shows above the list with its header. The cells of that column stay empty, and the other columns still show.
    - `MsgHatch.Subscriptions.AdminUI` gets the internal column "Subscriptions". It counts the stored subscriptions of each message type for each `SubscriptionLevel`, with one call `GetSubscriptionsAsync(new SubscriptionQuery())` of `TenantKey.None`. Each cell has "Default N", "Company N", and "User N", also for 0. `AddMsgHatchSubscriptionsAdminUI` registers it.
    - Each count links to the subscription list with the filters of its message type and its level. `SubscriptionAdminRoutes.ListOf(MessageType type, SubscriptionLevel level)` gives the address, for example `/msghatch/subscriptions?type=OrderShipped&level=Company`, with each value escaped.
    - `SubscriptionListPage` reads the query parameters `type` and `level`, and starts with these filters. A value that is not valid gives no filter for that value. The query parameter `new` of D260 still opens the dialog.
11. Remove the page "Applied subscriptions" (D274): `MessageTypesPage`, `SubscriptionAdminRoutes.MessageTypes`, its `DynamicDependency`, and its link on the subscription list. `ISubscriptionQueries.GetMessageTypesAsync`, its HTTP route, and its client stay.
12. Put the admin pages of the example host in the new order (D274):
    - The menu and the home page have the order Channels, Message types, Subscriptions, Templates, and Verification. "Subscriptions" keeps its mark on the subscription pages, and the menu has no "Applied subscriptions".
    - The README of the example app names the channel state, the history, and the subscription counts, and no longer names the page "Applied subscriptions".
13. Describe the phase in the design and the store guide:
    - The design: the sections 4.19, 4.20, 4.23, and 4.24.
    - `docs/stores.md`: the format of the state rows in each store, the unique key on the channel and the version, the new parameter of `SetChannelUpAsync`, and what a store for another storage must do.
    - AGENTS.md: the exception of D275 to the rule of the admin pages.

Tests:
- `OutboxStoreTestsBase<TStore>`:
  - A written down state adds a `Down` row with the version 1, and no `PreviousKind` and `PreviousDuration`. A down state with the reason `Errors` on a down channel, and a pause on a paused channel, add no row.
  - An up change of a down channel adds an `Up` row with the next version, the `PreviousKind` `Down`, and the `PreviousDuration` of the down state. A call on an up channel, or with another reason, adds no row.
  - `GetChannelStatesAsync` gives the rows of each channel at or after `fromUtc` and the row that was current at `fromUtc`, newest first. Rows older than 30 days stay.
  - Two parallel changes of one channel add one row. `TryStartChannelCheckAsync` keeps the version of the latest row.
  - The in-memory, file, and SQLite stores get these tests in the unit tests, and the EF Core and MongoDB stores in their integration tests. The MongoDB tests pass on a replica set, for example dev-mongo, and on a standalone server, for example the container of Testcontainers.
- `ChannelState.Change` and `ChangeAsync`: a lost insert reads the latest row again, and the third lost insert gives `Errors.Conflict`.
- A golden-file sample of the row format of the file store (section 1.8 of `docs/stores.md`).
- `OutboxChannelWork` and `DeliveryManager` give the time of `TimeProvider` to `SetChannelUpAsync`, and the logging wrapper logs the new store call.
- `RegistryQueriesTestsBase<T>`:
  - A channel with no row, and a down channel with each reason.
  - `Current` is the latest row of each channel, also before the window, with the kind and the duration of the previous state.
  - The history of one channel with the row before the window, newest first, `NotFound` for a channel that is not registered, and the error of the store.
  - `RegistryManager` and the HTTP client get the new rows.
- The logging wrapper of the registry queries: one event for each history call, with the count or the error type.
- The contracts: `ChannelDownResponse` and `ChannelStateResponse` map to their domain types and back, and a name that is not valid gives `SerializationFailed`.
- The pages, with bUnit and `FakeTimeProvider`:
  - The cells "State" and "Since" of an up channel, of a down channel with each reason, of a row with a previous state, and of a channel with no row.
  - The dialog "History": the widths and the colors of the segments of a known list of rows, the start of the bar from the row before the window, the rows of the list, and the text of an error.
  - The view page: the fields "State" and "Since", and "History" opens the dialog.
  - The message types page: the items of a registered column as badges, an item with an address as a link, and the error of a column above the list.
  - The column "Subscriptions": the counts of each level, also 0, and the address of each count.
  - `SubscriptionAdminRoutes.ListOf` escapes its values. The subscription list starts with the filters of `type` and `level`, and a value that is not valid gives no filter.
  - The subscription list has no link to "Applied subscriptions", and the test of the `DynamicDependency` attributes still names each routed page.
- The example host: the menu order, and the mark of each menu link on its page.
- Each new test fails first, or fails with a break of the code that it covers.

Checked facts (2026-11-18), on Windows 11 build 26300 with the .NET SDK 10.0.404:

| Fact | Source |
|---|---|
| The check of item 1 found that the MongoDB stores use no transaction and no session (D186), and that MongoDB has no transaction on a standalone server ("MongoDB standalone deployments do not support transactions", the MongoDB manual). The Testcontainers fallback of the MongoDB tests starts a standalone server, and only the local dev-mongo is a replica set (`rs0`). A file system cannot change two files in one atomic step. The in-memory, SQLite, and EF Core stores can change two rows in one lock or transaction. So the owner changed the design to the insert-only rows, which need no transaction. | A search for `StartSession`, `WithTransaction`, and `IClientSession` in the MongoDB stores, the MongoDB manual, and `MongoDbFixture.cs` |
| `SqliteSchema.Core` runs `CREATE TABLE IF NOT EXISTS` at the first connection of each connection string. So a database file of phase 31 gets the table `MsgHatchChannelState`, keeps its data, and keeps the schema version 1, as the registry tables of phase 16 did. The old table `MsgHatchChannelDown` stays, and the store does not read it. The EF Core package creates no schema, so a host adds a migration of `MsgHatchDbContext` for the new table. | `SetChannelDownAsync_DatabaseWithADownRowOfPhase31_AddsTheStateTableAndReadsNoDownState`, and section 4.1 of `docs/stores.md` |
| Bootstrap 5.3.3 has the classes `progress-stacked` and `progress-stacked>.progress>.progress-bar`. | The file `bootstrap.min.css` of Bootstrap 5.3.3 on jsDelivr |
| A SQLite store serializes its writes, so two parallel changes of one channel in one process never tried to add the same version. A break of `INSERT OR IGNORE` to an insert that replaces a row passed the parallel rows of the contract. A second connection that adds the version after the read of the store and before its insert finds the break. | `SetChannelDownAsync_VersionThatAnotherConnectionInsertsAfterTheRead_KeepsThatRowAndAddsNoRow` |
| On SQL Server, the insert of a state row has the condition `WHERE NOT EXISTS` with `UPDLOCK, HOLDLOCK`. With the condition removed, the second of two parallel inserts gave a key error, and a parallel row failed in each of three runs. So the parallel rows of the contract also check that no change gives an error. | The parallel rows of `OutboxStoreTestsBase` on dev-mssql |
| The MongoDB store passes 356 tests on dev-mongo, a replica set, and 356 tests on the standalone server `mongo:8.3` of Testcontainers. The standalone run uses a copy of the test project with no `appsettings.Local.json`. With the unique index `UX_MsgHatchChannelState_Version` removed, the parallel rows of the contract fail. | `dotnet test` of the test project and of its copy in `artifacts/container-tests` |
| The EF Core integration tests pass 338 tests of the stores and 48 tests of the subscription store on dev-mssql. The MongoDB integration tests pass 50 tests of the subscription store. The solution build with an artifacts path in a scratch folder has no errors and no warnings at commit 15. | `dotnet test` of each integration project, and `dotnet build MsgHatch.slnx --artifacts-path` |
| The 35 unit test projects pass 4,940 tests and skip 1 test: the path limit test of the named pipe signal on Windows. The phase adds 161 tests and test rows. `MsgHatch.Domain.Tests.Unit` passes 1,527 tests, `MsgHatch.Data.FileSystem.Tests.Unit` 340, `MsgHatch.Data.Sqlite.Tests.Unit` 355, `MsgHatch.AspNetCore.Tests.Unit` 125, `MsgHatch.Api.Contracts.Tests.Unit` 85, `MsgHatch.AdminUI.Tests.Unit` 79, `MsgHatch.Subscriptions.AdminUI.Tests.Unit` 58, `MsgHatch.Api.Client.Tests.Unit` 35, and `AdminUiExample.Tests.Unit` 13. The line coverage of the production code is 98.7 %: `MsgHatch.AdminUI` 100 %, `MsgHatch.Api.Contracts` 100 %, `MsgHatch.Data.FileSystem` 99.8 %, `MsgHatch.Data.Sqlite` 99.8 %, `MsgHatch.Domain` 99.6 %, `MsgHatch.AspNetCore` 97.9 %, `MsgHatch.Subscriptions.AdminUI` 96.4 %, and `MsgHatch.Api.Client` 80.8 %, with the same shared sources with no caller as in phase 31. The first report showed lines with no test in `ChannelTimeline` (81.4 %) and in `ChannelState.ChangeAsync`, so commit 16 adds two tests. After commit 16, each new class has 100 %. The example apps of the owner ran from `examples/*/bin/Debug`, so the run used a copy of `coverage.ps1` that builds with `--artifacts-path` in a scratch folder, with no other change. | The copy of `pwsh ./coverage.ps1` on the content of commit 16 |
| The new tests failed with a break of the code that they cover, or before the code of their commit existed. The breaks failed: the domain rows of the versions, the previous state, the window, and the tries, the rows of the file, SQLite, EF Core, and MongoDB stores, the write of `PreviousKind` in each store, the registry queries with the window and the store read, the mappings of `Current` and `previousKind` in the contracts, the history route and client, the state and the dialog of the channel pages, the columns of the message types page, and the subscription counts. In commit 16, the breaks of the success path of `ChangeAsync`, of the merge of two neighbor parts of the timeline, and of the skip of a part with no duration each failed one new test. The test of the menu order failed with the files before commit 14. | The breaks, each one reverted after its run |

Checks that the phase did not do:
- A browser check of the channel pages and the dialog. The bUnit tests check the cells, the segments of the bar, and the rows of the dialog with `FakeTimeProvider`.
- The pages in the dark mode in a browser. They use only the color variables of Bootstrap.
- A database of phase 31 on SQL Server or MongoDB. The EF Core host adds the table with its own migration, and the MongoDB store makes the new collection and its unique index at their first use.

Commits:
1. "Plan phase 32: the channel state and the order of the admin pages"
2. "Record the transaction check of MongoDB in the plan of phase 32"
3. "Plan the insert-only channel states of phase 32"
4. "Keep the channel states as insert-only rows in the outbox dispatch store"
5. "Keep the channel states in the file store"
6. "Keep the channel states in the SQLite store"
7. "Keep the channel states in the EF Core store"
8. "Keep the channel states in the MongoDB store"
9. "Add the channel state and history to the registry queries"
10. "Add the channel history to the registry contracts, route, and client"
11. "Show the channel state and history on the channel pages"
12. "Add message type columns and the subscription counts of each level"
13. "Remove the Applied subscriptions page"
14. "Put the admin pages of the example host in the new order"
15. "Describe the channel state and the new page order in the design"
16. "Test the lines that the coverage report of phase 32 showed with no test"
17. "Record the commits and the checked facts of phase 32 in the plan"
18. "Record phase 32 as done in README and AGENTS.md"

Commit 1 holds the plan and the decisions (`0a0b933` and `fd1d082`), commit 2 the result of the check of item 1 (`aeb6c50`), commit 3 the plan of the insert-only rows (`2b4f71b`), commit 4 item 2 (`1a891b5`), commit 5 item 3 (`7f35192`), commit 6 item 4 (`f821227`), commit 7 item 5 (`d09f9db`), commit 8 item 6 (`b481e01`), commit 9 item 7 (`531b694`), commit 10 item 8 (`12d8616`), commit 11 item 9 (`5d7ac89`), commit 12 item 10 (`d8da986`), commit 13 item 11 (`726eb9d`), commit 14 item 12 (`33859db`), commit 15 item 13 (`90c9038`), and commit 16 the tests of the lines that the first coverage report showed with no test (`42c375d`). Item 1 is a check, and its results are in the checked facts. The unit test projects of the changed code passed at each commit before the rebuild of the history. After the rebuild, the tree of commit 15 was the same as before it, and the commits 4 and 9 built again. The phase adds no project and no package. Commit 5 adds the golden-file sample `ChannelState.v1.json` as an embedded resource of `MsgHatch.Data.FileSystem.Tests.Unit`.

The first commits of items 2 to 6 wrote a down state row and a second table of events in one transaction, and a transaction on MongoDB only when the server is a replica set. The owner replaced this design with the insert-only rows, and the history of the phase was built again from `aeb6c50`. The branch `backup/phase-32-event-table` kept the old commits until the owner deleted it after the phase.

The implementation changed the plan in these points:
- The file store writes a state row to a temporary file, and moves it to the path of its version with no overwrite (`MessageFiles.TryCreate`), not with `FileMode.CreateNew`. So a reader never sees half a file.
- The SQLite tests add a test with a second connection, because the parallel rows of the contract do not find a lost insert in one process (checked facts).
- The badge of the state is `ChannelStateBadge`, because a component with the name `ChannelState` hides the domain type `ChannelState` in the pages.
- The column "Subscriptions" also reads the message types of `IRegistryQueries`, so a message type with no subscription gets the counts 0.
- The README of the example app names the pause route `POST /api/delivery/channels/{channel}/pause` with the role `DeliveryAdmin`.
- Commit 15 also changes the sections 4.5, 4.6, and 5.5 of the design, because they describe the store contract, the store tables, and the contract tests.
- Commit 16 is new. The first coverage report showed two behaviors with no unit test, so the phase has 18 commits.

Done when: the build has no errors and no warnings, all unit tests pass, the integration tests of the EF Core and MongoDB outbox stores pass, also the MongoDB tests on a standalone server, and `pwsh ./coverage.ps1` passes.

### Phase 33: channel check

Goal: an operator checks the health of one channel from the channel list. A check that finds a new state adds a state row, and a check that finds the same state adds no row (D283).

Starting point: the commits of phase 32, `0a0b933` to `136cad8`. The owner asked: "Add a new "Check" or "Test" action to the Channels list rows for checking a channel for up/down and register a state change if the channel state changed. It will be good for testing the UI. The test should not save a new ChannelState record if the state did not change." The owner chose "Registry command" for the API, "Mark it down" for a failed check of an up channel, and "New phase 33". The owner had no preference for a switch that makes a transport of `ExampleApp` unhealthy, so the phase adds none.

1. Check first, before the code:
   - `ITransport.CheckHealthAsync` of each transport of the repository returns an `Error` and does not throw, and `TransportLoggingWrapper` logs each check.
   - The transports of `ExampleApp` return no error from their check. So in the example host, a check only brings a channel up, and a pause gives a down state.
   - The registry group of `ExampleApp` has the policy `RegistryAdmin` for each route, so a POST route in the group needs the same token as the registry pages.
2. Add the channel check command to the registry (D283):
   - `IRegistryCommands` in `MsgHatch.Domain.Management` with `ValueTask<ErrorOr<ChannelCheck>> CheckChannelAsync(ChannelId channel, CancellationToken ct)`.
   - `ChannelCheck(ChannelId Channel, int? ErrorCode, string? ErrorName, bool Changed)`. `Healthy` is true when the check gave no error.
   - `RegistryManager` implements it. It finds the transport of the channel in the `ITransport` services of the host, and calls `CheckHealthAsync`. With no error, it calls `SetChannelUpAsync` with the reason `Errors` and the time of `TimeProvider`, and a new `Up` row notifies the dispatch signal of the channel. With an error, it calls `SetChannelDownAsync` with the reason `Errors`, the code and the name of the error, and `NextCheckAtUtc` after `CheckInterval` of the `ChannelDownOptions` of the channel.
   - The store adds no row when the state does not change (D277): a check with no error of an up channel, a failed check of a channel that is down for errors, and each check of a paused channel. So a check never ends a pause (D106).
   - A channel that is not registered, or that has no transport in the host, gives `Errors.NotFound`. An error of the store is the error of the command.
   - `AddMsgHatch` adds the in-process command as the default scoped tenant service, and `MsgHatchBuilder.UseRegistryCommands` selects another implementation. The logging wrapper logs each check with the events 2915 and 2916: the channel, the error name of the check, and the change, or the error type of the command.
3. Add the channel check to the registry contracts, route, and client (D283):
   - `RegistryApiRoutes.ChannelCheck` holds `/channels/{channel}/check`. The POST route calls `IRegistryCommands` of `TenantKey.None` in the registry group, so the policy of the group applies. It gives 200 with `ChannelCheckResponse`, 400 for a name that is not valid, and the status of `ErrorProblems` for an error of the command.
   - `ChannelCheckResponse(string Channel, int? ErrorCode, string? ErrorName, bool Changed)` with `From` and the mapping back goes into `RegistryEndpointJson`. A name that is not valid gives `Errors.SerializationFailed`.
   - `IRegistryApi` gets the call, and `HttpRegistryCommands` implements `IRegistryCommands`. `UseRegistryApiClient` selects the HTTP client for the queries and for the commands.
4. Add the Check button to the channel list (D283):
   - Each row of `ChannelListPage` gets the button Check, between History and View. A click calls `CheckChannelAsync` of `TenantKey.None`, disables the button until the result, and then reads the channels again.
   - An alert above the list shows the result. A check with no error shows "{channel}: healthy. The channel is up again." or "{channel}: healthy. The state did not change." with `alert-success`. A failed check shows "{channel}: {error name}. The channel is down now." or "{channel}: {error name}. The state did not change." with `alert-warning`. An error of the command shows the text of `AdminErrors` with `alert-danger`.
5. Describe the phase in the design: the sections 4.20, 4.23, and 4.24.

Tests:
- `RegistryCommandsTestsBase<T>`, with the in-process host and the HTTP client:
  - A check with no error of an up channel adds no row, and gives `Changed` false.
  - A check with no error of a channel that is down for errors adds an `Up` row, and gives `Changed` true.
  - A failed check of an up channel adds a `Down` row with the reason `Errors`, the error of the check, and the next check time, and gives `Changed` true.
  - A failed check of a channel that is down for errors, and each check of a paused channel, add no row.
  - A channel that is not registered, and a channel with no transport in the host, give `NotFound`. An error of the store is the error of the command.
- `RegistryManager`: a check that adds an `Up` row notifies the dispatch signal of the channel, and a check with no change does not.
- The logging wrapper of the registry commands: one event for each check, with the error type for an error.
- The route: 200 with the body, 400 for a name that is not valid, and 404 for a channel that is not registered.
- The contracts: `ChannelCheckResponse` maps to `ChannelCheck` and back, and a name that is not valid gives `SerializationFailed`.
- The page, with bUnit: the button of each row, the four texts of the alert with their classes, the text of an error of the command, the second read of the channels, and the disabled button during a check.
- Each new test fails first, or fails with a break of the code that it covers.

Checked facts (2026-11-18), on Windows 11 build 26300 with the .NET SDK 10.0.404:

| Fact | Source |
|---|---|
| The health checks of the SES and Resend clients catch each exception and return an `Error`, and a cancelled token gives `Errors.OperationCancelled`. `TransportLoggingWrapper` logs each check with its error. The transports of `ExampleApp`, `LogEmailClient`, SignalR, and Wolverine, return no error from their check. The registry group of `ExampleApp` has `RequireAuthorization(RegistryAdmin)`, so the POST route needs the token of the registry pages. | `AmazonSimpleEmailServiceClient.cs`, `ResendEmailClient.cs`, `TransportLoggingWrapper.cs`, `LogEmailClient.cs`, and `ExampleApplication.cs` |
| The web server of the HTTP client tests uses the system clock, so `RegistryCommandsTestsBase` adds the fake clock to the services of the server, as the query tests do. With no fake clock, two use cases failed on the HTTP client: the rows had the order of the real time, and the down row had the real time. | `HttpRegistryCommandsUnitTests` before and after the change |
| A path with no route also gives 404, so the route row "Unknown gives 404" passed before the route existed. The use case `CheckChannelAsync_ChannelThatIsNotRegistered_GivesNotFound` of the HTTP client goes through the route, and failed with no route. | `RegistryEndpointsUnitTests.Commands.cs` and the run of the client tests with the selection of the commands removed |
| The 35 unit test projects pass 4,987 tests and skip 1 test: the path limit test of the named pipe signal on Windows. The phase adds 47 tests and test rows. `MsgHatch.Domain.Tests.Unit` passes 1,542 tests, `MsgHatch.AspNetCore.Tests.Unit` 128, `MsgHatch.Api.Contracts.Tests.Unit` 91, `MsgHatch.AdminUI.Tests.Unit` 88, `MsgHatch.Api.Client.Tests.Unit` 49, and `AdminUiExample.Tests.Unit` 13. The line coverage of the production code is 98.7 %: `MsgHatch.AdminUI` 100 %, `MsgHatch.Api.Contracts` 100 %, `MsgHatch.Domain` 99.6 %, `MsgHatch.AspNetCore` 97.9 %, and `MsgHatch.Api.Client` 83.3 %, with the same shared sources with no caller as in phase 31. Each new class has 100 %. The run used the copy of `coverage.ps1` that builds with `--artifacts-path` in a scratch folder, because the example apps of the owner lock `examples/*/bin/Debug`. The solution build with `--no-incremental` had two warnings at commit 5, and has no errors and no warnings at commit 6. | The copy of `pwsh ./coverage.ps1` on the content of commit 5, and `dotnet build MsgHatch.slnx --no-incremental --artifacts-path` |
| The new tests failed before the code of their commit existed, or with a break of the code that they cover. The breaks failed: the notify of the signal on each check, the guard of a cancelled check, the match of the transport, the reason of the up change, the check interval, and the change flag of the result and of the log record (commit 2), the route path, the change flag of the body, the check of the error pair, the error code of the mapping, the selection of the commands, and the check of the body in the client (commit 3), and the disabled buttons, their end, the second read, the class of an error, the texts of the new state, and the class of a failed check (commit 4). Two breaks did not build at first, so they ran again with a break that builds. | The breaks, each one reverted after its run |

Checks that the phase did not do:
- A browser check of the button Check on copies of the example apps. The bUnit tests check the button, the alert, and the second read.
- A failed check in a live host. The transports of the example give no error, and the owner had no preference for a switch that makes one unhealthy.

Commits:
1. "Plan phase 33: the channel check"
2. "Add the channel check command to the registry"
3. "Add the channel check to the registry contracts, route, and client"
4. "Add the Check button to the channel list"
5. "Describe the channel check in the design"
6. "Fix the warnings of the new channel check tests"
7. "Record the commits and the checked facts of phase 33 in the plan"
8. "Record phase 33 as done in README and AGENTS.md"

Commit 1 holds the plan and the decision D283 (`27b35ee`), commit 2 item 2 (`8354fe5`), commit 3 item 3 (`85b3835`), commit 4 item 4 (`9a8a070`), commit 5 item 5 (`21ccf82`), and commit 6 the fix of two warnings of the new tests (`637a5f8`). Item 1 is a check, and its results are in the checked facts. The unit test projects of the changed code passed at each commit. The phase adds no project and no package.

The implementation changed the plan in these points:
- The session of the solution design had an uncommitted plan of the open allocations as phase 33 in the same files. The owner chose the channel check as phase 33, so commit 1 holds only the lines of this plan, and the other plan became phase 34 (`7351cdc`).
- A cancelled check gives `Errors.OperationCancelled` and changes nothing, because a cancel is not an outage. The plan did not name this case.
- `HttpRegistryCommandsUnitTests` runs the use cases on the client host of `HttpRegistryHost`, through a small host of the commands. `IRegistryQueriesTestHost<T>` is generic, so the commands use it too.
- During a check, the Check buttons of all rows are disabled, so one page never runs two checks at the same time.
- Commit 5 also changes the sections 4.2 and 4.7 of the design, which name the setup methods, and the README of the example app, which tells that a check there only ends a down state for errors.
- Commit 6 is new. The solution build at commit 5 had two warnings `xUnit1051`: two checks of no call passed the default cancellation token. So the phase has 8 commits.

Done when: the build has no errors and no warnings, all unit tests pass, and `pwsh ./coverage.ps1` passes.

### Phase 34: open allocations

Goal: the hot path allocates only what section 4.11 permits. The phase removes the avoidable allocations of the event path, of a send, of a subscription cache hit, and of the subscription resolution. Then it measures the three benchmark projects again and records the new budget (D159, D280 to D282).

Starting point: the commits of phase 33. The probe of the plan ran on the production code of phase 32, so item 1 measures again after phase 33. The owner asked to "do the investigation and plan the changes for the open allocations improvements". The owner also said that a template store in a database is not needed yet, because the file template store is enough for now.

The investigation of the plan used a probe outside the repository. The probe ran the benchmark classes of the three performance projects in Release on the production code of phase 32, with an `EventListener` in the process on the event `AllocationSampled` of the .NET 10 runtime (keyword `0x80000000000`). The event samples about one object in each 100 KB at random, so the share of the samples of a type is its share of the bytes. Each scenario had 2,600 to 4,600 samples. The probe found these bytes:

| Scenario | Bytes | Avoidable part |
|---|---|---|
| `ProcessAsync`, 1 route | 3,472 B | About 2.5 KB: the closures of the boundary, the measurement, the route selection, and the registry lookup, the LINQ iterators of the store step, the dictionary and the lists of `RouteGrouping`, the copies of the routes, the set of the topics, and 3 boxed `TenantKey` values |
| `ProcessAsync`, each further route, from 1 to 100 routes | 776 B | The closure of `FindChannel` 94 B, the topic string 46 B, two copies of the routes and the list of the checked routes 212 B, the growth of the set of the targets about 80 B, and the second result array 24 B. The outgoing message, 231 B, stays. |
| `DispatchPendingAsync`, each message of a batch of 100 | 254 B | The `SemaphoreSlim` waiter of `Parallel.ForEachAsync` 88 B, and two boxed `PublishOutcome` values 45 B. The publish try, 91 B, stays. |
| `RunAsync`, each message of a batch of 100 | 237 B | Two boxed `PublishOutcome` values 46 B. The read operation of the work queue, 82 B, stays (D281), and the publish try, 91 B, stays. |
| Subscription cache hit for the defaults, one company, and one user | 448 B | Two owner part strings, about 55 B, two boxed enumerators 60 B, and the empty list of the missing owners 30 B |
| `SubscriptionResolver.Resolve`, each further user of an opt-out, from 1 to 100 users | 1,739 B | The skipped subscriptions in a list, a second list, and an array for each user 728 B, the growth of the opt-out list 218 B, the growth of the pair index 144 B, the candidate list of each pair 153 B, the list of the matching subscriptions 89 B, and a boxed enumerator of the channels 42 B. The result is about 180 B. |

So the 150 B of each route that phase 13 did not attribute are the closure of `FindChannel` and the topic string. The 150 B of each send are the waiter, the two boxes, and the state machines of each batch.

1. Measure the start: run the three benchmark projects at the last commit of phase 33, one at a time, and keep the results for item 10. The probe numbers above give the attribution, and the benchmark numbers give the budget.
2. Remove the closures from the event path (D280):
   - `MessageRegistration.FindChannel` is a loop with no closure.
   - `Boundary` gets the overload `RunAsync<T, TState>(Func<TState, ValueTask<ErrorOr<T>>> run, TState state, CancellationToken ct)`, and `NotificationService` calls it with a static lambda.
   - `NotificationPipeline.MeasureAsync` and the route selection of `ProcessInSpanAsync` get their values as arguments, with no closure.
   - `RouteGrouping` builds its groups with loops, with no closure and no LINQ. `ByChannel` and `ByLanguageAndScope` keep their results.
3. Notify each channel of an event one time (D280):
   - `IChannelRegistration` gets `Topic`, which the registration makes one time with `DispatchTopic.ForChannel`.
   - `StoreAsync` makes the message array and the error array in one loop, each with its exact size. It notifies the topic of each channel with a stored message one time, in the order of the first stored message of the channel, with no `Distinct`.
4. Compose the routes of each channel with no copies of the route list (D280):
   - A first pass checks each route, writes the error of a failed route into the result array, and counts the routes of each channel in a small list of the channels of the event.
   - When all routes are on one channel, no route failed, and the router gave a `MessageRoute[]`, the composer gets that array. Else one new array holds the routes of all channels, in groups by channel and in the order of the router, and one `int[]` holds the position of each route.
   - `IChannelRegistration.ComposeAsync` gets the result array and the positions of its group, writes each outgoing message at the position of its route, and gives `Error?`.
   - The set of the targets gets the capacity of the route count, and one route needs no set.
5. Resolve the tenant services with boxed keys made one time (D280):
   - The internal `TenantKeyBoxes.Of(TenantKey key)` gives one box for `TenantKey.None`, and one box for each tenant, for at most 1,024 tenants. After the limit, each call makes a new box. A `ponytail:` comment names the limit.
   - The keyed lookups of `NotificationPipeline` and `ChannelRegistration` use it, because they run for each event or for each channel of an event.
6. Record the outcome tags of a send with no boxing (D281): a switch gives the literal name of each `PublishOutcome` to `RecordTry` and `RecordSendDuration`.
7. Run the batch of `DispatchPendingAsync` with `Parallel.ForAsync(0, count, ...)` in place of `Parallel.ForEachAsync` over `Enumerable.Range` (D281).
8. Build the subscription cache keys with no owner part strings (D282):
   - `SubscriptionCacheKeys.Key` and `OwnerTag` write the owner part into the key in one interpolation. The text of each key and tag stays the same.
   - `FindForDeliveryAsync` makes the list of the missing owners at the first miss, and reads the companies and the users by index.
9. Reduce the scratch allocations of the subscription resolution (D282):
   - `ResolutionRun` reads its lists by index.
   - `ResolveOverridable` makes no list of the matching subscriptions. A second pass over the subscriptions writes the skipped subscriptions into an array of their exact size.
   - A pair keeps its first candidate in a field, and makes a list only for a second candidate. A pair with one candidate keeps the skipped array of that candidate. A pair with more candidates makes one array of the exact size, in level order.
   - `Merge` counts the deliveries and the opt-outs first, and makes two arrays of their exact sizes.
   - The pair index, the pair list, the set of the seen users, and the list of the scope users get the capacity of the scope.
10. Record the measured budget in the design (D159):
    - Run the three benchmark projects after item 9, one at a time.
    - Section 4.11: the measured table with the numbers of item 1 and of this run, the new budget lines, the line of the wait of a worker (D281), and the line of the resolution (D282). The numbers of the placeholder engine and of the composer replace those of phase 13, which are from before D214.
    - Each open item of section 4.11 goes away, or stays with its measured cause.

Targets, for the benchmark runs of item 10. Each target holds after item 9, or the phase records the measured value and its cause (D159):

| Benchmark | Probe of the plan | Target |
|---|---|---|
| `ProcessAsync`, 1 route | 3,472 B | At most 1,000 B |
| `ProcessAsync`, each further route | 776 B | At most 330 B |
| `DispatchPendingAsync`, each message | 254 B | At most 110 B |
| `RunAsync`, each message | 237 B | At most 190 B |
| Subscription cache hit | 448 B | At most 300 B |
| `SubscriptionResolver.Resolve`, each further user | 1,739 B | At most 500 B |

Tests:
- The use-case tests of the pipeline, the dispatcher, the caching wrapper, and the resolver stay as they are, and pass at each commit, because the behavior does not change.
- The pipeline, with new rows where a new path starts:
  - Routes on one channel as an array and as a `List<MessageRoute>`, routes on two channels in turns, and a failed route in the middle: each outcome keeps the position of its route, and each composer gets the routes of its channel in the order of the router.
  - A second route for the same target on one channel, among three routes, gives `Errors.Conflict` at its position. One route gives no conflict.
  - Routes on two channels notify the topic of each channel one time, in the order of the first stored message. A channel whose routes all fail gets no notify.
- The tenant services: the services of two tenants and of no tenant resolve with the same results at the first call and at later calls.
- The send: a theory over each `PublishOutcome` value. The tag `msghatch.outcome` of `msghatch.publish.tries` and of `msghatch.send.duration` is the name of the value.
- `DispatchPendingAsync` with `MaxDegreeOfParallelism` 4 and 20 messages sends each message one time, with at most 4 sends at the same time.
- The caching wrapper: the key and the tags of a default, of a company with `:` in its id, and of a user keep their text. A hit for one company and one user reads no store.
- The resolver: a unit test calls `Resolve` for 100 users of an opt-out after one call to warm it up. It allows at most the target of each user with `GC.GetAllocatedBytesForCurrentThread()`. The rows of the domain examples check the order of the skipped subscriptions of a pair with one candidate and of a merged pair.
- Each new test fails first, or fails with a break of the code that it covers.

Checked facts of the plan (2026-11-18), on Windows 11 build 26300 with the .NET SDK 10.0.404 and .NET 10:

| Fact | Source |
|---|---|
| The bytes and the types of the investigation table. The probe measured with `GC.GetAllocatedBytesForCurrentThread()` on the thread of the call, and with `GC.GetTotalAllocatedBytes(true)` for the dispatch loops, after 3 seconds of calls to warm up. | The probe `allocprobe` in a scratch folder, with project references to the three performance projects |
| `Parallel.ForEachAsync` over `Enumerable.Range(0, 100)` with 8 workers allocated 99.9 B for each item with a body that completes at once, and 207.7 B with `Task.Yield`. `Parallel.ForAsync(0, 100)` allocated 4.1 B and 118.3 B. | A second probe in a scratch folder, 20,000 batches after 20,000 batches to warm up |
| The waiter of `Parallel.ForEachAsync` is `TaskNode` of `SemaphoreSlim`. The read operation of the work queue is `WaitingReadAsyncOperation` of `System.Threading.Channels`. | The type names of the samples |
| `TenantKey` is a `readonly record struct`, and a keyed service lookup takes `object? serviceKey`, so each lookup boxes the key. | `TenantKey.cs`, and the samples of the type `TenantKey` |
| `PublishOutcome.ToString()` boxes the value in `RecordTry` and `RecordSendDuration`. | The samples of the type `PublishOutcome`, and `MsgHatchMetrics.cs` |
| `MessageRegistration.FindChannel` calls `List<T>.Find` with a lambda that captures the channel, so each route allocates a closure and a delegate. `DispatchTopic.ForChannel` makes a new string at each call, and `StoreAsync` calls it for each stored message. | `MessageRegistration.cs`, `DispatchTopic.cs`, `NotificationPipeline.cs`, and the samples of `Predicate<T>` and `String` |

Checks that the phase does not do:
- The integration tests of the stores, because no store changes.
- An allocation test of an async path in the unit tests, because the Debug build makes each async state machine a class (section 4.11). The benchmarks measure these paths.
- A check of each commit in its own worktree. The unit test projects of the changed code passed at each commit in the working tree, and each commit holds only its own files.
- A probe of the 28 B for each message that the benchmark of `RunAsync` counts more than the probe in the process. Section 4.11 says that its cause is not confirmed.

Checked facts of the build (2026-11-19), on Windows 11 build 26300 with the .NET SDK 10.0.404 and .NET 10.0.15:

| Fact | Source |
|---|---|
| Item 1 ran the three benchmark projects at `adf32d1`, the last commit of phase 33, in a detached worktree of that commit, so the edits of the phase did not change the measured code. Each log has build paths only in that worktree. The first try started in a folder with no `global.json`, so `dotnet` took the SDK 11.0.100, and the build of the generated project failed with `MSB4216`. The second try started in the root of the worktree. The computer slept during the Domain runs of item 1 and of item 10. The deviations of the times are small, and the bytes do not depend on the time. | The logs of the runs, and `git worktree add --detach` |
| The bytes of each benchmark come from the line `// GC:` of its log: the total bytes divided by the operations. They match the column `Allocated`, which BenchmarkDotNet rounds to 0.01 KB above 1 KB. Item 1 matched the probe of the plan: 3,472 B for one route, 775 B for each further route, 254 B for each message of `DispatchPendingAsync`, 1,739 B for each further user, and 448 B for a cache hit. `RunAsync` gave 261 B, and the probe of the plan 237 B. | The logs of item 1 and of item 10 |
| Each target holds except `RunAsync`: one route 688 B (at most 1,000 B), each further route about 304 B (at most 330 B), each message of `DispatchPendingAsync` 108 B (at most 110 B), a cache hit 288 B (at most 300 B), and each further user about 401 B (at most 500 B). `RunAsync` gave 212 B (at most 190 B). A probe in the process with the event `AllocationSampled`, 30,000 batches after 20,000 batches to warm up, gave 184 B for each message: `PublishTry` 89 B, `WaitingReadAsyncOperation` 81 B, and about 15 B of state machines and waits of each batch. | The runs of item 10, and the probe `probe` in a scratch folder with a project reference to `MsgHatch.Domain.Tests.Performance` |
| `default(ErrorOr<T>)` has `IsError` true, and its `Error` gives a new `Uninitialized` error at each read. So the grouping of item 4 cannot find the routes that passed the check from the result array. A checked route holds one shared `Uninitialized` error until its composer writes its outcome. | `ErrorOr.cs` |
| The 35 unit test projects pass 5,007 tests and skip 1 test: the path limit test of the named pipe signal on Windows. The phase adds 20 tests and test rows. `MsgHatch.Domain.Tests.Unit` passes 1,559 tests, and `MsgHatch.Subscriptions.Tests.Unit` 421. The line coverage of the production code is 98.7 %: `MsgHatch.Domain` 99.6 %, `MsgHatch.Subscriptions` 100 %, and `MsgHatch.Email` 100 %. Three lines of the changed classes have no test: the read of a box that another thread added first in `TenantKeyBoxes`, and the names of `Cancelled` and of an unknown value in `MsgHatchMetrics`, which no send records. The solution build with `--no-incremental` has no errors and no warnings at the commits 9 and 11. | The copy of `pwsh ./coverage.ps1` that builds with `--artifacts-path` in a scratch folder, because the example apps of the owner lock `examples/*/bin/Debug`, and `dotnet build MsgHatch.slnx --no-incremental --artifacts-path` at the commits 9 and 11 |
| The new tests failed before the code of their commit existed, or with a break of the code that they cover. The allocation test of the resolution failed on the code before commit 9. The breaks failed: a notify of each channel of the registration (commit 3), the position of an outcome, a missing set for one route, the reverse order of a group, and a conflict check that passes each route (commit 4), the box of another tenant on a hit, and the box of no tenant after the limit (commit 5), two swapped outcome names (commit 6), no limit in the parallel options (commit 7), the owner tag of the default, a company id with no encoding, and an empty list of the missing owners on a hit (commit 8), the reverse order of the skipped subscriptions of one candidate and of a merged pair (commit 9), and a count that does not grow for a repeated channel after the first, and a merged pair that drops the skipped subscriptions of its candidates (commit 11). | The breaks, each one reverted after its run |

Commits:
1. "Plan phase 34: the open allocations of the hot path"
2. "Remove the closures from the event path of the pipeline"
3. "Notify each channel of an event one time with its stored topic"
4. "Compose the routes of each channel with no copies of the route list"
5. "Resolve the tenant services with boxed keys made one time"
6. "Record the outcome tags of a send with no boxing"
7. "Run the batch of DispatchPendingAsync with Parallel.ForAsync"
8. "Build the subscription cache keys with no owner part strings"
9. "Reduce the scratch allocations of the subscription resolution"
10. "Record the measured allocation budget of phase 34 in the design"
11. "Test the lines that the coverage report of phase 34 showed with no test"
12. "Record the commits and the checked facts of phase 34 in the plan"
13. "Record phase 34 as done in README and AGENTS.md"
14. "Read each list item one time in the loops of phase 34"
15. "Read each outcome one time in the older loops of the pipeline"

Commit 1 holds the plan and the decisions D280 to D282 (`7351cdc`), commit 2 item 2 (`35cec23`), commit 3 item 3 (`1c7ccfc`), commit 4 item 4 (`d2a80b7`), commit 5 item 5 (`a68c925`), commit 6 item 6 (`b20e87d`), commit 7 item 7 (`86b10b2`), commit 8 item 8 (`d2a08c8`), commit 9 item 9 (`e43e7ec`), commit 10 items 1 and 10 (`86e0dab`), commit 11 the tests of two behaviors that the first coverage report showed with no test (`fca40ed`), commit 12 the record of the phase (`713f996`), commit 13 README and AGENTS.md (`02820dc`), commit 14 the item reads of the loops of the phase (`6521f76`), and commit 15 the outcome reads of two older loops of the pipeline (`f7e7955`). The tag `phase-34` is on commit 15, and the record of the commits 14 and 15 is a commit after the tag. The commit `47f0384` of the session of phase 32 is on `main` between the commits 3 and 4, and changes one line of the record of phase 32. The unit test projects of the changed code passed at each commit. The phase adds no project and no package.

The implementation changed the plan in these points:
- Item 2: `Boundary.RunAsync` with a delegate stays for the dispatch loops, the inbox work, and the stored registry, and calls the new overload with a state argument.
- Item 4: the channels of an event are in `EventChannels`, a struct that keeps the first channel in fields and makes a list only for a second channel, so an event on one channel allocates nothing for them. A checked route holds one shared `Uninitialized` error until its composer writes its outcome (see the checked facts).
- Item 5: a second new test checks that a tenant after the limit of 1,024 boxes gets its own services. The boxes are static, so the test of two tenants uses tenant ids that no other test uses.
- Item 6: the theory has the five outcomes that a send records. `Cancelled` is not a row, because only `CancelAsync` of a store records it.
- Item 8: the tests of the keys of a company with `:` in its id and of a user, and of a hit with no store call, existed. A new test checks the owner tag of the default, which no test asserted before.
- Item 9: the capacity of a company scope is the number of the loaded users, because the users of the company are not known before the run. When the second pass of the overridable part finds fewer subscriptions than the first pass, it gives an array of the found subscriptions. Only a duplicate instance in the subscriptions of a call can cause this. `Merge` gives arrays, so the subscription router gives the pipeline an array of routes, and the pipeline composes them with no copy.
- Item 10: the design also changes the sections 4.3, 4.8, and 4.9, which described the grouping with `RouteGrouping.ByChannel`, the notify of each channel, and `Parallel.ForEachAsync`. The target of `RunAsync` does not hold, so section 4.11 records the measured value and its cause (D159).
- Commit 11 is new. The first coverage report showed two behaviors with no test: an event with routes on three channels, and a merged pair whose overridable candidate also skipped a subscription. So the plan of 12 commits became 13.
- Commits 14 and 15 are new. After the review of the owner, each loop of the phase and two older loops of the pipeline read each item one time, in place of two or three reads with the indexer. The behavior and the bytes do not change, so these commits add no test. The unit tests of Domain (1,559), Subscriptions (421), and Email (92) passed. So the phase has 15 commits.

Item 1 is a measurement, and its results go into commit 10.

Done when: the build has no errors and no warnings, all unit tests pass, the three benchmark projects run, section 4.11 has the measured table of the phase, and `pwsh ./coverage.ps1` passes.

### Phase 35: registry commands

Goal: an operator changes the stored settings of a channel and of a message type in the admin UI (D118, D284 to D287). The settings are the display name, the description, the enabled flag, and the disabled channels of a message type. A change needs no deploy, so an operator can stop a message type or a channel from the admin pages. The code still defines each channel and each message type (D117). The example app also gets a past history of the channel states, so that the History dialog of phase 32 has data to show (D288).

Starting point: the tag `phase-34` (`f7e7955`) and the record of its loop commits (`bc4dd2b`). The owner asked: "What are registry commands for? Won't channels and message types be registered always from code using DI setup extensions?" After the answer, the owner chose "Registry commands" as phase 35, and then asked: "Include some code for seeding test data simulating channel down events to be able to test the history feature on the UI". The registry routes `PUT` and `DELETE` exist since phase 16, and call `IRegistryWriter`. `IRegistryCommands` has only the channel check of phase 33. So today a person changes a setting only with a raw HTTP call, and the registry pages are read-only.

1. Check first, before the code:
   - The generator of D236 writes a `PUT` call with a body and a `DELETE` call that gives `Task<Error?>` on `IRegistryApi`, as it does for the template and subscription clients.
   - `NavLink` of the menu of `AdminUiExample` matches by prefix. So "Channels" marks `/msghatch/channels/{channel}/edit`, and "Message types" marks `/msghatch/message-types/{type}/edit`.
   - `RegistryManager` reads the entries of the writer in `GetChannelsAsync` and `GetMessageTypesAsync`, so it gives each entry with no second store read.
   - The SQLite dispatch store of `ExampleApp` accepts state changes with times in the past. For a row 40 days old, `GetChannelHistoryAsync` gives the row that was current at the start of the 30-day window.
2. Make the stateless rules of a registry entry public (D285):
   - `RegistryEntryRules` in `MsgHatch.Domain.Routing` becomes public, with `Check(ChannelEntry entry)` and `Check(MessageTypeEntry entry)`. They check the display name, the description, and the revision. They also check that `DisabledChannels` is not null and has each channel one time.
   - The check that each disabled channel is a channel of the message type needs the registry. So it stays in `StoredRegistry`, after the rules.
3. Add the stored entry to the registry queries (D286):
   - `RegistryChannel` gets `ChannelEntry? Entry`, and `RegistryMessageType` gets `MessageTypeEntry? Entry`: the stored entry, or null for no entry. `RegistryManager` takes each entry from the entries that it reads for the revisions. With no writer, each entry is null.
   - `RegistryChannelResponse` gets `entry` as a `ChannelEntryResponse`, and `RegistryMessageTypeResponse` gets `entry` as a `MessageTypeEntryResponse`.
   - Both entry bodies get their mappings back, `ToEntry`. A name that is not valid gives `Errors.SerializationFailed`.
4. Add the save and reset commands to the registry (D284):
   - `IRegistryCommands` gets `SaveChannelAsync`, `SaveMessageTypeAsync`, `ResetChannelAsync`, and `ResetMessageTypeAsync`, with the parameters and the results of `IRegistryWriter`. The revision of an entry is the expected revision, and a save ignores `LastModifiedAtUtc`, as the writer does.
   - `RegistryManager` runs `RegistryEntryRules` first, and then calls the writer. With no writer, each of the four commands gives `Errors.NotFound` with the message "The host has no registry writer. A setup in code cannot change the registry settings."
   - The `PUT` and `DELETE` routes call `IRegistryCommands` of `TenantKey.None`, as the GET routes call the queries (D270). `MapMsgHatchRegistry` maps them in each host. So a host with no writer gives 404 with the problem body and the message of the command. The test `Change_NoWriter_HasNoRoute` becomes a test of that body.
   - The logging wrapper of the commands logs each save and each reset with the events from 2917 on: the channel or the message type, the tenant of its key, and the new revision or the error type. It never logs a display name or a description.
5. Add the save and reset calls to the registry client (D284, D285):
   - `IRegistryApi` gets `PUT` and `DELETE` of `RegistryApiRoutes.Channel` and of `RegistryApiRoutes.MessageType`.
   - `ChannelEntryRequest.From(ChannelEntry)` and `MessageTypeEntryRequest.From(MessageTypeEntry)` give the bodies.
   - `HttpRegistryCommands` runs `RegistryEntryRules` first, and gives the error of a rule with no HTTP call.
6. Add the channel edit page (D287):
   - `ChannelEditPage` at `/msghatch/channels/{channel}/edit`, with the route builder `RegistryAdminRoutes.ChannelEdit(ChannelId)`, uses `AdminEditPage`.
   - The fields are the display name, the description, and the enabled flag. An empty text field saves null, which is the value of the code. With no stored value, the field is empty, and its placeholder shows the value of the code. With a stored value, the placeholder tells that an empty field gives the value of the code.
   - A help text under the enabled flag tells three facts. A change applies to the next events. The outbox still sends the messages that it holds. Another process applies the change within its refresh interval.
   - The actions are Back on the left, and Reset and Save on the right, with Save last (D261). Reset shows only for a stored entry, and asks with `DeleteDialog`.
   - `DeleteDialog` gets the parameter `Action`, with the default "Delete". It is the title, the text of the button, and the noun of the warning, for example "The reset cannot be undone." The details of a reset name the stored values, and tell that a disabled channel is enabled after the reset.
   - A save shows "Saved." and the saved values. A `Conflict` reads the channel again and shows `AdminErrors.ConflictText`. A reset reads the channel again, and shows the values of the code.
   - The view page gets Edit as its main action on the right, after History. Each row of the channel list gets Edit after View.
   - `AddMsgHatchAdminUI` keeps the page with `DynamicDependency` (D250).
7. Add the message type edit page (D287):
   - `MessageTypeEditPage` at `/msghatch/message-types/{type}/edit`, with the route builder `RegistryAdminRoutes.MessageTypeEdit(MessageType)`, uses `AdminEditPage`. It has the fields, the help text, the actions, and the results of the channel edit page.
   - It also shows one check box "Send on {channel}" for each channel of the message type. A cleared box puts the channel into `DisabledChannels`.
   - Each row of the message type list gets Edit.
   - `AddMsgHatchAdminUI` keeps the page with `DynamicDependency` (D250).
8. Seed an example history of the channel states in the example app (D288):
   - `ExampleStartup.SeedChannelHistoryAsync` writes past state rows through `SetChannelDownAsync` and `SetChannelUpAsync` of the outbox dispatch store. The times come before the current time of `TimeProvider`.
   - `Program.cs` calls it at startup in the `Development` environment only, after `RunAsync`, next to the routing verification.
   - It writes rows only for a channel with no state row, that is, a channel whose `Current` in `IRegistryQueries` is null. So a second start adds no row, and a real history stays as it is.
   - Email gets a down state for errors 40 days ago that ends 2 hours later, so the dialog shows the row that was current at the start of the window. Then Email gets a down state for errors 12 days ago for 45 minutes, a pause 5 days ago for 3 hours with the note "Example maintenance", and a down state for errors 26 hours ago for 7 minutes.
   - SignalR gets one down state for errors 20 days ago for 6 hours. Broker gets no row, so the list shows "No down state recorded".
   - Each down state for errors has the error `Unavailable`. Each down state ends with an `Up` row, so each channel is up after the seed, and the example sends as before.
   - The README of the example app tells that a new database file gets this history in `Development`, and that a channel with a state row gets no seed.
9. Describe the phase in the design: the sections 4.20, 4.23, and 4.24, and the edit pages in the README of the example app.

Tests:
- `RegistryEntryRules`: one row for each rule of a channel entry and of a message type entry with `ValidationFailed`, and a valid entry with no error.
- `RegistryCommandsTestsBase<T>`, with `RegistryManager` and with the HTTP client:
  - A save of a new channel entry gives the revision 1. The queries then give the stored values and the entry.
  - A save with an expected revision that is not the stored revision gives `Conflict`.
  - A save of a channel or a message type that is not registered gives `NotFound`.
  - A save of a message type with a disabled channel that is not its channel gives `ValidationFailed`.
  - A reset deletes the entry. The queries then give the values of the code, the revision 0, and no entry.
  - A host with no writer gives `NotFound` with the message of the command for each of the four commands.
  - An error of the writer is the error of the command.
- `RegistryManager`: an entry that breaks a rule calls no writer.
- The client: an entry that breaks a rule gives `ValidationFailed` and sends no request.
- The logging wrapper: one event for each save and each reset, with the error type for an error, and no display name or description in a record.
- The queries: the entry of a channel and of a message type, and null with no entry or with no writer.
- The contracts: each entry body maps to its entry and back, and a name that is not valid gives `SerializationFailed`. The query bodies carry the entry.
- The routes: `PUT` and `DELETE` call the commands of `TenantKey.None`, and a host with no writer gives 404 with `errorType` and the message of the command.
- The pages, with bUnit:
  - The fields with the stored values, the placeholders of the values of the code, and an empty field that saves null.
  - The check box of each channel of a message type, and a cleared box that puts its channel into `DisabledChannels`.
  - The text "Saved.", the text of `Conflict` with the second read, and the text of an error of the save.
  - Reset only for a stored entry, the question with its details, and the second read after a reset.
  - The Edit buttons of the view page, of the channel rows, and of the message type rows, and the addresses of `RegistryAdminRoutes`.
  - `DeleteDialog` with the action "Reset": its title, its button, and its warning.
- The example host: the menu marks "Channels" on the channel edit page, and "Message types" on the message type edit page.
- The example app, on a SQLite file with the fake clock:
  - The seed writes the rows of Email and SignalR with their times, and no row of Broker.
  - After the seed, each channel is up, and the history of Email has the row before the window.
  - A second seed adds no row, and a channel with a state row gets no seed row.
- Each new test fails first, or fails with a break of the code that it covers.

Checked facts (2026-11-19 and 2026-11-20), on Windows 11 build 26300 with the .NET SDK 10.0.404:

| Fact | Source |
|---|---|
| The generator of D236 writes a `PUT` call with a `[HttpBody]` body and a `DELETE` call that gives `Task<Error?>`, as `ISubscriptionApi` and `ITemplateApi` show. The four new calls of `IRegistryApi` build with no warning. | `ISubscriptionApi.cs`, `ITemplateApi.cs`, `IRegistryApi.cs`, and the solution build at commit 4 |
| The links Channels and Message types of `AdminUiExample` are `NavLink` with no `Match`, so they match by prefix. The menu marks "Channels" on `/msghatch/channels/Email/edit`, and "Message types" on `/msghatch/message-types/A/edit`. | `MainLayout.razor` and the new rows of `Get_Page_MarksOnlyTheMenuLinkOfItsPageAsActive` |
| `RegistryManager` calls `IRegistryWriter.GetEntriesAsync` one time in `GetChannelsAsync` and one time in `GetMessageTypesAsync`. So it takes each entry from the entries of that read, with no second store read. | `RegistryManager.cs` |
| The SQLite dispatch store adds a state row with a time in the past, because `ChannelState.AfterDown` and `AfterUp` take the given time with no check. For the down state of Email 40 days ago, the history of Email has 7 rows, and the oldest is the `Up` row of 39 days and 22 hours ago, which was current at the start of the window. A copy of `ExampleApp` in `Development` on port 5081, with its own SQLite file in a scratch folder, wrote the 8 rows of Email and the 2 rows of SignalR at its start. | `SqliteOutboxStore.cs`, `ExampleStartupUnitTests`, and the state table of the copy |
| The 35 unit test projects pass 5,129 tests and skip 1 test: the path limit test of the named pipe signal on Windows. The phase adds 115 tests and test rows. `MsgHatch.Domain.Tests.Unit` passes 1,607 tests, `MsgHatch.AspNetCore.Tests.Unit` 129, `MsgHatch.AdminUI.Tests.Unit` 117, `MsgHatch.Api.Contracts.Tests.Unit` 104, `MsgHatch.Api.Client.Tests.Unit` 68, `ExampleApp.Tests.Unit` 47, and `AdminUiExample.Tests.Unit` 15. The line coverage of the production code is 98.8 %: `MsgHatch.AdminUI` 100 %, `MsgHatch.Api.Contracts` 100 %, `MsgHatch.Domain` 99.6 %, `MsgHatch.AspNetCore` 97.9 %, and `MsgHatch.Api.Client` 85 %, with the same shared source `ErrorProblems` with no caller as in phase 31. The first run at commit 9 gave 98.7 %, and 96.3 % for `MsgHatch.AdminUI`, so commit 10 covers the lines that it found. The runs used the copy of `coverage.ps1` that builds with `--artifacts-path` in a scratch folder, because the example apps of the owner lock `examples/*/bin/Debug`. The solution build with `--no-incremental` has no errors and no warnings at commits 9 and 10. | The copies of `pwsh ./coverage.ps1` at commits 9 and 10, and `dotnet build MsgHatch.slnx --no-incremental --artifacts-path` |
| The new tests did not build before the code of their commit, because their types and members did not exist, or they failed with a break of the code that they cover. The breaks failed: the check of a duplicate disabled channel, the maximum length of a display name, and the check of the registry that each disabled channel is a channel of the message type (commit 2); the entry of a channel and of a message type in `RegistryManager`, the entry of the channel body, and the errors of an entry body that is not valid (commit 3); the rules in `RegistryManager`, the error type with no writer, the mapping of the save and reset routes, the revision and the entry name of the log record, and the disabled channels of the client body (commit 4); the rules in the client, and the description and the disabled channels of `From` (commit 5); the save of an empty field as null, the second read after a `Conflict` and after a reset, Reset with no stored entry, the noun of the warning of `DeleteDialog`, the placeholder of a stored text, the address of Edit on the view page, and the dynamic dependency of the page (commit 6); the disabled channels of a save, the state of the check boxes, the pending changes of the boxes, the address of Edit on the list, the dynamic dependency, and the reset text of a disabled message type (commit 7); and the seed of each channel, the seed with no up rows, and the first down state of Email inside the window (commit 8); and the pending changes "Description" and "Enabled" of the message type page (commit 10). One break did not build at first, because the compiler found an unreachable branch, so it ran again with a break that builds. | The breaks, each one reverted after its run |

Checks that the phase did not do:
- A browser check of the edit pages on copies of the example apps. A token with the role `RegistryAdmin` comes from `dotnet user-jwts`, which writes into the user secrets of `ExampleApp`. The bUnit tests check the fields, the save, the conflict, the reset, and the buttons.
- A break of the new menu rows of `AdminUiExample`. They check the `NavLink` of the host, which the phase does not change.
- A trimmed WebAssembly host and the dark mode of the new pages.
- The EF Core and MongoDB integration tests. The commands call `IRegistryWriter`, and the phase changes no settings store.

Commits:
1. "Plan phase 35: the registry commands"
2. "Make the stateless rules of a registry entry public"
3. "Add the stored entry to the registry queries"
4. "Add the save and reset commands to the registry"
5. "Add the save and reset calls to the registry client"
6. "Add the channel edit page"
7. "Add the message type edit page"
8. "Seed an example channel history in the example app"
9. "Describe the registry commands and the example history in the design"
10. "Pass the item to the save and the reset of the registry edit pages"
11. "Record the commits and the checked facts of phase 35 in the plan"
12. "Record phase 35 as done in README and AGENTS.md"

Commit 1 holds the plan and the decisions D284 to D288 (`db97b3d`), commit 2 item 2 (`3e45196`), commit 3 item 3 (`a3d5aa6`), commit 4 item 4 (`ef7f926`), commit 5 item 5 (`a48b09e`), commit 6 item 6 (`95dad2e`), commit 7 item 7 (`059d88f`), commit 8 item 8 (`5c73e88`), commit 9 item 9 (`08c5cae`), and commit 10 the fix of the lines that the first coverage run found with no test (`82a2519`). Item 1 is a check, and its results are in the checked facts. The unit test projects of the changed code passed at each commit. The solution build had no warning at commits 3 to 7, and with `--no-incremental` at commits 9 and 10. The phase adds no project and no package.

The implementation changed the plan in these points:
- Commit 10 is new. The coverage run at commit 9 found lines of the edit pages with no test: the null checks of the save and the reset, which no user action reaches, and the pending changes "Description" and "Enabled" of the message type page. So the buttons pass the item to the save and the reset, and the test of the pending changes covers the two lines. The phase has 12 commits.
- The new members of `IRegistryCommands` break the build of `HttpRegistryCommands`, and the use cases of `RegistryCommandsTestsBase` run on the HTTP client too. So commit 4 also adds the `PUT` and `DELETE` calls of `IRegistryApi` and the four methods of the client, with the bodies made in the adapter. Commit 5 adds `From` of the bodies in place of them, and the rules before a call.
- Another session made two commits of the subscription form and the example app between commits 3 and 4: `68d067d` and `d850359`. The history stays as it is.
- The logging wrapper has two events, 2917 for a save or a reset and 2918 for an error, with the name of the operation as a field, as the events 2906 and 2907 of the writer. It does not have a pair of events for each command.
- `RegistryManager` runs the rules before it checks the writer. So an entry that breaks a rule gives `ValidationFailed` also in a host with no writer.
- The edit pages show the pending changes, because section 4.24 asks this of each edit page. The plan did not name them.
- The public component `RegistryEntryFields` holds the display name, the description, the enabled flag, and the help text of both edit pages. The message type page puts its check boxes into its child content.
- A save reads the item again, so "Saved." shows the values of a second read. Only a read gives the value of the code for the placeholder of a text that the save cleared.
- A text field with only white space saves null, as an empty field does. The rules would give `ValidationFailed` for it.
- On the view page of a channel, History becomes an outline button, because Edit is the main action. Back of an edit page goes to its list.
- The test host `RegistryHost` of the route tests gets the property `Services`, and `RegistryTestHost` gets `EntryCommandRows` and `RunEntryCommandAsync`, which the use cases and the logging tests share.
- Commit 9 also changes the line of `MsgHatch.AdminUI` in the project table and the sentence about the setup of `MsgHatch.AspNetCore`. The decisions D284 to D288 stay "Recommended", as D280 to D282 of phase 34 do.

Done when: the build has no errors and no warnings, all unit tests pass, and `pwsh ./coverage.ps1` passes.

### Phase 36: delivery API

Goal: the delivery management gets the same API boundary as the subscriptions, the templates, and the registry (D289 to D294). `IDeliveryManager` becomes a query interface and a command interface. The bodies move to the contracts package, the routes write their errors with `ErrorProblems`, and `MsgHatch.Api.Client` gets the delivery client. Phase 37 adds the admin pages on this client.

Starting point: the tag `phase-35` (`7269509`) and four commits after it, which the record of phase 35 does not name:
- `9ee0be0`: the action bar of the edit pages shows the pending changes and the alert "Saved.".
- `0a35632`: each changed field of the edit pages has a yellow border.
- `940264e`: the list filters apply at each change, with no Show button.
- `b5be5f4`: the text filters of the template list apply after a pause of 500 ms.

The owner chose the roadmap item "Delivery API", then "Two phases (Recommended)", and then all four groups of pages for phase 37. For the content of a message, the owner asked for the options with short examples, and then chose "JSON text" (D290).

1. Check first, before the code:
   - The generator of D236 reads a success body of type `JsonElement` from a property of the JSON context. So the client gives the content text with no content type registry.
   - `ExampleApp` maps both delivery route groups with the one prefix `/api/delivery`, so one prefix of the client serves both groups.
   - The callers of `IDeliveryManager` are `MsgHatch.AspNetCore`, the setup of `MsgHatch.Domain`, `NotificationHistory` of `WolverineExample.Consumer`, and their tests.
   - List the tests of the delivery routes that expect 500 for an error type that has its own status in `ErrorProblems`. These tests change with item 6.
2. Write lists and times as query values in the generator (D293):
   - A query value of type `IReadOnlyList<T>`, with `T` a type that the generator writes already, gives one `name=value` pair for each item. Null and an empty list give no pair.
   - A `DateTime` value has the ISO 8601 text of D57, which is the format `O` of a UTC time. A value of another type still gives the diagnostic of an unsupported value.
3. Add the public rules of a delivery request (D292):
   - `DeliveryRules` in `MsgHatch.Domain.Management` checks the limit of a page, the ids, the order of the created times, a bulk action with no filter, the length of a pause note, a global action of a tenant key, and a `maxCount` less than 1. Each failed rule gives `Errors.ValidationFailed` with the message that the manager gives today.
   - `DeliveryManager` calls the rules in place of its own checks. The check that `finishedBeforeUtc` is not after the current time stays in the manager, because the clock of a client can differ.
4. Split the delivery manager into a query interface and a command interface (D289, D290):
   - `IDeliveryQueries` and `IDeliveryCommands` in `MsgHatch.Domain.Management` get the methods of D289, and `IDeliveryManager` goes away. `DeliveryManager` implements both.
   - The two content methods give `MessageContent(Guid Id, string Json)`, with the JSON that `MsgHatchJson` writes with the content type registry. `OutgoingMessageDetail.Trace` becomes the JSON text of the route trace, written with the newest registered version of its type. An unknown id still gives `Errors.NotFound`.
   - `AddMsgHatch` registers both interfaces as scoped default tenant services with their logging wrappers. `UseDeliveryQueries` and `UseDeliveryCommands` select another implementation, and a second selection gives the setup error of D62. The two wrappers keep the event ids of `DeliveryManagerLoggingWrapper`.
   - The routes call the queries or the commands of the key of `tenantId`. The bodies and the status codes do not change in this item.
   - `NotificationHistory` of the Wolverine example reads the summaries through `IDeliveryQueries`, and the typed envelope through `IOutboxStore.GetAsync` of its tenant.
5. Move the delivery bodies to the shared contracts (D291):
   - The delivery bodies and `DeliveryEndpointJson` move to `MsgHatch.Api.Contracts`, with public `From` methods. The response bodies get their mappings back to the domain types. A name that is not valid gives `Errors.SerializationFailed`.
   - `src/Shared/DeliveryApiRoutes.cs` holds the route paths, the names of the query values, and the format and the parse of a cursor `{CreatedAtUtc}_{Id}`. `MsgHatch.AspNetCore` and `MsgHatch.Api.Client` compile it.
   - The paths and the JSON of the bodies do not change, so the existing tests of the bodies stay green.
6. Write the errors of the delivery routes with `ErrorProblems`, and add the route of the test data (D233, D291):
   - The problem body gets `errorType` and `detail`. `ValidationFailed` and `NotFound` keep 400 and 404. Each other error type gets the status of `ErrorProblems.StatusCodeOf`, for example 503 for `Unavailable`. A body that is not valid JSON also gives a problem with `errorType`.
   - `DELETE {prefix}/test-data` in the overview group calls `DeleteTestDataAsync` of `TenantKey.None`, and gives 200 with `inboxMessages` and `outboxMessages`. A `tenantId` gives 400, as for pause, resume, and purge.
7. Add the delivery client to `MsgHatch.Api.Client` (D294):
   - `IDeliveryApi` with `[HttpApi(typeof(DeliveryEndpointJson))]`, the adapters `HttpDeliveryQueries` and `HttpDeliveryCommands`, `DeliveryApiClientOptions` with its validator, and `UseDeliveryApiClient` with an overload with `Uri baseAddress`.
   - The adapter of a tenant key sends its tenant as `tenantId`. The global commands send no `tenantId`.
   - Each adapter runs `DeliveryRules` first, and gives the error of a rule with no HTTP call.
   - The content methods read the body as a `JsonElement`, and give its text.
8. Describe the phase in the design: the sections 4.2, 4.7, 4.19, and 4.23, and the list of the AOT packages if it changes. Change `docs/stores.md` if it names the delivery manager. The README of the example app gets the route of the test data.

Tests:
- The generator: a list query value with two items, with one item, empty, and null. A `DateTime` value in the format `O`. The diagnostic for a list of an unsupported type.
- `DeliveryRules`: one row for each rule with `ValidationFailed`, and a valid request with no error.
- `DeliveryQueriesTestsBase<T>` and `DeliveryCommandsTestsBase<T>`, with `DeliveryManager` and with the HTTP client. They take their use cases from the existing tests of the delivery manager:
  - The pages of the inbox and the outbox with each filter, the cursor of the next page, and the test flag.
  - The detail of an outgoing message with its trace as JSON text and its tries, and `NotFound` for an unknown id.
  - The content of a received message and of an outgoing message as JSON text, and `NotFound` for an unknown id.
  - The traffic counts and the channel states.
  - Pause, resume, retry, cancel, delete test data, and purge, with their counts and their errors.
  - A global command of a tenant key gives `ValidationFailed`.
  - An error of a store is the error of the method.
- The client: a request that breaks a rule gives `ValidationFailed` and sends no request. The tenant of a key goes as `tenantId`. The options and their validation, the setup error of a second selection, `Unavailable` for a network error, and `Rejected` for 401 and 403.
- The logging wrappers: one event for each call, with the event ids of the delivery manager.
- The contracts: each body maps to its domain type and back, a name that is not valid gives `SerializationFailed`, and a cursor text gives its cursor and back.
- The routes: the problem body of D233 for each error type, and the route of the test data with its 400 for a `tenantId`.
- The Wolverine example: the catch-up still gives the missed notifications.
- Each new test fails first, or fails with a break of the code that it covers.

Checked facts (2026-11-20), on Windows 11 build 26300 with the .NET SDK 10.0.404:

| Fact | Source |
|---|---|
| The generator of D236 reads a success body of type `JsonElement` from a property of a JSON context in a referenced assembly. A probe in a scratch folder, with `[JsonSerializable(typeof(JsonElement))]` in one assembly and `Task<ErrorOr<JsonElement>>` in an `[HttpApi]` interface of a second assembly, built with warnings as errors, and `GetRawText` gave the text of the body. So the client gives the content text with no content type registry. | The probe, and the build of `IDeliveryApi` at commit 7 |
| `ExampleApp` maps `MapMsgHatchDelivery` and `MapMsgHatchDeliveryContent` with the one prefix `/api/delivery`, so one prefix of the client serves both groups. | `ExampleApplication.cs` |
| The callers of `IDeliveryManager` were `DeliveryEndpoints`, `DeliveryRequestValues`, and `DeliveryRoutes` of `MsgHatch.AspNetCore`, `ServiceCollectionExtensions` of `MsgHatch.Domain`, `NotificationHistory` of `WolverineExample.Consumer`, and the tests `DeliveryEndpointsUnitTests`, `DeliveryHost`, `DeliveryManagerUnitTests`, `DeliveryManagerLoggingWrapperUnitTests`, and `NotificationHistoryUnitTests`. `docs/stores.md` does not name the delivery manager. | A search of `src`, `tests`, `examples`, and the documents |
| One test of the delivery routes expected 500 for an error type with its own status in `ErrorProblems`: the row `Unavailable` of `ManagerError_Type_GivesItsStatusCodeWithAProblemDetailsOfTheErrorName`. Commit 6 replaces it with a row for each status of `ErrorProblems`. No test of `ExampleApp` calls a delivery route. | `DeliveryEndpointsUnitTests.Errors.cs` and a search of `tests/ExampleApp.Tests.Unit` |
| `MsgHatchJson` escapes each character that is not ASCII, so the JSON text of a content is ASCII. A break that decoded the content as ASCII did not fail for this reason, and a break of the id of the content replaced it. | The break of commit 4 |
| The 35 unit test projects pass 5,384 tests and skip 1 test: the path limit test of the named pipe signal on Windows. The phase adds 231 tests and test rows: `MsgHatch.SourceGeneration.Tests.Unit` passes 70 tests, `MsgHatch.Domain.Tests.Unit` 1,681, `MsgHatch.AspNetCore.Tests.Unit` 141, `MsgHatch.Api.Contracts.Tests.Unit` 141, `MsgHatch.Api.Client.Tests.Unit` 168, and `WolverineExample.Consumer.Tests.Unit` 16. The use cases of `DeliveryQueriesTestsBase` and `DeliveryCommandsTestsBase` run on `DeliveryManager` and on the HTTP client. The client tests of the templates and the subscriptions, which use the changed generator, pass 134 and 123 tests. The line coverage of the production code is 98.8 %: `MsgHatch.Api.Contracts` and `MsgHatch.SourceGeneration` 100 %, `MsgHatch.Domain` 99.6 %, `MsgHatch.AspNetCore` 97.6 %, and `MsgHatch.Api.Client` 93.2 %. Each new class of the phase has 100 %. The only class with lines that no test covers in these packages is the shared source `ErrorProblems`, as in phase 31. The run used the copy of `coverage.ps1` that builds with `--artifacts-path` in a scratch folder, because the example apps of the owner lock `examples/*/bin/Debug`. The solution build with `--no-incremental` has no errors and no warnings at commit 8. | The copy of `pwsh ./coverage.ps1`, and `dotnet build MsgHatch.slnx --no-incremental --artifacts-path` |
| `ExecuteAsync_ConsumerAndEmailPublisherWithTheNamedPipeSignal_PublisherSendsTheEventOfTheConsumerWithNoPoll` of `ExampleApp.Tests.Unit` failed two times of three while the coverage run ran the same test in a second process. Alone, the project passed three times of three, and the coverage run passed it. The second process is not the cause, because each run makes its own pipe name prefix. The cause: the test read the first wait of the fake clock, which is the refresh timer of the stored registry, as the wait of the publisher loop. So the consumer could notify before the publisher served the pipe of the email topic, and that notification is lost (D192). Commit `70e3ba4` makes the test wait until the pipe exists. | The test runs of `ExampleApp.Tests.Unit`, and the diagnostic and fault injection runs of commit `70e3ba4` |
| The new tests did not build before the code of their commit, because their types and members did not exist, or they failed with a break of the code that they cover. Against the routes of commit 5, 28 new tests and rows of commit 6 failed. The breaks failed: a list of each item type, a list as a route value, the time format `s`, and only the first item of a list (commit 2); empty ids, `createdTo` as no filter of an outbox bulk action, and no rules in the outbox page of the manager (commit 3); no trace text, the content with an empty id, no logging wrapper of a selected command, no log of the outgoing content, each route with the key of no tenant, and no envelope read in the catch-up (commit 4); no check of the target id, no trace in a detail, no check of a tenant, a cursor with six digits, and a channel state with no down state (commit 5); and queries with no tenant, no rule of the traffic, a content of each JSON kind, a cursor that does not parse as the last page, a pause with no note, and the query name `createdFromUtc` (commit 7). | The breaks, each one reverted after its run |

Checks that the phase did not do:
- A run of `ExampleApp` with a call of the new route `DELETE /api/delivery/test-data`, and of the error bodies. A token with the role `DeliveryAdmin` comes from `dotnet user-jwts`, which writes into the user secrets of `ExampleApp`. The route tests and the client tests run both route groups on a `TestServer`.
- A GET with many ids on Kestrel. The default limit of a request line of Kestrel is 8 KB, and an id is 41 characters of the query, so a query with about 190 or more ids can get 414. `DeliveryRules` allows 1,000 ids, as the manager did before. `TestServer` has no such limit.
- A trimmed or an AOT host with the delivery client. The trim and AOT analyzers of the client and contracts packages give no warning.
- The EF Core, MongoDB, SES, Resend, and Wolverine integration tests. The phase changes no store, no email client, and no broker client.

Commits:
1. "Plan phases 36 and 37: the delivery API and pages"
2. "Write lists and times as query values of the generated clients"
3. "Add the public rules of a delivery request"
4. "Split the delivery manager into query and command interfaces"
5. "Move the delivery bodies and route paths to the shared contracts"
6. "Write the errors of the delivery endpoints with ErrorProblems"
7. "Add the HTTP client of the delivery API"
8. "Describe the delivery API in the design"
9. "Record the commits and the checked facts of phase 36 in the plan"
10. "Record phase 36 as done in README and AGENTS.md"

Commit 1 holds the plans of phases 36 and 37 and the decisions D289 to D298 (`847bb0e`), commit 2 item 2 (`7022a1d`), commit 3 item 3 (`8a4ac90`), commit 4 item 4 (`e6e1e52`), commit 5 item 5 (`620c1f3`), commit 6 item 6 (`ae2bd2b`), commit 7 item 7 (`0ee1068`), and commit 8 item 8 (`3c7f78b`). Item 1 is a check, and its results are in the checked facts. The unit test projects of the changed code passed at each commit, and the solution build had no warning at each commit. The phase adds no project and no package.

The implementation changed the plan in these points:
- Commit 8 also changes the sections 2, 4.4, 4.6, 4.9, 4.15, 4.18, 6, and 7 of the design, because they named `IDeliveryManager` or the status 500. The decision rows keep their old names. `docs/stores.md` and the list of the AOT packages do not change.
- `MsgHatchJson` gets the internal `SerializeTrace`, which writes the trace with the newest registered version of its type. A trace type that the host does not register gives `Errors.SerializationFailed`, where the route threw `InvalidOperationException` before.
- The delivery manager was a singleton tenant service. D289 makes it a scoped default of both interfaces. So `NotificationHistory`, a singleton, opens its own DI scope for the queries. A message that a purge removes between the page and the store read is left out of the catch-up, where it gave `NotFound` before.
- The use cases of the four files of `DeliveryManagerUnitTests` move to the two base classes, which reuse `IRegistryQueriesTestHost<T>` and `InProcessRegistryQueriesHost`. `DeliveryTestServices` holds the substitutes, the host setup, and the theory rows, because a generic class has no static members (CA1000). `DeliveryManagerLoggingWrapperUnitTests` becomes `DeliveryLoggingWrappersUnitTests`, with one row for each of the 15 calls. A route test checks the commands of a tenant too.
- Commit 5 moves the name checks of the contracts from `RegistryWireValues` to `WireValues` in a file of its own, with a check of a tenant id, so the registry and the delivery bodies share them. The descriptor of a channel state from a body has the settings type `ChannelSettings`, because the body has no settings type.
- Commit 6 moves the problem writer of the registry routes to `ApiProblems`, so both route groups write one body, and `WithBodyAsync` needs no problem writer of its caller. A body that is not JSON content still gives 415 with no `errorType`.
- Commit 7 also gives `Errors.SerializationFailed` for a content body that is not a JSON object, because the null check of the generator does not see the JSON null of a `JsonElement`. `HttpRegistryHost` of the client tests also maps both delivery route groups, and the test of the public types of the client package names the three new types.

Done when: the build has no errors and no warnings, all unit tests pass, and `pwsh ./coverage.ps1` passes.

### Phase 37: delivery pages

Goal: an operator sees the traffic, the outbox, and the inbox in the admin UI (D295 to D298). The operator looks at one message with its tries, its trace, and its content, retries and cancels messages, pauses and resumes channels, and deletes the test data. The pages use the delivery client of phase 36.

Starting point: the commits of phase 36. The owner chose four groups of pages: "Outbox and messages", "Pause and resume", "Inbox", and "Traffic and cleanup".

1. Check first, before the code:
   - `AdminList` pages its items in the page. A list of server pages needs the buttons Newer and Older in place of the page numbers.
   - The token of `AdminUiExample` needs the roles `DeliveryAdmin` and `DeliveryContent`. A token with no role `DeliveryContent` gets `Rejected` only for the content.
   - A page formats the JSON text with `Utf8JsonWriter` and `Indented`, with no reflection, so a trimmed host keeps it (D237).
2. Add the outbox list page (D295):
   - `OutboxListPage` at `/msghatch/outbox`, with the route builder `DeliveryAdminRoutes.Outbox`, uses `AdminListPage`. Its filters are the status, the message type, the channel, the target, the created times, the source message, and the test flag.
   - The filters go into `OutboxQuery`, and apply at each change. A text filter applies after a pause of 500 ms, as in `b5be5f4`.
   - `AdminList` gets the parameter `Pager`, which replaces its page numbers. The outbox list gives the buttons Newer and Older. Older reads the page after the `Next` cursor. Newer goes back to the cursor of the page before, which the page keeps.
   - Each row shows the created time, the status as a badge, the message type, the channel, the target, the tries as "3 / 8", the last error, and the button View.
   - The toolbar has "Retry filtered" and "Cancel filtered", which are disabled with no filter (D292). Each one asks with `AdminDialog`, and then an alert shows "Matched N, changed M.". After the action, the page reads the list again.
   - `DeliveryAdminRoutes.OutboxOf(...)` gives the address of the list with filters, so another page links to it.
3. Add the outgoing message page (D296):
   - `OutgoingMessagePage` at `/msghatch/outbox/{id}` uses `AdminEditPage`. It shows the summary, the tries in a table, and the trace as formatted JSON.
   - The content shows only after a click on "Show content", so the page reads it only on request. With no role `DeliveryContent`, the content area shows the text of `Rejected`, and the rest of the page stays.
   - The actions are Back on the left, and Cancel and Retry on the right. Each one acts on the query of the one id, and shows its result. "Changed 0" shows "The message did not change, because it is done, cancelled, leased, or expired."
   - A link opens the page of the received message of its source.
4. Add the inbox list page and the received message page (D295, D296):
   - `InboxListPage` at `/msghatch/inbox` has the filters of `InboxQuery`, the same pager, and "Retry filtered" and "Cancel filtered".
   - `ReceivedMessagePage` at `/msghatch/inbox/{id}` reads its summary with a page of its one id, and shows the event on request, as in item 3. A link opens the outbox list with the filter of its source message.
5. Add pause and resume to the channel pages (D297):
   - The channel list and the channel view page also read `IDeliveryQueries.GetChannelsAsync`. They show the pending messages, the pending test messages, and the oldest due time of each channel. An error of the delivery query shows above the list, and the registry columns still show.
   - The button Pause opens `AdminDialog` with a note of at most 500 characters. The button Resume shows for a down channel. After an action, the page reads the channels again, so the state shows the new row.
6. Add the traffic page (D298):
   - `TrafficPage` at `/msghatch/traffic` shows the counts of the inbox and of the outbox, with the filters of `TrafficQuery`. Each count links to its list with the filters of its row.
   - "Delete test data" asks with `DeleteDialog`, and shows the two counts after the delete.
   - "Purge" opens a dialog with the finish time and the maximum count, and shows the two counts after the purge.
7. Show the delivery pages in the example admin host (D298):
   - `UseDeliveryApiClient` with the token handler, and the section `MsgHatch:DeliveryApiClient` with `http://localhost:5080/` and the prefix `/api/delivery`.
   - The menu and the home page get "Traffic", "Outbox", and "Inbox" after "Verification".
   - The README of the example app and AGENTS.md tell that the token needs the roles `DeliveryAdmin` and `DeliveryContent`, and name the 403 of a token with no such role.
   - `AddMsgHatchAdminUI` keeps each new page with `DynamicDependency` (D250).
8. Describe the phase in the design: section 4.24.

Tests:
- The pages, with bUnit:
  - The outbox list: the rows, each filter in the query, the buttons Newer and Older with their cursors, the empty state, and the texts of `Unavailable` and `Rejected`.
  - "Retry filtered" and "Cancel filtered": disabled with no filter, the question, the counts, and the second read.
  - The outgoing message page: the summary, the tries, the trace, the content only after the click, the text of `Rejected` in the content area, Cancel and Retry with their results, and `NotFound` with the link back.
  - The inbox pages: the same use cases, and the link to the outbox list of the source message.
  - The channel pages: the pending counts, the error of the delivery query above the list, Pause with its note and its length check, Resume only for a down channel, and the second read.
  - The traffic page: the counts with their links, "Delete test data" with its question and counts, and "Purge" with its dialog and counts.
  - The addresses of `DeliveryAdminRoutes`, and a `DynamicDependency` for each new page.
- The example host: the delivery client sends its calls with the token, and the menu marks each new page.
- Each new test fails first, or fails with a break of the code that it covers.

Checked facts (2026-11-20), on Windows 11 build 26300 with the .NET SDK 10.0.404:

| Fact | Source |
|---|---|
| `AdminList` paged its items in the page with `PageOf` and `AdminPager`, so a list of server pages needed the parameter `Pager`. With a pager, the list shows each item that it gets, and shows the pager also under an empty page. | `AdminList.razor` before commit 1 |
| `ExampleApp` puts the policy `DeliveryAdmin` on the group of `MapMsgHatchDelivery`, and the policy `DeliveryContent` only on the group of `MapMsgHatchDeliveryContent`. The client of phase 36 gives `Rejected` for a 403 with no `errorType`. So a token with no role `DeliveryContent` gets `Rejected` only for the content. | `ExampleApplication.cs`, and the client tests of phase 36 |
| `JsonDocument.Parse` and `Utf8JsonWriter` with `Indented`, the new line `\n`, and `JavaScriptEncoder.UnsafeRelaxedJsonEscaping` give no warning of the trim and AOT analyzers of `MsgHatch.AdminUI`. The page writes the JSON text as HTML text, which escapes it. | The build of `MsgHatch.AdminUI` at commit 2 |
| An `OutboxQuery` or an `InboxQuery` with `IncludeTest` false does not match a test message, also with its id in `Ids`. So Cancel and Retry of one message, and the read of one received message, send the test flag. A new test found the missing flag before commit 2. | `QueryFilters.Match`, and the test of commit 2 |
| Razor removes the white space after an `@if` block, so the buttons Pause and History of a channel row touched. A test of the row text found it, and the row gets a space after the block, as `ChannelStateBadge` does. | The test of commit 4 |
| `dotnet test -v q` writes no names of the failed tests, only their counts. The break runs of this phase recorded the counts, and each break failed at least one test of its filter. | The break runs |
| The 35 unit test projects pass 5,510 tests and skip 1 test: the path limit test of the named pipe signal on Windows. The phase adds 116 tests and 4 test rows to `MsgHatch.AdminUI.Tests.Unit`, which passes 243 tests, and 1 test and 5 test rows to `AdminUiExample.Tests.Unit`, which passes 21 tests. The line coverage of the production code is 98.8 %, and `MsgHatch.AdminUI` has 100 %, so each new class of the phase has 100 %. The first coverage run, after commit 7, gave 99.4 % for `MsgHatch.AdminUI`, with two classes under 100 %, and commit 8 adds their tests. The run used the copy of `coverage.ps1` that builds with `--artifacts-path` in a scratch folder, because the example apps of the owner lock `examples/*/bin/Debug`. The solution build with `--no-incremental` has no errors and no warnings at commit 9. | The copy of `pwsh ./coverage.ps1`, and `dotnet build MsgHatch.slnx --no-incremental --artifacts-path` |
| `ExecuteAsync_ConsumerAndEmailPublisherWithTheNamedPipeSignal_PublisherSendsTheEventOfTheConsumerWithNoPoll` of `ExampleApp.Tests.Unit` failed in the second of three coverage runs, while other `dotnet` processes ran on the machine. Alone, the project passed 47 tests, and the other two coverage runs passed it. The phase changes no code of `ExampleApp`. The cause is a fault of the test, which commit `70e3ba4` fixes (see the checked facts of phase 36). | The coverage runs, and a run of `ExampleApp.Tests.Unit` alone |
| The new tests did not build before the code of their commit, because their types and members did not exist, or they failed with a break of the code that they cover. The breaks failed: the token handler and the prefix of the delivery client, the pager of `AdminList`, the escape of `OutboxOf`, the address of a message, the dynamic dependency, the texts of the tries, the time, and the result, the badge Test, each filter of the query, the times in UTC, the test flag of the address, the select that applies at once, the pause, the guard of an earlier read, Newer, Older, the first page after a change of a filter, the bulk actions with no filter, the action of the question, Back, the second read, the result after a change of a filter, the class of an error, an error of the query, an invalid filter, and the empty text (commit 1, 35 breaks); the source link, the address of a received message, the summary fields, the empty time, the order and the error of the tries, the indents, the escape and the text that is not JSON, the content at once, the key of the content panel, the error of the content, the query of one id, Retry, the second read, the reason of no change, the actions with no message, Back, the dynamic dependency, the route constraint, the texts of no tries and no trace, and the classes of the result (commit 2, 23 breaks); the type, the test flag, the times, and the check of the inbox query, the test flag of `InboxOf` and of the address, the status that applies at once, the bulk actions, Retry, the question, View, the empty text, the tries, Newer, the guard of an earlier read, the result after a change of a filter, the test flag, `NotFound`, the source link, the content, Retry, the second read, and the reason of the received page, the default text and the classes of `DeliveryResultAlert`, two dynamic dependencies, the route constraint, and the reason of the outgoing page (commit 3, 31 breaks); the pending counts, the oldest due time, the error of the delivery query, Pause or Resume, the second read after a pause and a resume, the error of a resume, the space after Pause, the trim of the note, an empty note, the rule check of the note, the error of a pause, the reset of the note, and Back, on the list and on the view page (commit 4, 21 breaks); the status, the times, and the test flag of the traffic query, the test flag, the channel, and the times of the links, the second read, the question, Cancel, the counts and the classes of a delete, the default maximum and the default time of the purge, its rule, its time check, its UTC time, its error, its second read, Back, the status that applies at once, the error of the report, the dynamic dependency, the address, and the rows of the inbox (commit 5, 25 breaks); the menu links of the delivery pages (commit 6, 2 breaks); and the classes of the badges Done and Cancelled, and the loading state of the traffic lists (commit 8, 3 breaks). Two breaks of commit 5 passed at first: the test flag of an inbox link, because the inbox row of the test had no test flag, and a status change with no read, because the test changed the other filters after it. The test data and a new test fixed both gaps, and both breaks then failed. | The breaks, each one reverted after its run |

Checks that the phase did not do:
- A run of `AdminUiExample` against `ExampleApp` with a token of the roles `DeliveryAdmin` and `DeliveryContent`, and with a token with no such role. A token comes from `dotnet user-jwts`, which writes into the user secrets of `ExampleApp`. The host tests render each new page on a `TestServer` with a recording handler, and the client tests of phase 36 check the 403 of each route group.
- A look at the pages in a browser: the light and the dark mode, the inputs `datetime-local`, the pager, and the dialogs. The bUnit tests check the markup, not the layout.
- A trimmed or an AOT host with the delivery pages. The trim and AOT analyzers of `MsgHatch.AdminUI` give no warning, and a test checks a `DynamicDependency` for each page.
- The EF Core, MongoDB, SES, Resend, and Wolverine integration tests. The phase changes no store, no email client, and no broker client.

Commits:
1. "Add the outbox list page"
2. "Add the outgoing message page"
3. "Add the inbox pages"
4. "Add pause and resume to the channel pages"
5. "Add the traffic page"
6. "Show the delivery pages in the example admin host"
7. "Describe the delivery pages in the design"
8. "Test the status badges and the loading state of the traffic page"
9. "Record the commits and the checked facts of phase 37 in the plan"
10. "Record phase 37 as done in README and AGENTS.md"

The plan of this phase is in commit 1 of phase 36 (`847bb0e`). Commit 1 holds item 2 and the first bullet of item 7 (`1fa32ae`), commit 2 item 3 (`9843e2f`), commit 3 item 4 (`b5950ec`), commit 4 item 5 (`ce3e66a`), commit 5 item 6 (`e259c5f`), commit 6 the rest of item 7 (`9657f51`), commit 7 item 8 (`b982382`), and commit 8 the two tests that the coverage run asked for (`c510c23`). Item 1 is a check, and its results are in the checked facts. The unit test projects of the changed code passed at each commit, and the solution build had no warning at each commit. The phase adds no project and no package.

The implementation changed the plan in these points:
- Commit 1 already selects the delivery client in `AdminUiExample`, with the token handler and the section `MsgHatch:DeliveryApiClient`, because the host maps the new pages from commit 1, and the channel pages need `IDeliveryQueries` from commit 4. The host has no outbox store, so the default `DeliveryManager` cannot serve them. Commit 6 adds the menu, the home links, the README, and AGENTS.md.
- Each page gets its `DynamicDependency` in the commit of the page, and the test of the dependencies checks each commit.
- A value of the address that is not valid goes into its field, and the list shows `ValidationFailed`, so the user sees the field to correct. The subscription list drops such a value.
- Commit 2 adds `DeliveryAdminRoutes.Inbox` and `ReceivedMessage(Guid)` for the link to the source message, and commit 3 adds `InboxOf` for the links of the traffic page.
- Commit 3 moves the state of a delivery list from `OutboxListPage` and `CursorPages` to `DeliveryListState`, so both lists share the cursors, the pause, the guard of an earlier read, and the result. `DeliveryResultAlert` shows the result on the four pages.
- Cancel and Retry of one message ask no question, because the plan names none. "Retry filtered" and "Cancel filtered" ask first.
- The pause dialog checks the note with `DeliveryRules.CheckPause`, and has no character counter, so the limit of 500 characters stays in one place. Pause and Resume follow the state of `ChannelStateBadge`, so a row shows the button of its badge.
- The traffic page reads no filters from its address, because no page links to it with filters.
- Commit 4 changes the expected rows of three channel tests, because the rows have the new cells and the button Pause.
- The first coverage run, after commit 7, found two behaviors with no test: the badge classes of the statuses Done and Cancelled, and the loading state of the traffic lists. The new commit 8 adds their tests, so the record and the README become commits 9 and 10.

Done when: the build has no errors and no warnings, all unit tests pass, and `pwsh ./coverage.ps1` passes.

### Phase 38: Amazon SNS broker client

Goal: the broker channel publishes to Amazon SNS with the first direct broker client, `MsgHatch.Broker.AmazonSns` (D134, D299 to D302). SNS fans out each message to the SQS queues and the other subscriptions of its topic. The client uses the AWS SDK of the SES client, so a host keeps one SDK version and one credential setup.

Starting point: the tag `phase-37` (`b2ecb6b`). The owner chose "AmazonSns client" as the next phase. A separate session looks for the cause of the unstable named pipe test of `ExampleApp.Tests.Unit`, which phases 36 and 37 recorded. It does not change the broker code.

The broker contract has no destination and no JSON of the payload: `BrokerPublish` holds the message id, the tenant, the payload object, and the headers. Wolverine selects its routes from the payload type and writes the payload itself, but a direct client must do both. So item 2 adds the content type and the JSON type information of the payload to `BrokerPublish` (D299).

1. Check first, before the code:
   - The version of `AWSSDK.SimpleNotificationService` that uses the same `AWSSDK.Core` as `AWSSDK.SimpleEmailV2` 4.0.106.7, and the version of `AWSSDK.SQS` for the integration tests, in `Directory.Packages.props`.
   - The request of the `Publish` action in the pinned version: `TopicArn`, `Message`, and `MessageAttributes` with `DataType` and `StringValue`, and `MessageId` of the response. Also the exception types of D302.
   - The limits in the documentation of SNS: at most 10 message attributes to an SQS subscription with raw message delivery, the rules of an attribute name, an empty attribute value, and the size limit of a message with its attributes. The plan knows 256 KiB for the size, and the check confirms or corrects it.
   - `ContentJsonTypeInfo.Options.GetTypeInfo(payload.GetType())` of the content type entry gives the type information of the payload for a source-generated context of a consumer, for example the context of `BrokerEnvelopeNotice` in `ExampleApp` and `BrokerTestJsonContext` of the broker tests.
2. Add the content type and the payload JSON to a broker publish (D299):
   - `BrokerPublish` gets `string ContentType`, the content type of the outgoing message, for example `Broker:DEvent`, and `JsonTypeInfo PayloadJson`, the JSON type information of the run-time type of the payload.
   - `BrokerTransport` gets `IContentTypeRegistry`, finds the entry of the content type and the version of the message, and takes `PayloadJson` from the options of its JSON type information. A message with no entry gives `Errors.ValidationFailed`.
   - `WolverineBrokerClient` does not change, because Wolverine writes the payload itself.
3. Add the package `MsgHatch.Broker.AmazonSns` (D300, D301):
   - `AmazonSnsBrokerClient : IBrokerClient` on `IAmazonSimpleNotificationService`. Each publish is one `Publish` call: the topic of the content type, the payload JSON as the message, and each header as a `String` message attribute. The message id of the response is the provider message id of the receipt.
   - `AmazonSnsOptions` in the section `MsgHatch:AmazonSns` holds `Region`, `DefaultTopicArn`, and `Topics`, a map from a content type to a topic ARN. A content type with no topic and no default topic gives `Errors.NotFound` with no call.
   - The client gives `Errors.ValidationFailed` with no call for a message with more than 10 headers, and for a header name or value that SNS does not accept as a message attribute.
   - The source-generated validator of the options checks the region, each ARN, and that at least one topic exists. It rejects a FIFO topic, an ARN that ends with `.fifo`.
   - `UseAmazonSnsBroker(Action<AmazonSnsOptions>? configure = null)` registers the options, the validator, the SDK client of the region, and the client with `UseBrokerClient`. The package references only `MsgHatch.Broker` and `AWSSDK.SimpleNotificationService`.
   - The solution gets the package and `tests/MsgHatch.Broker.AmazonSns.Tests.Unit`.
4. Map the errors and check the health of the SNS client (D302):
   - An `IExceptionClassifier<AmazonSnsBrokerClient>` of the host comes first, as for the SES client.
   - `ThrottledException` gives `Errors.RateLimited`. `InvalidParameterException` and `InvalidParameterValueException` give `Errors.Rejected`, also for a message over the size limit.
   - `NotFoundException`, `AuthorizationErrorException`, and the KMS exceptions give `Errors.Unavailable` and a Critical log, so the messages stay pending until an administrator acts.
   - `HttpRequestException`, `InternalErrorException`, and a service status of 500 or more give `Errors.Unavailable`. A cancelled token gives `Errors.OperationCancelled`. Each other exception gives `Errors.Exception`.
   - `CheckHealthAsync` calls `GetTopicAttributes` for each configured topic, and gives the first error.
5. Add the integration tests of the SNS client:
   - `tests/MsgHatch.Broker.AmazonSns.Tests.Integration` reads the region, the topic ARN, and the URL of an SQS queue with a raw message delivery subscription to the topic from `appsettings.Local.json`, which git ignores. `appsettings.json` next to it describes each key. With no settings, each test is skipped.
   - A publish arrives in the queue with the payload JSON as the body and each header as a message attribute. The test deletes each message that it receives.
   - The health check gives no error, and a topic that does not exist gives `Errors.Unavailable`.
   - The phase creates no AWS resource. The owner creates the topic, the queue, and the subscription.
6. Describe the phase in the design: the sections 4.2, 4.6, 4.7, 4.15, and 5.5, and the broker part of section 6. `AGENTS.md` gets the command of the SNS integration tests with its settings, as for the SES tests.

Tests:
- The broker transport: `BrokerPublish` carries the content type and the JSON type information of the payload, and a message with no entry gives `ValidationFailed`. The tests of the Wolverine client stay green.
- `AmazonSnsBrokerClientUnitTests` gets `BrokerClientTestsBase<AmazonSnsBrokerClient>`, with a driver on a substitute of `IAmazonSimpleNotificationService`.
- The request: the topic of the map, the default topic, the payload JSON as the message, each header as a `String` attribute, and the provider message id of the receipt.
- The limits: no topic gives `NotFound` with no call, 10 headers pass, 11 headers give `ValidationFailed` with no call, and an invalid attribute name or an empty value gives `ValidationFailed` with no call.
- The errors: one row for each exception of D302, the classifier first, a cancelled token, and the Critical log of the errors that need an administrator.
- The health check: one `GetTopicAttributes` call for each configured topic, and the first error.
- The options: one row for each rule of the validator, the binding of the section, and the registrations of `UseAmazonSnsBroker`.
- The integration tests of item 5, skipped with no settings.
- Each new test fails first, or fails with a break of the code that it covers.

Checked facts (2026-11-22), on Windows 11 build 26300 with the .NET SDK 10.0.404:

| Fact | Source |
|---|---|
| `AWSSDK.SimpleEmailV2` 4.0.106.7 needs `AWSSDK.Core` [4.0.102.14, 5.0.0). `AWSSDK.SimpleNotificationService` 4.0.100.22 and `AWSSDK.SQS` 4.0.100.21 need the same lower bound. The versions just before them need 4.0.102.13, and the versions after them need a later core. The restore of the SNS package and of its integration tests gives `AWSSDK.Core` 4.0.102.14. | The nuspec files on nuget.org, and `project.assets.json` |
| In 4.0.100.22, `PublishRequest` has `TopicArn`, `Message`, and `MessageAttributes`, `MessageAttributeValue` has `DataType` and `StringValue`, and `PublishResponse` has `MessageId`. `GetTopicAttributesRequest` has `TopicArn`. Each exception type of D302 exists. The error list of `Publish` in the API reference has `KMSThrottling`, and no `Throttled`. | The XML documentation of the package, and the API reference of `Publish` |
| SNS sends at most 10 message attributes to an SQS subscription with raw message delivery, and discards a message with more attributes there. A name has only `A-Z`, `a-z`, `0-9`, `_`, `-`, and `.`. It has no period at the start or at the end, and no two periods in a row. It has at most 256 characters, and does not start with `AWS.` or `Amazon.` in any case of the letters. A name, a type, and a value must not be empty. SNS does not support a surrogate in a value. | The SNS developer guide: message attributes, and raw message delivery |
| The size limit of a message with its attributes is the attribute `MaximumMessageSize` of the topic: 262,144 bytes (256 KiB) by default, and at most 1,048,576 bytes (1 MiB). A larger message gives `InvalidParameter`. So the 256 KiB of item 1 is only the default. | The API references of `Publish` and of `MessageAttributeValue` |
| SNS does not retry a delivery that fails with a client-side error, and discards the message, unless the subscription has a dead-letter queue. Section 6 of the design records this risk. | The SNS developer guide: dead-letter queues |
| `ContentJsonTypeInfo.Options.TryGetTypeInfo(payload.GetType())` gives the type information of the payload for `BrokerTestJsonContext`, and for the context of `BrokerEnvelopeNotice` of `ExampleApp`. The transport tests write the payload with it, and the broker test of `ExampleApplicationUnitTests` sends through the transport. | The tests of commit 2, and `ExampleApp.Tests.Unit` |
| The configuration key `MsgHatch:AmazonSns:Topics:Broker:DEvent` binds no topic, because the colon separates two sections. So the key of `Topics` is the name of the registration, for example `DEvent`. | A probe test, which the phase did not keep |
| A client that reads `IOptions<T>.Value` in its constructor gives the failure of invalid options two times at startup, in an `AggregateException`, because the setup check builds the transports. So the SNS client reads its options at the first call, as the SES client does. | The startup test of commit 3 |
| `[RegularExpression]` accepts an empty text. So `Validate` of the options checks `DefaultTopicArn`, and an empty value is not valid. | The options tests of commit 3 |
| xUnit gave a theory row with one surrogate in a text to the test with a changed text, and the client sent it. A `[Fact]` that makes the text in code checks one surrogate. | The first run of the tests of commit 3 |
| After D299, 5 tests of the broker and Wolverine setup methods sent a broker message whose content type the host did not register, and failed with `ValidationFailed`. They get a registry with the entry of `BrokerMessages`. | The run of the broker tests at commit 2 |
| The 36 unit test projects pass 5,627 tests and skip 1 test: the path limit test of the named pipe signal on Windows. The phase adds 3 tests to `MsgHatch.Broker.Tests.Unit`, which passes 49 tests, and the new `MsgHatch.Broker.AmazonSns.Tests.Unit` passes 109 tests. `MsgHatch.Broker.Wolverine.Tests.Unit` passes 39 tests, as before. The 3 SNS integration tests are skipped with no settings. The line coverage of the production code is 98.8 %, and `MsgHatch.Broker` and `MsgHatch.Broker.AmazonSns` have 100 %. No example app of the owner ran, so `pwsh ./coverage.ps1` ran as it is. The solution build with `--no-incremental` has no errors and no warnings at commit 6. | `pwsh ./coverage.ps1`, and `dotnet build MsgHatch.slnx --no-incremental` |
| The new tests did not build before the code of their commit, or failed before it, or failed with a break of the code that they cover. The 3 new transport tests failed against a transport with no lookup. The breaks of commit 3 failed: the topic map, the default topic, the prefix of the key, the limit of 10 headers in both directions, each rule of an attribute name, the empty value, the surrogate, the data type, the message, the receipt, the topic ARN, the mapping of `Rejected`, `Unavailable`, and a cancelled token, the error text, the FIFO topic, each rule of the options, the section, the client of the host, the region, the startup validation, the configuration in code, and the missing region (36 breaks). 25 new tests of commit 4 failed before its mapping, and its breaks failed: the health check, its distinct topics, its default topic, the topics of the registrations, its order, its cancelled token, the classifier and its order, each exception of D302, the 500 boundary, the Critical log, its event id, its level, its text, and the log of a rejected message (25 breaks). A break that failed only on a compile error ran again in a form that compiles. | The break runs |

Checks that the phase did not do:
- The SNS integration tests against a real topic and queue. With no settings, the 3 tests are skipped. The owner creates the topic, the queue, and the subscription with raw message delivery, and puts the settings into `appsettings.Local.json`.
- A message over the size limit of a real topic. A unit test checks that `InvalidParameterException` gives `Rejected`.
- The SES, Resend, Wolverine, EF Core, and MongoDB integration tests. The phase changes no store and no email client, and the Wolverine client does not change.
- The benchmarks. The broker transport adds one lookup in a frozen dictionary, and one type lookup that the JSON options cache, for each send.

Commits:
1. "Plan phase 38: the Amazon SNS broker client"
2. "Add the content type and the payload JSON to a broker publish"
3. "Add the Amazon SNS broker client"
4. "Map the errors and check the health of the Amazon SNS client"
5. "Add the integration tests of the Amazon SNS client"
6. "Describe the Amazon SNS broker client in the design"
7. "Record the commits and the checked facts of phase 38 in the plan"
8. "Record phase 38 as done in README and AGENTS.md"
9. "Wait the time that the provider asks for after a rate limit"
10. "Read the wait of the provider in the SES and Resend clients"

Commit 1 holds the plan and the decisions D299 to D302 (`8d69922`). Commit 2 holds item 2 (`f663036`), commit 3 item 3 (`0ef9c1a`), commit 4 item 4 (`3a60c5f`), commit 5 item 5 (`1442e8d`), and commit 6 item 6 (`cdef2da`). Item 1 is a check, and its results are in the checked facts. The unit test projects of the changed code passed at each commit. The phase adds the projects `MsgHatch.Broker.AmazonSns`, `MsgHatch.Broker.AmazonSns.Tests.Unit`, and `MsgHatch.Broker.AmazonSns.Tests.Integration`, and the packages `AWSSDK.SimpleNotificationService` 4.0.100.22 and `AWSSDK.SQS` 4.0.100.21.

The implementation changed the plan in these points:
- The key of `Topics` is the name of the broker registration, for example `DEvent`, and not the content type, because a configuration key cannot hold the colon of `Broker:DEvent`. D300 records it.
- `KMSThrottlingException` gives `RateLimited`, and not `Unavailable` with a Critical log, because a throttle needs no administrator. D302 records it.
- A payload type that the JSON options of the envelope do not know also gives `ValidationFailed`, as a message with no entry does.
- The tests of the broker and Wolverine setup methods with no message type register the content type of `BrokerMessages` with `BrokerHost.AddContentTypeOfBrokerMessages`, because the transport needs its entry.
- The contract tests of a broker client compare the payload by value, and give the header `msghatch-tenant` for a tenant, as the transport does. The SNS client writes the payload as JSON, and SNS has no field for the tenant.
- The SNS client also refuses a header value with a surrogate, because SNS does not support it.
- The health check calls `GetTopicAttributes` one time for each distinct topic, and stops at the first error.
- The design also gets `AmazonSnsOptions` in section 4.4, the SNS client in the list of classifiers of section 4.12, and two risks in section 6: the delivery of SNS to the subscriptions, and the limits of the message attributes.
- After the record, the owner asked for commit 9 (D306). `Error` gets the optional `RetryAfter`, and the next try time of the inbox and the outbox waits for it, at most `MaxDelay` after the try. The SNS client reads `x-amz-retry-after` and `Retry-After`, and gives `RateLimited` for the codes `Throttled`, `Throttling`, and `KMSThrottling` and the status 429. A real SNS client of SDK 4.0.100.22 on a fake HTTP handler showed that a throttle of `Publish` arrives as `AmazonSimpleNotificationServiceException` with the code `Throttled`, not as `ThrottledException`, so the mapping of commit 4 gave `Exception` for it. The SDK sent one request for the status 400 and for 429, with no retry of its own, and its throttle check gives false for the codes `Throttled` and `KMSThrottling`. The SDK uses `x-amz-retry-after` only when the environment variable `AWS_NEW_RETRIES_2026` is `true`. No source of this phase shows that SNS sends either header. The 10 new test rows of the SNS client and 4 of the 7 new test rows of the domain failed before the code. The other 3 rows, where the schedule wins or the error is permanent, failed with a break, and each of the 14 breaks of the code failed at least one test.
- Then the owner asked for commit 10: the SES client and the Resend client also read the wait of the provider (D306). The reader of the two AWS headers moves from the SNS client into `src/Shared/AwsRetryAfter.cs`, which the SNS package and the SES package compile. A real SES client of SDK 4.0.106.7 on a fake HTTP handler gave `TooManyRequestsException` for a 429 response and `LimitExceededException` for its code, so the SES mapping already gives `RateLimited`. The SDK sent 3 requests, because it retries these codes itself, and the inner `HttpErrorResponseException` gave both wait headers. The Resend API reference documents the headers `retry-after`, the seconds to wait before the next request, and `ratelimit-reset` on a 429 response, and the client reads only `retry-after`. 5 of the 12 new test rows failed before the code. The rows with no wait passed before it, and failed with a break. Each of the 9 breaks of the code failed at least one test. The Wolverine client gives no wait, because Wolverine does not give the response of its transport, and an exception classifier gives only an error type.

Done when: the build has no errors and no warnings, all unit tests pass, the SNS integration tests pass or are skipped with no settings, and `pwsh ./coverage.ps1` passes.

### Phase 39: MongoDB change stream signal

Goal: the dispatch loops of hosts on different machines wake when a message arrives, with a change stream of the MongoDB stores in place of a poll (D102, D303, D304). The signal needs no infrastructure other than the MongoDB replica set of the stores.

Starting point: the plan of phase 38 (`8d69922`). The owner asked how modular the step between the inbox and the routing is. `IDispatchSignal` already separates it, with `InProcessDispatchSignal` and `NamedPipeDispatchSignal`. The owner then chose "Plan the Mongo change stream as Phase 39 and the direct RabbitMQ as Phase 40". A change stream needs a replica set, for example the local `dev-mongo` with `replicaSet=rs0`.

1. Check first, before the code:
   - The collection names of the inbox and the outbox of `MongoDbStoreOptions`, and the field of the channel of an outgoing document, so that a change gives its topic.
   - With a store for each tenant, each tenant has its own database. A watch on the client, with a filter on the collection names, sees the changes of each tenant database.
   - `InProcessDispatchSignal` is public, so the new signal gives each change to a local instance, and keeps the wait rules of section 4.6 with no copy.
   - A change stream of the pinned driver on a server with no replica set gives an error that the signal can return.
2. Add the change stream signal to `MsgHatch.Data.MongoDb` (D303):
   - `MongoDbDispatchSignal : IDispatchSignal` watches the inserts into the inbox and the outbox. An insert into the inbox notifies `DispatchTopic.Inbox`, and an insert into the outbox notifies the topic of its channel.
   - The watch runs in one background task from the first `WaitAsync`, and feeds a local `InProcessDispatchSignal`. `WaitAsync` waits on that local signal.
   - A broken watch makes `WaitAsync` return an error, so a loop polls (section 4.9), and the signal starts the watch again after a pause. The signal keeps no resume token, because a missed change costs at most one poll.
3. Notify through a signal collection (D304):
   - `NotifyAsync` inserts a small document with the topic into the collection `msghatch_signals`, which has a TTL index of one minute. The watch also watches this collection. So a retry, a resume, or a channel check on one machine wakes the loops of each machine.
   - An insert of a message needs no notify, because its insert is the signal. The pipeline still calls `NotifyAsync`, and the extra document costs one small write.
4. Add the setup method (D303):
   - `UseMongoDbDispatchSignal()` selects the signal with the client and the database of the MongoDB stores. A setup with no MongoDB stores gives a setup error.
5. Add the integration tests: two signals on one database of the integration MongoDB, an insert through the store of the first signal, and the wake of a wait of the second signal, for the inbox, a channel, and a `NotifyAsync`.
6. Describe the phase in the design: the sections 4.2, 4.6, 4.7, and 4.9, and `docs/stores.md`.

Tests:
- Unit tests: the mapping of a change to its topic, and the setup error with no MongoDB stores.
- Integration tests of item 5, and a wait that returns an error when the watch breaks.
- The dispatch signal contract tests of phase 21, with the MongoDB signal as one more implementation.
- Each new test fails first, or fails with a break of the code that it covers.

Checked facts (2026-11-22), on Windows 11 build 26300 with the .NET SDK 10.0.404:

| Fact | Source |
|---|---|
| The collection names are constants of the stores, not options: `MongoDbInboxStore.CollectionName` is `MsgHatchInbox`, and `MongoDbOutboxStore.CollectionName` is `MsgHatchOutbox`. `MongoDbStoreOptions` has only `ConnectionString` and `DatabaseName`. An outgoing document has the name of its channel in the top-level field `channel`, which the claim filter and `IX_MsgHatchOutbox_Due` also use. | The source of the stores and of their options |
| The MongoDB stores have no storage for each tenant: only the SQLite package calls `UseStorageForEachTenant`. They keep each tenant in one database, with the field `tenant`. So a watch of the database of the stores sees each tenant. A watch of a database did not see an insert into `MsgHatchInbox` of another database, and a watch of the client sees each database of the server. So the signal watches the database, not the client. | The source, section 5.5 of `docs/stores.md`, and a probe on dev-mongo |
| `InProcessDispatchSignal` is a public sealed class of `MsgHatch.Domain`, so the signal gives each change to its own instance. | The source |
| On a `mongo:8.3` server with no replica set, `WatchAsync` of `MongoDB.Driver` 3.14.0 throws `MongoCommandException` with the code 40573: "The $changeStream stage is only supported on replica sets or mongos." It is a `MongoException`, so the signal gives `Errors.Unavailable`. | A probe on a container of the phase, which the phase removed |
| A watch of a database opens also when the database does not exist yet. With the filter of the signal, an update, an insert into `MsgHatchChannelState`, and a signal document of the own sender give no event. The first event came 140 ms after the open. | A probe on dev-mongo, and the tests of commits 2 and 3 |
| A `dropDatabase` while the watch is open ends the change stream: `MoveNextAsync` returns false after one batch, with no exception. `MoveNextAsync` with a cancelled token throws `TaskCanceledException`. So the test of a broken watch drops its database. | A probe on dev-mongo, and the tests of commit 2 |
| `WithReplicaSet()` of `MongoDbBuilder` in Testcontainers.MongoDb 4.16.0 starts a replica set with one member, and a change stream works on it. The container with no such call has no replica set, so the fixture of the MongoDB integration tests now calls it. | A probe with Testcontainers |
| The contract test `NotifyAsync_NoWaitingLoop_ReturnsAtOnceWithNoError` requires a `NotifyAsync` that completes at once. So a writer in the background inserts the signal document. | `DispatchSignalTestsBase` |
| A wait on `InProcessDispatchSignal` with a cancelled token returns at once and takes no notification. So `WaitAsync` needs no extra return for a broken watch: the link to the token of the watch gives the same result. A break of that return passed each test, so commit 2 removed it. | Break B6 of commit 2 |
| The build of the solution with `--no-incremental` has no errors and no warnings. The 36 unit test projects pass 5,656 tests and skip 1 test: the path limit test of the named pipe signal on Windows. The phase changes no unit test project, so these counts are the same as after phase 38. The line coverage of the production code is 98.8 %, and it does not measure `MsgHatch.Data.MongoDb`, because no unit test project loads it. `MsgHatch.Data.MongoDb.Tests.Integration` passes 380 tests, 24 more than before: 16 tests of the signal with the 6 contract tests, and 8 tests of the setup method. `MsgHatch.Subscriptions.Data.MongoDb.Tests.Integration` passes 50 tests. Each MongoDB run used dev-mongo, a replica set with one member. | `dotnet build MsgHatch.slnx --no-incremental`, `pwsh ./coverage.ps1`, and the two MongoDB integration projects |
| The new tests did not pass before the code of their commit, or failed with a break of the code that they cover. Commit 2: the 6 new tests failed against a signal that notified only its own process, and 10 of 11 breaks failed (the filter of the inserts, the inbox in the filter, the topic of the inbox, the topic of a channel, the cancel of the waits at a break, the error of a waiting loop, the new token after an open, the one Warning of an outage, the Information, and its condition). Commit 3: the 4 new tests failed before the code, and 11 breaks failed (the filter of the own documents, the signal collection in the filter, the topic of a signal document, the topic of the insert, its time, the TTL, the error of the last insert, the local notify, the wake of the writer, the topic of the writer, and the TTL index). Commit 4: 7 of the 8 new tests failed against a setup method that did nothing, the test of a valid setup failed with a break, and 7 breaks failed (the check of the stores in both directions, the poll of the inbox and of the outbox, the name of the setup method, the database, and the check at the start). | The break runs |

Checks that the phase did not do:
- A run of the MongoDB integration tests with no connection string, which starts the replica set container of the fixture. A probe started the same container, and a change stream worked on it.
- A sharded cluster, and a change of the primary of a replica set. The driver resumes a change stream itself one time after an error that it can resume.
- The SES, Resend, Wolverine, SNS, and EF Core integration tests. The phase changes no other store and no client.
- The benchmarks. The signal is not on the path of a send.

Commits:
1. "Plan phases 39 and 40: the MongoDB and RabbitMQ dispatch signals"
2. "Add the MongoDB change stream dispatch signal"
3. "Notify the MongoDB dispatch signal through a signal collection"
4. "Add the setup method of the MongoDB dispatch signal"
5. "Describe the MongoDB dispatch signal in the design"
6. "Record the commits and the checked facts of phase 39 in the plan"
7. "Record phase 39 as done in README and AGENTS.md"

Commit 1 holds the plans of phases 39 and 40 and the decisions D303 to D305 (`b5d4694`). Commit 2 holds item 2 (`05f900c`), commit 3 item 3 (`aa08024`), commit 4 item 4 (`7a31c58`), and commit 5 item 6 (`fa88b4b`). The integration tests of item 5 are in the commits of the code that they test. Item 1 is a check, and its results are in the checked facts. The phase adds no project and no package.

The implementation changed the plan in these points:
- The signal watches the database of the stores, not the client, because the MongoDB stores keep each tenant in one database. D303 records it.
- `MongoDbDispatchSignal` is public, with a public constructor, as the stores of the package are. The tests of commits 2 and 3 build it directly.
- `NotifyAsync` returns at once, as the contract requires. A writer in the background inserts the signal document, and many notifications before one insert become one document for each topic. `NotifyAsync` returns `Errors.Unavailable` while the last insert failed, so the pipeline logs it.
- A signal document holds the id of its signal instance in `sender`, and the watch skips the own documents, so a process does not wake itself a second time.
- `UseMongoDbDispatchSignal` requires `EnablePolling` true for the inbox and the outbox (D190), because a change between the end of a watch and the next open reaches a loop only through its poll.
- The unit tests of the plan, the mapping of a change to its topic and the setup error, are in the integration project, as the tests of the options validator and of the setup method of the stores are. The package has no unit test project, and `coverage.ps1` measures only the unit test projects. The mapping tests use the real change events of the server.
- The signal logs the events 2800, a Warning one time for each outage, and 2801, an Information at the next open. The pause before the next open is a fixed 5 seconds.
- The fallback container of the integration fixture is a replica set with one member.
- `AGENTS.md` had "Phases 0 to 37 are done" after phase 38. Commit 7 writes "Phases 0 to 39 are done".

Done when: the build has no errors and no warnings, all unit tests pass, the MongoDB integration tests pass, and `pwsh ./coverage.ps1` passes.

### Phase 40: RabbitMQ dispatch signal

Goal: the dispatch loops of hosts on different machines wake through a fanout exchange of RabbitMQ, with any store (D102, D305). The package uses `RabbitMQ.Client` directly, with no Wolverine.

Starting point: the commits of phase 39.

1. Check first, before the code:
   - The version of `RabbitMQ.Client` that `WolverineFx.RabbitMQ` 6.61.0 uses, so a host with both packages keeps one client version.
   - A server-named, exclusive, auto-delete queue of the pinned client is deleted when its connection closes.
2. Add the package `MsgHatch.Dispatch.RabbitMq` (D305):
   - `RabbitMqDispatchSignal : IDispatchSignal` publishes the topic name as the body of a message with no persistence to the fanout exchange of `RabbitMqSignalOptions.ExchangeName`, default `msghatch.dispatch`. `NotifyAsync` does not wait for a reader, and gives an error when the publish fails.
   - Each process declares one exclusive, auto-delete queue with a name from the server, bound to the exchange. Its consumer gives each topic to a local `InProcessDispatchSignal`, and `WaitAsync` waits on it.
   - A lost connection makes `WaitAsync` return an error, so a loop polls, and the signal connects again after a pause.
   - `RabbitMqSignalOptions` in the section `MsgHatch:RabbitMqSignal` holds `Uri` and `ExchangeName`, with a source-generated validator. `UseRabbitMqDispatchSignal()` selects the signal.
3. Add the integration tests: two signals on the RabbitMQ of `appsettings.Local.json`, which git ignores, and the wake of a wait of the second signal after a notify of the first. With no URI, each test is skipped.
4. Describe the phase in the design: the sections 4.2, 4.7, and 4.9, and `AGENTS.md` gets the command of the integration tests.

Tests:
- Unit tests: the options and their validation, and the selection of the signal.
- The dispatch signal contract tests, with the RabbitMQ signal, skipped with no URI.
- Integration tests of item 3, and a wait that returns an error after the connection closes.
- Each new test fails first, or fails with a break of the code that it covers.

Checked facts (2026-11-22), on Windows 11 build 26300 with the .NET SDK 10.0.404:

| Fact | Source |
|---|---|
| `WolverineFx.RabbitMQ` 6.61.0 needs `RabbitMQ.Client` 7.2.2 for `net10.0` and `net9.0`. So `Directory.Packages.props` pins 7.2.2, and the Wolverine integration tests and the new package resolve the same version. The license of 7.2.2 is `Apache-2.0 OR MPL-2.0`, and Apache-2.0 is allowed (section 5.5 of the design). | The nuspec files of both packages in the NuGet cache, and `project.assets.json` of both projects |
| The broker deletes an exclusive queue when the connection that declared it closes or is lost, also at the loss of the TCP connection. Another connection gets `RESOURCE_LOCKED`. A queue with an empty name gets a name from the server, which `QueueDeclareOk.QueueName` of the client 7.2.2 gives. | The RabbitMQ documentation "Queues", section "Exclusive Queues" |
| RabbitMQ does not implement the flag `no-local` of `basic.consume`, so a consumer also gets the messages of its own connection. So the signal skips its own messages by `AppId`. | The RabbitMQ documentation "Specification" |
| The broker deletes an auto-delete exchange when its last binding is removed. It discards a message with `mandatory` false that it cannot route. | The RabbitMQ documentation "Exchanges" and "Publishers" |
| The contract test `NotifyAsync_NoWaitingLoop_ReturnsAtOnceWithNoError` requires a `NotifyAsync` that completes at once, also before the first connect. So the connection publishes in the background. | `DispatchSignalTestsBase` |
| `Assert.SkipUnless` in the constructor of a test class gives a skipped test in xUnit v3. So the contract subclass skips with no URI, and `DispatchSignalTestsBase` does not change. | The run of the integration project with no URI |
| The build of the solution with `--no-incremental` has no errors and no warnings. The 37 unit test projects pass 5,682 tests and skip 1 test: the path limit test of the named pipe signal on Windows. The new `MsgHatch.Dispatch.RabbitMq.Tests.Unit` passes 26 tests, and the other projects pass the same counts as after phase 39. The line coverage of the production code is 98.4 %, 0.4 points less than after phase 39. `MsgHatch.Dispatch.RabbitMq` has 67.3 %, because only the integration tests run the path with a broker. The 10 tests of `MsgHatch.Dispatch.RabbitMq.Tests.Integration` are skipped with no URI. Each count is of the branch after the rebase onto phase 39. | `dotnet build MsgHatch.slnx --no-incremental`, `pwsh ./coverage.ps1`, and a run of each unit test project |
| The 10 integration tests pass against `dev-rabbit`, a local container of the owner with RabbitMQ 4.3.4 of the image `rabbitmq:4.3-management`, with the URI `amqp://localhost:5672` and the default user. With these tests, the line coverage of `MsgHatch.Dispatch.RabbitMq` is 93.5 %, and with the unit tests 95.1 %. `pwsh ./coverage.ps1` measures only the unit test projects, so it shows 67.3 %. The lines with no test are the wait after the dispose, a body with an invalid channel name, and the ends of the publish loop, which ends only with an exception. 6 breaks each failed at least one integration test: the skip of the messages of the other signals (4 tests), each body as the inbox (2), the inbox as the body of each publish (2), no binding of the queue (4), a shutdown that does not end the attempt (2), and no connect after the pause (1). | A run of the integration project with the URI in its `appsettings.Local.json`, the coverage of both test projects of the package, and the break runs |
| The new tests did not pass before the code of their commit, or failed with a break of the code that they cover. Commit 1: 14 of the 24 new unit tests failed against a stub, and 13 breaks failed (the length limit, the colon, and the dot of the exchange name, each of the two schemes, the configuration section, the configuration in code, the default exchange name, the name of the setup method, the one Warning of an outage, the pause, the error of `NotifyAsync`, and the error of `WaitAsync`). The pause test first passed the break of the pause by a race, so it now waits 300 ms of real time before it counts the connects. Commit 2: the 2 new test rows failed before the code. | The break runs |

Checks that the phase did not do:
- A broker with the scheme `amqps`, where the 2 tests of a lost connection are skipped, and a cluster of brokers. The integration tests ran on one broker with `amqp`.
- The SES, Resend, Wolverine, SNS, EF Core, and MongoDB integration tests. The phase changes no store and no client, and the Wolverine tests keep their client version.
- The benchmarks. The signal is not on the path of a send.

Commits:
1. "Add the RabbitMQ dispatch signal"
2. "Require polling with the RabbitMQ dispatch signal"
3. "Describe the RabbitMQ dispatch signal in the design"
4. "Record the commits and the checked facts of phase 40 in the plan"
5. "Record phase 40 as done in README and AGENTS.md"
6. "Record the run of the RabbitMQ integration tests in the plan"

The plan of this phase is in commit 1 of phase 39 (`b5d4694`). Commit 1 holds items 2 and 3 (`5660d20`), commit 2 the poll rule (`8f46fe6`), and commit 3 item 4 (`01f6ee0`). Item 1 is a check, and its results are in the checked facts. The phase adds the projects `MsgHatch.Dispatch.RabbitMq`, `MsgHatch.Dispatch.RabbitMq.Tests.Unit`, and `MsgHatch.Dispatch.RabbitMq.Tests.Integration`, and the package `RabbitMQ.Client` 7.2.2.

The implementation changed the plan in these points:
- `NotifyAsync` returns at once, as the contract requires, and the connection publishes in the background. So `NotifyAsync` does not give the error of a publish. It gives `Errors.Unavailable` in the pause after a failed connect or a lost connection. Many notifications before one publish become one message for each topic.
- RabbitMQ does not implement `no-local`, so each message has the id of its signal instance as `AppId`, and the consumer skips its own messages. D305 records it.
- The exchange is not durable and auto-delete, and the messages are transient. The client has no automatic recovery. The signal connects again itself after a fixed pause of 5 seconds, so `WaitAsync` returns an error for each outage.
- A body other than `inbox`, or `outbox:{Channel}` with a valid channel name, wakes no loop. So a foreign message on the exchange adds no topic.
- After commit 1, the owner asked for commit 2: `UseRabbitMqDispatchSignal` requires `EnablePolling` true for the inbox and the outbox (D190), as the named pipe signal and the MongoDB signal do.
- The signal logs the events 3200, a Warning one time for each outage, and 3201, an Information at the next connect. Section 4.16 of the design gives the signal the new range 3200 to 3299.
- The unit tests of the signal use a TCP listener in the test process that closes each connection. So they test the failed connect, the pause, and the log with no broker. The integration tests of a lost connection use a TCP forwarder to the broker in the test process, and are skipped with the scheme `amqps`.
- The design also gets `RabbitMqSignalOptions` in section 4.4, the error of `NotifyAsync` in section 4.6, the event range in section 4.16, the test projects in section 5.5, and the texts of sections 6 and 7.

Done when: the build has no errors and no warnings, all unit tests pass, the RabbitMQ integration tests pass or are skipped with no URI, and `pwsh ./coverage.ps1` passes.

### Phase 41: Versions and NuGet packages

Goal: each non-test project has one shared SemVer, and each library project is ready to be a NuGet package on nuget.org. A GitHub workflow builds and packs on each push, and publishes the packages on a version tag (D307 to D309).

Starting point: the commits of phases 39 and 40. The owner asked for a SemVer for all non-test projects, a README for each library project with a version history, release notes, and code examples, and the preparation of the NuGet packages. The owner chose one shared version, the first version 0.1.0, examples that the tests compile and run, and a GitHub workflow that also publishes. The owner then split the work into this phase and phase 42, which adds the READMEs.

Checked at plan time (2026-11-22), with a pack of `MsgHatch.Email.AmazonSES` and `MsgHatch.Api.Client` into a temporary folder:
- A pack turns each `ProjectReference` into a package dependency with the version of the pack: `MsgHatch.Email.AmazonSES` 0.1.0 depends on `MsgHatch.Email` 0.1.0 or later, and `MsgHatch.Api.Client` on `MsgHatch.Api.Contracts`. The project files keep their project references.
- The analyzer reference of `MsgHatch.Api.Client` to `MsgHatch.SourceGeneration`, with `ReferenceOutputAssembly="false"`, gives no package dependency.
- The SDK adds Source Link with no package: the nuspec has `repository` with the GitHub URL and the commit.

1. Check first, before the code:
   - What the generator assembly adds to the compilation of a consumer that references only `MsgHatch.Templates`. The assembly holds the placeholder payload generator and also the HTTP client generator.
   - The four admin UI packages hold their static web assets.
   - The current major versions of `actions/checkout`, `actions/setup-dotnet`, `actions/upload-artifact`, and `actions/download-artifact`.
   - Whether nuget.org accepts trusted publishing with the OIDC token of GitHub.
   - `coverage.ps1` and `pack.ps1` run on Linux. The check uses a temporary container of the image `mcr.microsoft.com/dotnet/sdk` of the SDK version, not a dev container.
2. Set one SemVer and the package metadata (D307, D308):
   - `Directory.Build.props` sets `VersionPrefix` `0.1.0` for each project. A build with no suffix gives `0.1.0`. The workflow adds a suffix to a build with no version tag.
   - The 6 example projects get the version, but they are not packages: `IsPackable` stays `false` for each project outside `src/`.
   - Each project under `src/` gets `Description` and `PackageTags` in its project file.
   - `Directory.Build.props` sets for the projects under `src/`: `PackageProjectUrl`, `Copyright`, `IncludeSymbols` with `SymbolPackageFormat` `snupkg`, `EnablePackageValidation`, and `ContinuousIntegrationBuild` when `GITHUB_ACTIONS` is `true`.
   - `MsgHatch.SourceGeneration` sets `IsPackable` `false`, because `MsgHatch.Templates` already packs the generator into `analyzers/dotnet/cs`.
   - `AnalyzerReleases.Shipped.md` gets the rules `MSGHATCH001` to `MSGHATCH005` under the release 0.1.0. `AnalyzerReleases.Unshipped.md` keeps only its header.
3. Add `pack.ps1` (D308):
   - It packs each packable project in Release into `artifacts/packages`, with an optional version suffix.
   - It fails when a package has another version, no license expression, no description, no repository commit, no symbol package, or a dependency on `MsgHatch.SourceGeneration`.
   - It fails when the count of packages is not the count of packable projects, and when a package comes from a project outside `src/`.
   - It checks the generator in `MsgHatch.Templates`, and the static web assets of the admin UI packages.
4. Add the GitHub workflow `.github/workflows/build.yml` (D309):
   - On each push and pull request: the SDK of `global.json`, `pwsh ./coverage.ps1`, `pwsh ./pack.ps1` with the suffix `ci.<run number>`, and the packages as a build artifact.
   - On a tag `v<version>`: the same steps with no suffix, and a check that the tag is `v` and `VersionPrefix`. Then `dotnet nuget push` sends the packages and the symbol packages to nuget.org with the secret `NUGET_API_KEY`, in the environment `nuget`. `--skip-duplicate` makes a second run safe.
   - The workflow runs no integration test.
5. Describe the phase in the design: a new section 5.6 for the versions and the packages, the sections 5.1 and 5.2, section 6 (the risk of a version that a phase does not raise), and section 7 (the line "The publication of NuGet packages" goes). `AGENTS.md` gets `pwsh ./pack.ps1` and the workflow in the section "Commands".

Tests:
- `pack.ps1` passes. It fails with each of these breaks: one description removed, a `Version` in one project file that differs from `VersionPrefix`, and `IsPackable` `true` in one example project.
- The unit tests of the changed projects stay green.
- Each new test fails first, or fails with a break of the code that it covers.

Checked facts (2026-11-22), on Windows 11 build 26300 with the .NET SDK 10.0.404:

| Fact | Source |
|---|---|
| `MsgHatch.Templates` carries the generator assembly, so the placeholder payload generator runs in each consumer. The assembly also holds the HTTP client generator, whose `RegisterPostInitializationOutput` adds the internal attributes of the namespace `MsgHatch.Http` to each consumer compilation. They are internal, so they do not conflict with another assembly, and a consumer does not use them. | `HttpApiClientGenerator.Initialize` and `PlaceholderPayloadGenerator.Initialize` |
| `MsgHatch.AdminUI`, `MsgHatch.Templates.AdminUI`, and `MsgHatch.Templates.Liquid.AdminUI` hold the bundle of their scoped CSS in `staticwebassets/`, and `MsgHatch.Templates.AdminUI` also holds `highlightedTextArea.js`. `MsgHatch.Subscriptions.AdminUI` has no `wwwroot` folder and no scoped CSS, so its package has no static web assets. So `pack.ps1` checks the assets of each project, not one rule for each admin UI package. | The file lists of the 4 packages, and the source folders |
| The latest major versions are `actions/checkout` v7, `actions/setup-dotnet` v6, `actions/upload-artifact` v7, `actions/download-artifact` v8, and `NuGet/login` v1. `setup-dotnet` with `global-json-file` takes the highest SDK that `rollForward` `latestFeature` allows. | `gh api repos/<action>/releases/latest`, and the README of `actions/setup-dotnet` |
| nuget.org accepts trusted publishing from GitHub Actions: `NuGet/login` exchanges the OIDC token of the job for a temporary API key, with the permission `id-token: write` and the nuget.org user name. Since 2026-08-17, a new nuget.org API key lives at most 30 days. So the workflow uses trusted publishing, and D309 records it. | Microsoft Learn "Trusted publishing", the .NET blog of 2026-08-03 on the API key lifetime, and the README of `NuGet/login` |
| `dotnet nuget push` with `--no-symbols` absent pushes the `.snupkg` of the same folder with each `.nupkg`. | The reference of `dotnet nuget push`, and Microsoft Learn "Creating symbol packages" |
| In a temporary container of the local image `mcr.microsoft.com/dotnet/sdk:10.0` (SDK 10.0.401), 35 of the 37 unit test projects pass. 3 tests fail: `FileSystemTemplateStoreWriterUnitTests.DeleteAsync_FileThatAReaderHoldsOpen_GivesUnavailableAndKeepsTheFile` and `SaveAsync_FileThatAReaderHoldsOpen_GivesUnavailableAndLeavesNoTemporaryFile`, which test a file lock of Windows, and `FileSystemOutboxStoreUnitTests.SetChannelDownAsync_TwoParallelCallsWithTheReasonErrors_AddOneRowWithNoError`. `coverage.ps1` stops at the first failed project. So the job `build` runs on `windows-latest`. | Two runs in the container, with the NuGet cache of the host as a read-only fallback folder |
| `pack.ps1` in the container found no repository commit, because the copy of the source had no `.git` folder. On GitHub, `actions/checkout` gives the `.git` folder. | The run of `pack.ps1` in the container |
| `pack.ps1` passes with 36 packages of version 0.1.0, and with `-VersionSuffix ci.1` with 36 packages of 0.1.0-ci.1. Each break fails: a description removed (`MsgHatch.Email has no description.`), a `Version` 0.2.0 in `MsgHatch.Broker` (its version, and the dependency of `MsgHatch.Broker.AmazonSns`), `IsPackable` `true` in `WolverineExample.Contracts` (no packable project under `src/`), the generator item removed from `MsgHatch.Templates`, and a `wwwroot` file and a scoped CSS file in `MsgHatch.Email`, which a package of `Microsoft.NET.Sdk` does not pack. A `Content Remove` of `highlightedTextArea.js` does not remove the static web asset, so it is no break. | The runs of `pack.ps1` |
| The tag check of the workflow passes with `v0.1.0`, and fails with exit code 1 with `v0.2.0`. | A local run of the step in PowerShell 7 |
| The build of the solution has no errors and no warnings. The 37 unit test projects pass 5,682 tests and skip 1 test, the same counts as after phase 40. The line coverage of the production code is 98.4 %. | `dotnet build`, `pwsh ./coverage.ps1` |

Checks that the phase did not do:
- The first run of the workflow on GitHub, which the push of the phase starts. The owner checks the run in the tab Actions of the repository.
- A publish to nuget.org. The owner creates the trusted publishing policy and the secret `NUGET_USER` first (section 5.6 of the design).

Commits:
1. "Plan phases 41 and 42: the NuGet packages and the package READMEs"
2. "Set one SemVer for all projects and the package metadata"
3. "Add the pack script that checks each package"
4. "Add the GitHub workflow that builds, packs, and publishes"
5. "Describe the versions and the packages in the design"
6. "Record the commits and the checked facts of phase 41 in the plan"
7. "Record phase 41 as done in README and AGENTS.md"

Commit 1 holds the plans of phases 41 and 42, the decisions D307 to D311, and the new rules of `AGENTS.md`.

The plan of this phase is in commit 1 (`f7d4dc0`). Commit 2 holds item 2 (`7d025a4`), commit 3 item 3 (`601f850`), commit 4 item 4 (`666f1cf`), and commit 5 item 5 (`2795da3`). Item 1 is a check, and its results are in the checked facts.

The implementation changed the plan in these points:
- The generator has the 10 rules `MSGHATCH001` to `MSGHATCH010`, not 5, and all 10 move to the shipped release 0.1.0.
- D309 uses trusted publishing, not the secret `NUGET_API_KEY`, because a nuget.org API key now lives at most 30 days. The job `publish` gets a temporary key from `NuGet/login`, with the permission `id-token: write` and the secret `NUGET_USER`, the nuget.org user name.
- The job `build` runs on `windows-latest`, because 3 unit tests fail on Linux. Its steps use PowerShell 7 and the expressions `github.run_number` and `github.ref_name`, so they run on each runner. The job `publish` runs on `ubuntu-latest`.
- The workflow runs on a push of a branch and on a tag `v*` only, so a tag `phase-N` starts no run.
- `pack.ps1` checks the static web assets of each package against the `wwwroot` folder and the scoped CSS of its project, because `MsgHatch.Subscriptions.AdminUI` has none. It also checks the tags, and the version of each dependency on a MsgHatch package.
- `MsgHatch.SourceGeneration` also gets a description and tags, because each project under `src/` has them. The copyright year is 2025, the year of the first commit.


Done when: the build has no errors and no warnings, all unit tests pass, `pwsh ./coverage.ps1` passes, and `pwsh ./pack.ps1` passes with 36 packages.

### Phase 42: Package READMEs

Goal: each library project has its own `README.md`, with the DI setup, the options, examples that the tests compile and run, and a version history with release notes. Each package carries its README (D310, D311).

Starting point: the commits of phase 41. Phase 42 changes only the READMEs, the tests, and the package content, so the version stays 0.1.0 (the rule of `AGENTS.md`). The first publish comes after this phase.

1. Check first, before the code:
   - How nuget.org shows a package README: a table, a fenced code block, an HTML comment, and a relative link. A relative link does not work there, so the READMEs use absolute GitHub links.
2. Add the README check of the test projects (D311):
   - The test source `tests/Shared/ReadmeCheck.cs` is linked into each unit and integration test project by `Directory.Build.props`. It reads `src/<Project>/README.md`.
   - Each C# block of a README follows a marker `<!-- snippet: name -->`. It equals the region `#region readme:name` of a test file, with the indent removed.
   - Each JSON block follows the same marker. It equals the test data file `Readme/name.json`, which a test binds.
   - A marker with no source fails. A source with no marker fails.
   - The options table of a README names each public settable property of its options class, and no other name.
3. Add a README to each library project (D310): 37 projects in 7 commits by area. Each README has these parts, in this order:
   - The name, and what the package does: the interfaces that it implements, and the packages that it needs.
   - The install command `dotnet add package <Id>`.
   - The DI setup: the `Use<Technology>` call or the setup method of the package, as a compiled example.
   - The options: the section of the configuration, a table with each option, its type, its default, and its rule, and a JSON example of `appsettings.json`. A package with no options says so.
   - Examples of the main uses, for example the registration of a message type for a channel, a store for each tenant, or a call of an API client.
   - The version history: one entry for each version that changed the package, newest first. An entry has the version, the date of the commit that sets the version, and the release notes. A breaking change starts with "Breaking:". The first entry is 0.1.0, with the features of the package.
   - `MsgHatch.SourceGeneration` gets a README that is not packed. It says which packages carry its generators.
   - The test project of each package gets `ReadmeUnitTests`. The 4 EF Core and MongoDB store projects have only integration test projects, so they get `ReadmeIntegTests`, which need no database. Each example runs as a test, and the README check runs.
4. Pack the README into each package (D310):
   - `Directory.Build.props` sets `PackageReadmeFile` `README.md` for the projects under `src/`, with the file in the package root.
   - `pack.ps1` also fails for a package with no README.
5. Describe the phase in the design: section 5.6 (the package README), and section 5.5 (the README tests). The root `README.md` links each package README.

Tests:
- The README check: a block equal to its region passes. A changed line, a marker with no region, a region with no marker, a missing option, and an unknown option each fail.
- The examples of each README run as tests: the DI setup resolves the main service of the package, and the JSON example binds and passes the options validation.
- `pack.ps1` passes, and fails when one README is removed.
- Each new test fails first, or fails with a break of the code that it covers.

Checked facts (2026-11-23), on Windows 11 build 26300 with the .NET SDK 10.0.404:

| Fact | Source |
|---|---|
| nuget.org renders a package README as CommonMark through Markdig. Its list of features has tables, links, code spans with syntax highlighting, and images from a list of allowed domains, but no HTML. An image with a relative path is not rendered. So the READMEs use absolute GitHub links and no image, and the markers are link reference definitions. | Microsoft Learn "Package readme on NuGet.org", updated 2026-07-07 |
| A pack with `PackageReadmeFile` puts `README.md` into the root of the package and the element `readme` into the nuspec, and gives no message "missing a readme" any more. A removed README stops the pack with `NU5019`, and an empty `PackageReadmeFile` in one project fails `pack.ps1` with `MsgHatch.Email has no README.` | The runs of `pack.ps1`, and the file list and nuspec of `MsgHatch.Data.Sqlite` 0.1.0 |
| The 11 tests of `ReadmeCheckUnitTests` pass. With the comparison of a snippet off, 1 test fails, and with no get-only collections in the options, 4 tests fail. | The runs of the tests of `MsgHatch.Domain.Tests.Unit` |
| The 37 README test classes pass 123 tests: 108 in unit test projects and 15 in the 4 integration test projects. A break run changed the first code line of each README, or added a C# block with no marker where the README has none, and removed the last row of the first options table: each of the 37 classes failed its snippet test, and each of the 17 classes with an options table failed its options test. | The runs of each test project, with a filter on the README test classes |
| A second `services.AddMsgHatch()` after `AddMsgHatch(o => o.DefaultLanguage = "hu")` gives the configuration value, not the value of the code. So the domain README test calls its extra `AddMsgHatch().UseStoredRegistry()` before the snippet. The cause is not checked. | The run of the domain README test |
| The build of the solution with `--no-incremental` has no errors and no warnings. The 37 unit test projects pass 5,801 tests and skip 1 test: 119 more than after phase 41, the 108 README tests and the 11 tests of the check. The line coverage of the production code is 98.4 %. | `dotnet build`, `pwsh ./coverage.ps1` |
| `pack.ps1` passes with 36 packages of version 0.1.0, each with its README. | The run of `pack.ps1` |

Checks that the phase did not do:
- The view of a README on nuget.org. The owner sees it in the preview of an upload, or after the first publish.
- The integration tests other than the README test classes. The phase changes no code of a store or a client.

Commits:
1. "Add the README check of the test projects"
2. "Add the READMEs of the core packages": `MsgHatch.Domain`, `MsgHatch.SourceGeneration`, `MsgHatch.AspNetCore`
3. "Add the READMEs of the template packages": `MsgHatch.Templates`, `MsgHatch.Templates.Liquid`, `MsgHatch.Templates.AspNetCore`
4. "Add the READMEs of the channel packages": `MsgHatch.Email`, `MsgHatch.Email.AmazonSES`, `MsgHatch.Email.Resend`, `MsgHatch.SignalR`, `MsgHatch.Broker`, `MsgHatch.Broker.Wolverine`, `MsgHatch.Broker.AmazonSns`
5. "Add the READMEs of the store and signal packages": `MsgHatch.Data.FileSystem`, `MsgHatch.Data.Sqlite`, `MsgHatch.Data.EFCore`, `MsgHatch.Data.MongoDb`, `MsgHatch.Dispatch.NamedPipes`, `MsgHatch.Dispatch.RabbitMq`
6. "Add the READMEs of the subscription packages": `MsgHatch.Subscriptions`, its 4 store packages, its 2 cache packages, and `MsgHatch.Subscriptions.AspNetCore`
7. "Add the READMEs of the API packages": the 3 contracts packages and the 3 client packages
8. "Add the READMEs of the admin UI packages": the 4 admin UI packages
9. "Pack the README into each package"
10. "Describe the package READMEs in the design"
11. "Record the commits and the checked facts of phase 42 in the plan"
12. "Record phase 42 as done in README and AGENTS.md"

The plan of this phase is in commit 1 of phase 41 (`f7d4dc0`). Commit 1 holds item 2 (`7802b67`), commits 2 to 8 hold item 3 (`2e6b900` to `2b63381`), commit 9 item 4 (`cad6d96`), and commit 10 item 5 (`71ea64d`). Item 1 is a check, and its results are in the checked facts.

The implementation changed the plan in these points:
- The markers are link reference definitions, `[//]: # (snippet: name)` and `[//]: # (options: Type)`, not HTML comments. nuget.org lists no HTML in its Markdown features, so an HTML comment can show as text there, and a link reference definition renders as nothing in each CommonMark renderer.
- A non-C# block equals the file `Readme/name.<language>`, so a JSON block equals `Readme/name.json`, as the plan says, and a Razor block can equal `Readme/name.razor`. No README has a Razor block yet.
- The options table names each property that the configuration binder can fill: a property with a public setter, or a get-only collection, for example `AmazonSnsOptions.Topics`.
- `ReadmeCheck.ReadSettings` turns a JSON file into the configuration keys of `TestHost.CreateServices`, so the test projects need no JSON configuration package.
- The READMEs of `MsgHatch.Email`, `MsgHatch.Broker`, `MsgHatch.SignalR`, `MsgHatch.Domain`, and `MsgHatch.Subscriptions` describe the registration of a message type in text, and link to `ExampleSetup.cs` of the example app. A compiled registration needs an event, a payload, a loader, a router, and a JSON context in each test project.
- The JSON example of `MsgHatch.Domain` uses the sections that the core binds with no message type: `Dispatch:Outbox`, `Retry:Inbox`, and `Registry`. The sections of a channel bind only for a message type of that channel.
- The admin UI READMEs show only the setup of the pages, because their test projects do not reference the client packages. The text names the clients.
- The test of `UseSignalR` builds the services with no validation, as a host does before it starts, because the SignalR server services need the services of a host.

Before the first publish, the owner creates the trusted publishing policy on nuget.org and the secret `NUGET_USER` (section 5.6 of the design), and then pushes the tag `v0.1.0`.

Done when: the build has no errors and no warnings, all unit tests pass, `pwsh ./coverage.ps1` passes, `pwsh ./pack.ps1` passes with 36 packages that each carry a README, and each of the 37 READMEs passes its README tests.

### Phase 43: Atomic state rows of the file store, and the build on Linux

Goal: of two parallel inserts of one version of a channel state row, only the first succeeds on each OS, and the job `build` of the GitHub workflow runs on `ubuntu-latest` (D312, D313).

Starting point: the commits of phase 42 and `ebcbc47`. In a temporary Linux container, 3 unit tests fail (phase 41). The owner asked for the reasons:
- The test of two parallel downs of the file store shows a race of the product. On Unix, .NET does `File.Move` with no overwrite as `lstat` of the target and then `rename`, and `rename` replaces a file that another caller created between the two calls. So both callers get true, and the second row replaces the first. In a probe with two threads at a barrier, both moves succeeded in 1,878 of 2,000 rounds. A read-back of the file after the move does not close the race.
- The 2 tests of the template store check a file lock that only Windows has.

The owner chose the fix with `link()`, and the version 0.1.1.

1. Check first, before the code:
   - The new contract test fails on Linux with the current `MessageFiles.TryCreate`. The check uses a temporary container of the image `mcr.microsoft.com/dotnet/sdk:10.0`, not a dev container.
   - A `LibraryImport` of `link` from `libc` builds with no warning.
2. Make `MessageFiles.TryCreate` atomic on each OS (D312):
   - On Linux and macOS, it writes the temporary file, and calls `link(temporary, path)`. 0 gives true, `EEXIST` gives false, and each other error throws an `IOException`, which `FileFailures.Run` maps as before. It deletes the temporary file in each case.
   - On Windows, it keeps `File.Move` with no overwrite, which is atomic there.
   - The internal class `UnixFiles` holds the `LibraryImport`. `MsgHatch.Data.FileSystem.csproj` sets `AllowUnsafeBlocks`.
   - There is no fallback to the move on Unix. A file system with no hard links gives `Errors.Unavailable`, not a silent race.
   - `VersionPrefix` becomes `0.1.1`, and the README of `MsgHatch.Data.FileSystem` gets the entry 0.1.1.
3. Skip the 2 file lock tests of `FileSystemTemplateStoreWriterUnitTests` unless the OS is Windows, with `Assert.SkipUnless`, as the ACL test does (D313). On Linux, a save or a delete over a file that a reader holds open succeeds, and the reader keeps the old content, so the store code does not change.
4. The job `build` of `.github/workflows/build.yml` runs on `ubuntu-latest` (D313). Its steps do not change.
5. Describe the phase in the design: section 5.6 (the runner), and section 2.4 of `docs/stores.md` (the hard link, and the file system that it needs).

Tests:
- The contract test `SetChannelDownAsync_PauseAndErrorsInParallelOnAnUpChannel_KeepThePause` runs 50 rounds. Each round runs a pause and an errors down of one up channel in parallel. Then the latest row is a down with the reason Operator, and a resume makes the channel up for the next round. It runs for each of the 6 outbox stores.
- The new test fails on Linux before item 2, and passes after it. A break run with the old move makes it fail again. On Windows, it passes before and after item 2, because the move is atomic there.
- On Linux in the container, `pwsh ./coverage.ps1` passes from start to end, and `pwsh ./pack.ps1` passes with 36 packages of 0.1.1.
- On Windows, the build has no warnings, and `coverage.ps1` and `pack.ps1` pass.
- The integration tests of the EF Core and MongoDB outbox stores pass on the dev containers.

Checked facts (2026-11-23). The Linux runs used a temporary container of the local image `mcr.microsoft.com/dotnet/sdk:10.0` (SDK 10.0.401) on a clone of the commits, with the NuGet cache of the host as a read-only fallback folder. The Windows runs used Windows 11 build 26300 with the .NET SDK 10.0.404:

| Fact | Source |
|---|---|
| .NET 10 has no API for a hard link: `System.IO.File` has only `CreateSymbolicLink` and `ResolveLinkTarget`. A `LibraryImport` of `link` with `StringMarshalling.Utf8` builds with no warning when the project sets `AllowUnsafeBlocks`. | The methods of `System.IO.File` on the runtime 10.0.15, and the build |
| A read-back of the file after the move does not close the race. In a probe with two threads at a barrier, both callers got true in 1,606 of 2,000 rounds with a read-back at once. With a wait of 50 ms before the read-back, no round of 200 failed, but two writers of equal rows cannot see the difference. | A probe in the container |
| Before the fix, the new contract test failed on Linux in each of 3 runs, with 4, 5, and 4 lost pauses in 50 rounds. The test of two parallel downs failed in 2 of the 3 runs. On Windows, the new test passed. | Runs of the file store tests |
| With no barrier, a break run with the old move failed in only 2 of 3 runs. With the barrier, the break run failed in each of 3 runs, with 6, 9, and 6 lost pauses. | Break runs on Linux |
| With the fix, the 4 parallel state tests of the file store pass in each of 10 runs on Linux, and the 345 tests of `MsgHatch.Data.FileSystem.Tests.Unit` pass in each of 3 runs. | Runs on Linux |
| The new test passes for the in-memory store, the tenant store, SQLite in 8 seconds, EF Core in 4 seconds, and MongoDB in 1 second. `MsgHatch.Data.EFCore.Tests.Integration` passes 343 tests on dev-mssql, and `MsgHatch.Data.MongoDb.Tests.Integration` passes 386 tests on dev-mongo. | The runs of the 4 test projects on Windows |
| On Linux at `15fc945`, the build of the solution has no errors and no warnings. `pwsh ./coverage.ps1` passes from start to end with the report step: the 37 unit test projects pass 5,803 tests and skip 3, the 2 file lock tests and the ACL test of `FileSystemTemplateStoreWriterUnitTests`. The line coverage is 98.4 %. `pwsh ./pack.ps1` passes with 36 packages of version 0.1.1. | The run in the container |
| On Windows, the build of the solution with `--no-incremental` has no errors and no warnings. The 37 unit test projects pass 5,805 tests and skip 1, the path limit test of the named pipe signal. This is 4 more than after phase 42: the new test for 4 stores. The line coverage is 98.4 %. `pwsh ./pack.ps1` passes with 36 packages of version 0.1.1. | `dotnet build`, `pwsh ./coverage.ps1`, `pwsh ./pack.ps1` |

Checks that the phase did not do:
- A run on macOS.
- The error path of `link()` other than `EEXIST`, because no test has a file system with no hard links.
- The first run of the workflow on `ubuntu-latest`, which the push of the phase starts.

Commits:
1. "Plan phase 43: atomic state rows of the file store, and the build on Linux"
2. "Create the state rows of the file store with a hard link on Unix"
3. "Skip the file lock tests of the template store unless Windows"
4. "Run the build job on Linux"
5. "Describe the atomic state rows and the Linux build in the design"
6. "Record the commits and the checked facts of phase 43 in the plan"
7. "Record phase 43 as done in README and AGENTS.md"

Commit 1 holds the plan of this phase and the decisions D312 and D313.

The plan of this phase is in commit 1 (`6e8395b`). Commit 2 holds item 2 (`0aaac67`), commit 3 item 3 (`224c911`), commit 4 item 4 (`2e6eb21`), and commit 5 item 5 (`15fc945`). Item 1 is a check, and its results are in the checked facts.

The implementation changed the plan in these points:
- The new test starts the two calls of each round at a `Barrier`, because with no barrier the old move failed in only 2 of 3 runs. It reads the current state with `GetDownChannelsAsync`, so a round does not read the whole history.
- `TryCreate` deletes the temporary file in a `finally` block. So the move on Windows also deletes it when it fails with an error other than an existing file.
- The README of `MsgHatch.Data.FileSystem` and section 6 of the design also name the hard links as a need of the file stores on Linux and macOS.

Done when: the build has no errors and no warnings, all unit tests pass on Windows and on Linux, `pwsh ./coverage.ps1` passes on both, `pwsh ./pack.ps1` passes with 36 packages of 0.1.1, and the integration tests of the EF Core and MongoDB outbox stores pass.

### Phase 44: One bind of the core options in AddMsgHatch

Goal: a value from code of `AddMsgHatch` wins over the configuration in each order of the calls (D314).

Starting point: the commits of phase 43. Phase 42 found that a second `services.AddMsgHatch()` after `AddMsgHatch(o => o.DefaultLanguage = "hu")` gives the configuration value. The owner asked for the cause:
- Each call of `AddMsgHatch` runs `BindConfiguration("MsgHatch")` again, and the options run their configure steps in the order of registration. So the bind of the second call overwrites the value from code of the first call.
- The binder sets only the keys that the configuration has, so the effect needs the same key in the configuration.
- A probe gave `de` for the configuration value `de`, `hu` from code, and then a call with no action. A call with no action and then `hu` from code gave `hu`.

1. `AddMsgHatch` registers the core options, their binds, and their validators only on its first call, when it creates the setup, as `AddChannelOptions` does for a channel (D314). Each call applies its action from code.
2. `VersionPrefix` becomes `0.1.2`, and the README of `MsgHatch.Domain` gets the entry 0.1.2.
3. Describe the second call in the design: the row of `AddMsgHatch` in section 4.7.

Tests:
- `AddMsgHatch_PlainCallAfterACallWithACodeValue_KeepsTheCodeValue`: the configuration has `MsgHatch:DefaultLanguage` `de`, the first call sets `hu` in code, and a second call has no action. The options have `hu`. The test fails first.
- The unit tests stay green, `pwsh ./coverage.ps1` passes, and `pwsh ./pack.ps1` passes with 36 packages of 0.1.2.

Checked facts (2026-11-23), on Windows 11 build 26300 with the .NET SDK 10.0.404:

| Fact | Source |
|---|---|
| Before the fix, a second call with no action gave `de`, the configuration value, after `hu` from code. The options had 2 change token sources of `MsgHatchOptions`, one for each bind. A call with no action and then `hu` from code gave `hu`. With no `DefaultLanguage` in the configuration, both orders gave `hu`. | A probe in a scratch folder that references `MsgHatch.Domain` |
| The new test failed before the fix with Expected `"hu"` and Actual `"de"`, and passes after it. | The runs of the test |
| `MsgHatch.Domain.Tests.Unit` passes 1,705 tests, and its 14 README tests pass. | `dotnet test` |
| The build of the solution with `--no-incremental` has no errors and no warnings. The 37 unit test projects pass 5,806 tests and skip 1, the path limit test of the named pipe signal: 1 more than after phase 43. The line coverage is 98.4 %. `pwsh ./pack.ps1` passes with 36 packages of version 0.1.2. | `dotnet build`, `pwsh ./coverage.ps1`, `pwsh ./pack.ps1` |

Checks that the phase did not do:
- A run on Linux before the push. The workflow run of the push builds and tests on Linux.

Commits:
1. "Plan phase 44: one bind of the core options in AddMsgHatch"
2. "Bind the core options one time in AddMsgHatch"
3. "Describe the second call of AddMsgHatch in the design"
4. "Record the commits and the checked facts of phase 44 in the plan"
5. "Record phase 44 as done in README and AGENTS.md"

Commit 1 holds the plan of this phase and the decision D314.

The plan of this phase is in commit 1 (`d453470`). Commit 2 holds items 1 and 2 (`94ec5f9`), and commit 3 item 3 (`8ca57e9`).

The implementation changed the plan in these points:
- The README of `MsgHatch.Domain` also says in its setup text that a value from code wins when the host calls `AddMsgHatch` more than one time.
- The domain README test keeps its extra `AddMsgHatch().UseStoredRegistry()` before the snippet, which phase 42 added because of the order effect. The owner did not ask to remove it.

Done when: the build has no errors and no warnings, all unit tests pass, `pwsh ./coverage.ps1` passes, and `pwsh ./pack.ps1` passes with 36 packages of 0.1.2.

### Phase 45: Tenant-wide SignalR messages

Goal: a message can go through SignalR to all connected users of one tenant (D315).

Starting point: the commits of phase 44. The owner asked whether the SignalR package supports messages for a tenant, a company, and a user in a multi-tenant UI. It supports a user (`Clients.User("{TenantId}:{UserId}")`) and a company (the group `msghatch:{TenantId}:company:{CompanyId}`). `DeliveryTargetKind` has only `User` and `Company`, and `SignalRTransport.ClientsOf` gives `Errors.ValidationFailed` for each other kind. Only `SignalRTransport`, `DeterministicId`, and the subscription router use the kinds. The owner wants no tenant level in the subscriptions.

1. Add `DeliveryTargetKind.Tenant` to `MsgHatch.Domain`. Its target id is empty, and the tenant comes from the message. `DeterministicId` includes the new kind in its input, so a tenant target gets its own id.
2. SignalR (D315):
   - `SignalRGroups.ForTenant(TenantId?)` gives `msghatch:{TenantId}:tenant`, or `msghatch:all` with no tenant. The tenant id gets the same escaping as in `ForCompany`.
   - `SignalRTransport` sends a tenant target to that group.
   - The README of `MsgHatch.SignalR` says that the hub adds each connection to the group of its tenant, and shows `SignalRGroups.ForTenant`.
3. The subscription router does not change. A router of the host can return a tenant target.
4. The contracts: the delivery query filter and the routing verification response already carry `DeliveryTargetKind`. Their mapping tests get a row with `Tenant`.
5. The example app: its hub adds each connection to the group of its tenant.
6. `VersionPrefix` becomes `0.2.0`, because a new feature before 1.0.0 raises the minor. The READMEs of `MsgHatch.Domain` and `MsgHatch.SignalR` get the entry 0.2.0.
7. Describe the phase in the design: the SignalR section, and the table of `DeliveryTargetKind`.

Tests:
- `SignalRGroups.ForTenant` with a tenant and with no tenant, and with `%` and `:` in the tenant id.
- The transport sends a tenant target to the tenant group, and a user in the group of another tenant gets nothing.
- `DeterministicId` gives different ids for a tenant target and a user target with the same message.
- The contract mappings accept `Tenant`.
- Each new test fails first.

Checked facts (2026-11-23), on Windows 11 build 26300 with the .NET SDK 10.0.404:

| Fact | Source |
|---|---|
| Before the change, `DeterministicId` wrote the byte `c` for each kind other than `User`, so a tenant target got the id of a company target with the same id. The new test failed with this, and passes with the byte `a`. The 2 golden tests keep their fixed values. | The runs of `DeterministicIdUnitTests` |
| Before the change, the HTTP endpoints and the outbox page refused a target with an empty id. The HTTP client sends an empty `targetId` as `targetId=`. The new tests of the client, the endpoints, and the page failed before the change, and pass after it. | The runs of the tests, `HttpApiSource.AppendQuery` |
| The planned group `msghatch:{TenantId}:tenant` of the tenant `company` is `msghatch:company:tenant`. That is also the group of the company `tenant` with no tenant. The new test of this conflict fails with the planned name, and passes with `msghatch:tenant:{TenantId}`. | A break run of `SignalRGroupsUnitTests` |
| A break of each new rule makes its test fail: a null id of a tenant target in the endpoint parser, the id check of a tenant target in the transport, and the tenant line of the hub snippet of the README. | Break runs |
| The stores need no change. SQLite, EF Core, MongoDB, and the files keep the target kind as text with no check of the values. Only EF Core limits it, to 32 characters. | `SqliteSchema`, `StoreModel.IsEnum`, `MongoDbOutboxStore`, `MsgHatchJson` |
| SignalR creates a hub in a DI scope, and the directory of the Wolverine example is a scoped service. So the hub test gives the hub the services of a scope. | The first run of `NotificationHubUnitTests` |
| The build of the solution has no errors and no warnings. The 37 unit test projects pass 5,825 tests and skip 1, the path limit test of the named pipe signal: 19 more than after phase 44. The line coverage is 98.3 %. `pwsh ./pack.ps1` passes with 36 packages of version 0.2.0. | `dotnet build`, `pwsh ./coverage.ps1`, `pwsh ./pack.ps1` |

Checks that the phase did not do:
- A run on Linux before the push. The workflow run of the push builds and tests on Linux.
- A run of the Wolverine example with a SignalR client. The hub test uses substitutes of the hub context and of the groups.

Commits:
1. "Plan phase 45: tenant-wide SignalR messages"
2. "Add the tenant delivery target"
3. "Accept a tenant target in the outbox filters"
4. "Send a tenant target to the tenant group of SignalR"
5. "Join the tenant group in the hub of the Wolverine example"
6. "Describe the tenant target in the design"
7. "Record the commits and the checked facts of phase 45 in the plan"
8. "Record phase 45 as done in README and AGENTS.md"

Commit 1 holds the plan of this phase and the decision D315.

The plan of this phase is in commit 1 (`7c34534`). Commit 2 holds item 1 and the version of item 6 (`2adc5af`), commit 3 item 4 (`3062a55`), commit 4 item 2 (`eab6b7a`), commit 5 item 5 (`50565f5`), and commit 6 item 7 (`50c2452`).

The implementation changed the plan in these points:
- The tenant group is `msghatch:tenant:{TenantId}`, not `msghatch:{TenantId}:tenant`, because the planned name of the tenant `company` is the group of the company `tenant` with no tenant. D315 names the planned group as a rejected alternative.
- The plan said that the contracts already carry a tenant target. The bodies do, but the HTTP endpoints and the outbox page refused a target with an empty id. Commit 3 makes them accept a tenant target with no id or an empty one, and refuse a tenant target with an id. So the READMEs of `MsgHatch.AspNetCore` and `MsgHatch.AdminUI` also get the entry 0.2.0.
- A test of `DeliveryQueriesTestsBase` sends a tenant target through the HTTP client, the endpoint, and the mapping of the response. The routing verification response does not change, because the subscription router never gives a tenant target.
- The SignalR transport gives `Errors.ValidationFailed` for a tenant target with an id.
- The hub of `ExampleApp` has no tenant and joins no group. The hub of `WolverineExample.Consumer` knows the tenant of each connection, so it joins the tenant group, and a new test checks its groups.
- The test of `DeterministicId` compares a tenant target with a user target and with a company target. A comparison with only a user target passes also before the change.
- The README of `MsgHatch.SignalR` shows a hub that joins the groups of its tenant and of its company, as a snippet that a test runs.

Done when: the build has no errors and no warnings, all unit tests pass, `pwsh ./coverage.ps1` passes, and `pwsh ./pack.ps1` passes with 36 packages of 0.2.0.

### Phase 46: SignalR demo dashboard for tenants, companies, and users

Goal: an example app that shows on one screen how a web page finds its tenant, its company, and its user, which SignalR groups it joins at each step, and which open session gets each published notification (D316). The phase changes no library project, so the version stays 0.2.0.

Starting point: the commits of phase 45. The SignalR transport sends to a user, to the group of a company, and to the group of a tenant. The hub of `WolverineExample.Consumer` and its `TenantUserIdProvider` show a hub that joins the groups of its tenant and its company. The owner described the flow of a page:
1. The page maps its domain to a tenant, to a company, or to both. A tenant can be a hosting region or a logical split, for example `testing`. When neither is clear, the page asks the user to choose a tenant.
2. With a tenant, the page subscribes to the notifications of the tenant. A tenant that maps one-to-one to a company also gives the company, so the page also subscribes to the notifications of the company.
3. The login identifies the company when the tenant did not. A user with accounts in more than one company of the tenant chooses one account.
4. After the login, the page subscribes to the notifications of the company and of the user.

In production, the same flow supports a subdomain for each company, a subdomain for each tenant, or a landing page with drop-downs before the login page.

1. Add the project `examples/SignalRDemo`: an ASP.NET Core app with Razor pages and plain JavaScript, with the `@microsoft/signalr` client in `wwwroot/lib`, no CDN, and no build step for the front end. It uses the in-memory stores of MsgHatch and the SignalR channel, and needs no database, no broker, and no network. It listens only on `http://localhost:5091`. It is not packable.
2. The demo data in `demo-data.json`, read through a typed options class:
   - The tenants `eu`, `us`, and `testing`.
   - Companies: at least one that maps one-to-one to its tenant, and at least two that share a tenant.
   - Users: at least one user with accounts in two companies of one tenant, and one user in another tenant.
   - The domain map: `{company}.localhost` gives a company and its tenant, `{tenant}.localhost` gives only a tenant, and `localhost` gives nothing.
3. The resolution and the hub:
   - `DomainResolver` maps a host to a tenant, a company, both, or nothing.
   - The anonymous connection of a page with a tenant joins the group of the tenant, and also the group of the company of a one-to-one tenant. The hub method `JoinTenant(tenant)` checks the tenant against the demo data.
   - The demo login with no password: `POST /demo/login` takes a user and an account, and gives a token of the app with the tenant, the company, and the user. A user with more than one account in the tenant must choose one account.
   - With a token, the connection joins the groups of its tenant and its company, and `IUserIdProvider` gives `{TenantId}:{UserId}`.
4. The dashboard page `/`:
   - A grid of session panes. "Add session" adds a pane. Each pane has a host field, for example `acme.localhost`, and runs the flow of the page: domain, tenant choice, login, and account choice. Each pane has its own `HubConnection`, and keeps its token in memory, so two panes can be two users of one tenant or of two tenants.
   - Each pane shows its tenant, company, user, connection state, its groups, and its log of received notifications, with the time, the target level, and the payload. A pane flashes when it gets a notification.
   - The publish panel: the target level (tenant, company, or user), the tenant, the company, or the user, the payload text, a Send button, and an automatic producer that sends a random notification at an interval. A notification goes through a router of the host and the real outbox, not directly through the hub.
   - The sent log shows each notification with its expected panes and the panes that got it. The dashboard computes the expected panes from the state of each pane, and marks a miss or an extra hit in red.
   - The page `/session?host=...` shows one pane alone, for a demo in real browser tabs.
5. The code panel: it shows the JavaScript of each step (connect, join a tenant, log in, and connect again with the token) and the C# of the hub, the `IUserIdProvider`, and the router. Each block comes from a region marker in a source file, so it equals the code that runs.
6. `examples/SignalRDemo/README.md`: the start command, the flow, the meaning of each pane, and the production layouts: a subdomain for each company, a subdomain for each tenant, or a landing page with drop-downs before the login page.
7. Describe the phase in the design: D316, the project in sections 4.2 and 5.1, and the root `README.md` with a link to the demo.

Tests (`tests/SignalRDemo.Tests.Unit`):
- `DomainResolver`: a company host, a tenant host, `localhost`, and an unknown host.
- The demo login: a user with one account in the tenant gets a token, a user with two accounts and no choice gets a validation error, and an account of another tenant is refused.
- The hub on a test server with SignalR clients of two tenants: a tenant notification reaches only the clients of its tenant, a company notification only its company, and a user notification only its user, also when the same user id is in two tenants.
- The computation of the expected panes for a tenant, a company, and a user target.
- Each code block of the code panel equals its source region.
- Each new test fails first.

Check for the owner: open the dashboard, add four panes (`localhost`, `eu.localhost`, a host of a one-to-one company, and a host of a shared tenant), log in two users of different companies and one user with two accounts, and send one notification at each level. Each sent notification shows no miss and no extra hit.

Checked facts (2026-11-23), on Windows 11 build 26300 with the .NET SDK 10.0.404:

| Fact | Source |
|---|---|
| The last version of `@microsoft/signalr` for ASP.NET Core 10 is 10.0.11. The latest version is 11.0.0. The npm metadata of 10.0.11 gives the license MIT and the repository `dotnet/aspnetcore`, and the package has no license file. | The npm registry |
| The file `dist/browser/signalr.min.js` of 10.0.11 has 47,668 bytes. Its SHA-256 is `l+m5fmQqcuWkcJFxR6K/efhsrYKaXGeGrbEGFNJIu5U=`, the same as the hash of jsDelivr, and the committed file has the same hash. The file has no license header. | The jsDelivr API, `openssl dgst` of the download and of `git show` |
| A break of each rule makes its new test fail: the four hosts of the resolver, the three login rules, the user name of `DemoUserIdProvider`, the company of a tenant with one company, the tenant group, the query token, the two rules of the demo data, the four rules of the expected panes, the indent of a code block, and the embedded file of a code block. The demo data test fails with no user id in two tenants. | Break runs |
| The source-generated options validator calls `IValidatableObject.Validate`, so the two rules of the demo data need no other validator. | The break runs of `DemoDataOptionsUnitTests` |
| The hub test finds an extra hit at its assert, not by a timeout: with an anonymous session of `eu` in the group of `acme`, the row of `acme` failed after 1.4 s. A miss fails after the timeout of 10 s. | Break runs of `DemoHubUnitTests` |
| The test server accepts the WebSocket of a SignalR client with the token in the query `access_token`. With no read of the query, the sessions with a token got no `Joined`, and the test failed. | A break run of `DemoTokens` |
| A run in the browser pane of the desktop app: four panes (`localhost` with the choice `eu`, `eu.localhost`, `globex.localhost`, and `acme.localhost`), the logins of `bela`, of `anna` with the account `initech` after `ValidationFailed`, of `dora`, and of `anna` with the account of `acme.localhost`, 8 notifications at the three levels, and 10 notifications of the automatic producer. Each row of the sent log showed OK. `http://acme.localhost:5091/session` passed the host filter, and the login of `cecil` there gave `Rejected`. The browser console showed no script error, only the 400 and the 403 of the two refused logins. | The browser pane, `dotnet run --project examples/SignalRDemo` |
| The owner tested the dashboard before the push of the phase. | The owner |
| The build of the solution with `--artifacts-path` in a scratch folder has no errors and no warnings. The 38 unit test projects pass 5,849 tests and skip 1, the path limit test of the named pipe signal: 24 more than after phase 45. The line coverage is 98.4 %. The coverage counts only the assemblies `MsgHatch.*`, so the demo does not change it. `pwsh ./pack.ps1` passes with 36 packages of version 0.2.0. | `dotnet build`, `pwsh ./coverage.ps1`, `pwsh ./pack.ps1`, `coverage.runsettings` |

Checks that the phase did not do:
- A run on Linux before the push. The workflow run of the push builds and tests on Linux.
- A test of the publish endpoint and of the JavaScript. The run in the browser pane covers them.

Commits:
1. "Plan phase 46: SignalR demo dashboard"
2. "Add the SignalR demo project with its demo data"
3. "Resolve the tenant, the company, and the user in the demo hub"
4. "Add the dashboard with the session panes and the publish panel"
5. "Add the code panel of the SignalR demo"
6. "Describe the SignalR demo in its README and in the design"
7. "Record the commits and the checked facts of phase 46 in the plan"
8. "Record phase 46 as done in README and AGENTS.md"

Commit 1 holds the plan of this phase and the decision D316.

The plan of this phase is in commit 1 (`6489056`). Commit 2 holds item 2 and the project of item 1 (`ac2d52e`), commit 3 item 3 (`b71f6f6`), commit 4 item 4 with the pages and the SignalR client of item 1 (`844d7fd`), commit 5 item 5 (`966a2c4`), and commit 6 items 6 and 7 (`a88e0ed`).

The implementation changed the plan in these points:
- The user name of a connection comes from `SignalRUsers.ForUser`, and the groups from `SignalRGroups.ForTenant` and `SignalRGroups.ForCompany`. So the names get the escape of `%` and `:` of D114, and the demo uses the names that the transport sends to.
- A company id is unique only inside its tenant (D114), but the host `{company}.localhost` names a company with no tenant. So the validation of the demo data refuses a host label that names more than one company, or a tenant and a company.
- The test of the expected panes needs the computation in C#. So the dashboard sends the state of each pane with the publish request, and the server gives the expected panes (`ExpectedPanes`). The automatic producer runs in the page, because only the page knows the state of the panes.
- The panes use the hosts `*.localhost`, and a real tab of `/session` comes from such a host. So `AllowedHosts` is `localhost;*.localhost`, and the app listens only on `http://localhost:5091`.
- A browser sends no header with a WebSocket. So the JWT bearer handler reads the token of the hub from the query `access_token`, as the JavaScript client sends it. The hub test sends the token in the same way.
- The app signs its tokens with a random key that it makes at each start, so it needs no setup and keeps no secret in a file. A token does not survive a restart.
- The login request also carries the tenant of the page. An account is the company of the account. A page with a company from its domain sends that company as the account.
- The tests of a user target need one user id in two tenants, so the demo data has the user `anna` in `eu` and in `us`.
- The hub tells each connection its tenant, company, user, and groups with the client method `Joined`, after the join of a token and after `JoinTenant`. The pane shows them, and the dashboard sends them as the state of the pane.
- The JavaScript client is `signalr.min.js` of `@microsoft/signalr` 10.0.11, the last version for ASP.NET Core 10, under the MIT license. The package has no license file and the file has no license header, so the README of the demo names the package, the version, the source, and the license. The repository gets no source map.
- The code panel reads its blocks from the source files that the app embeds as resources, between `#region` and `#endregion` in C# and `//#region` and `//#endregion` in JavaScript. The test compares each block with the region of the file on the disk.
- Commit 3 holds the message type with its router and payload loader, because the hub test sends each notification through the router and the outbox. Commit 4 holds the publish endpoint.
- The tests also check the demo data of the plan, the two rules of the demo data, and the message `Joined` of each kind of session, because the expected panes come from `Joined`. The login and the resolver tests call their HTTP endpoints.
- A pane can get a notification before the answer of the publish endpoint arrives. So the dashboard keeps such a hit, and adds it to the row of the notification.

Done when: the build has no errors and no warnings, all unit tests pass, `pwsh ./coverage.ps1` passes, `pwsh ./pack.ps1` passes with 36 packages of 0.2.0, and the owner check of the dashboard shows no miss and no extra hit.

### Phase 47: Package versions that float within their major

Goal: each package of `Directory.Packages.props` takes the latest stable version of its major at each restore, so the repository gets each new minor and patch with no commit (D317).

Starting point: the commits of phase 46. Each package has an exact version. For example, EF Core is 10.0.14, but 10.0.15 exists, and `Npgsql.EntityFrameworkCore.PostgreSQL` 10.0.4 needs EF Core 10.0.15. NuGet refuses a floating version in central package management (NU1011), unless `CentralPackageFloatingVersionsEnabled` is true. With the floating version `10.*`, a restore takes 10.0.15, and `dotnet pack` writes `10.0.15` as the lowest version of the dependency, not `10.0.0`.

1. `Directory.Packages.props` sets `CentralPackageFloatingVersionsEnabled` to true, and gives each package the version `{major}.*`, for example `10.*`, `4.*`, or `6.*`. A package with the major 0 floats within its minor, for example `0.15.*`, because a new minor of a version 0 can break.
2. These packages keep an exact version, with the reason in their label:
   - `Microsoft.CodeAnalysis.CSharp` and `Microsoft.CodeAnalysis.Analyzers` of the source generator, because a generator loads only on a compiler that is not older than the Roslyn that it references.
   - Each package whose label gives a reason for its version. The phase checks each reason: `RabbitMQ.Client` for WolverineFx.RabbitMQ, and `Microsoft.Data.SqlClient` for the advisory, where `6.*` gives 6.1.8 or later.
3. The build and the tests run with the new versions. A new warning or a failed test gets a fix in this phase, or its package keeps an exact version with the reason in its label.
4. `VersionPrefix` becomes `0.2.1`, because the packages get newer dependencies and no new feature. Each README of a package with a changed dependency gets the entry 0.2.1.
5. Describe the phase: D317, section 5.2 of the design, and a rule for package versions in `AGENTS.md`.

Checks before the code:
- The Roslyn version of the compiler of the SDK of `global.json`, and the version that the generator references.
- Each analyzer package, for example `Microsoft.CodeAnalysis.BannedApiAnalyzers`, loads on that compiler at the latest version of its major.

Tests:
- No new test. All unit tests pass with the new versions, and `pwsh ./coverage.ps1` and `pwsh ./pack.ps1` pass.

Check for the owner: run the integration tests of the stores with the new versions.

Checked facts (2026-11-24), on Windows 11 build 26300 with the .NET SDK 10.0.404:

| Fact | Source |
|---|---|
| `global.json` asks for SDK 10.0.100 with `latestFeature`, so this machine builds with 10.0.404 and Roslyn 5.9.0. The SDK 10.0.204 has Roslyn 5.3.0. The generator references `Microsoft.CodeAnalysis.CSharp` 5.0.0, the Roslyn of SDK 10.0.100, so each SDK of the major 10 loads it. | The file versions of `Microsoft.CodeAnalysis.CSharp.dll` of each installed SDK |
| With no `CentralPackageFloatingVersionsEnabled`, the restore fails with `NU1011` for each floating `PackageVersion`. | `dotnet restore -p:CentralPackageFloatingVersionsEnabled=false` |
| The restore gives these new versions: the `Microsoft.Extensions`, ASP.NET Core, and EF Core packages 10.0.15 (from 10.0.14), `Microsoft.Extensions.Caching.Hybrid`, `.TimeProvider.Testing`, and `.Diagnostics.Testing` 10.11.1 (from 10.11.0), `AWSSDK.SimpleEmailV2` 4.1.1, `AWSSDK.SimpleNotificationService` and `AWSSDK.SQS` 4.1.0.2, `Fluid.Core` 2.41.2, the `WolverineFx` packages 6.65.1, `MongoDB.Driver` 3.14.1, `ZiggyCreatures.FusionCache` 2.10.0, the `OpenTelemetry` packages 1.21.0, `Microsoft.IdentityModel.JsonWebTokens` 8.23.0, the `Testcontainers` packages 4.17.0, `xunit.v3` 4.0.3, `Microsoft.NET.Test.Sdk` 18.12.0, and `coverlet.collector` 10.1.1. The restore gives no warning. | `project.assets.json` of each project |
| `WolverineFx.RabbitMQ` 6.65.1, the latest of the major 6, still needs `RabbitMQ.Client` 7.2.2 for `net10.0` and `net9.0`, and `7.*` gives 7.3.0. So the reason holds, and `RabbitMQ.Client` keeps 7.2.2. | The nuspec of `WolverineFx.RabbitMQ` 6.65.1 in the NuGet cache |
| `Microsoft.EntityFrameworkCore.SqlServer` 10.0.15 still depends on `Microsoft.Data.SqlClient` 6.1.7, and `6.*` gives 6.1.8. So the test projects keep their reference of `Microsoft.Data.SqlClient`, with `6.*`. | The nuspec of `Microsoft.EntityFrameworkCore.SqlServer` 10.0.15 |
| `Microsoft.CodeAnalysis.BannedApiAnalyzers` `3.*` gives 3.3.4, the version of D32. | `project.assets.json` |
| No analyzer DLL of a resolved package references a Roslyn newer than 5.0.0, so each one loads on the compiler of SDK 10.0.100. The newest reference is 5.0.0, of `Microsoft.EntityFrameworkCore.Analyzers` 10.0.15. `xunit.analyzers` 2.3.0 references 4.11.0, and `Microsoft.CodeAnalysis.BannedApiAnalyzers` 3.3.4 references 2.9.0. | The assembly references of each analyzer DLL of the 282 resolved packages |
| Each package version that the phase changes has a license of the rule of section 5.5. The 7 packages with a license file or a license URL keep the versions of phase 46: the two packages of D179, `NSubstitute.Analyzers.CSharp` 1.0.17, `NETStandard.Library` 2.0.3, `Microsoft.NETCore.Platforms` 1.1.0, and `CommandLineParser` 2.9.1 and `Microsoft.DotNet.PlatformAbstractions` 3.1.6 of `BenchmarkDotNet` 0.15.8. | The nuspec of each of the 282 resolved packages |
| `dotnet pack` writes the resolved version as the lowest version of a dependency, for example `Microsoft.Extensions.Options` 10.0.15 for `10.*`. Each MsgHatch dependency is 0.2.1. | The nuspec of each 0.2.1 package |
| Only 15 packages get a newer dependency of their own, the 15 packages with the entry 0.2.1: `MsgHatch.Domain`, `MsgHatch.AdminUI`, the three client packages, `MsgHatch.Broker.AmazonSns`, `MsgHatch.Broker.Wolverine`, `MsgHatch.Data.EFCore`, `MsgHatch.Data.MongoDb`, `MsgHatch.Data.Sqlite`, `MsgHatch.Email.AmazonSES`, `MsgHatch.Email.Resend`, the two cache packages, and `MsgHatch.Templates.Liquid`. The other 21 packages depend only on MsgHatch packages, or keep their dependency, as `MsgHatch.Dispatch.RabbitMq` does. | A comparison of the dependencies of each nuspec of 0.2.0 and of 0.2.1 |
| The build of the solution with `--artifacts-path` in a scratch folder has no errors and no warnings. The 38 unit test projects pass 5,849 tests and skip 1, the path limit test of the named pipe signal, the same as after phase 46. The line coverage is 98.4 %. `pwsh ./pack.ps1` passes with 36 packages of version 0.2.1. | `dotnet build`, `pwsh ./coverage.ps1`, `pwsh ./pack.ps1` |
| The pack of the solution gives the warning "This project cannot be packaged because packaging has been disabled" for the 4 web examples `AdminUiExample`, `ExampleApp`, `SignalRDemo`, and `WolverineExample.Consumer`. The phase changes no project file, so the warning is not from this phase. | The log of `pwsh ./pack.ps1` |

Checks that the phase did not do:
- The integration tests of the stores and of the brokers with the new versions. They are the check for the owner.
- A run on Linux before the push. The workflow run of the push builds and tests on Linux.

Commits:
1. "Plan phases 47 to 49: floating versions and the provider packages of the EF Core stores"
2. "Float each package version within its major"
3. "Describe the floating versions in the design and AGENTS.md"
4. "Record the commits and the checked facts of phase 47 in the plan"
5. "Record phase 47 as done in README and AGENTS.md"

Commit 1 holds the plans of phases 47, 48, and 49, and the decisions D317 to D319. A second plan commit adds the schema migrations to phases 48 and 49, and the decision D320. Commit 2 holds items 1 to 4. Commit 5 also sets the range of the decisions in `AGENTS.md`, which says D315 since phase 46.

The plan of this phase is in commit 1 (`8f03d01`) and in the second plan commit (`721f09b`). Commit 2 holds items 1 to 4 (`1cfa252`), and commit 3 item 5 (`2fa29e8`). Item 3 needed no fix, because the build gave no new warning and no test failed.

The implementation changed the plan in these points:
- `RabbitMQ.Client` keeps 7.2.2 after the check of item 2, and its label names `WolverineFx.RabbitMQ` 6.65.1. `Microsoft.Data.SqlClient` gets `6.*`.
- `Microsoft.CodeAnalysis.BannedApiAnalyzers` gets `3.*` and no exact version, because the major 3 gives 3.3.4, so D32 holds.
- Item 4 gives the entry 0.2.1 only to the packages whose own dependencies change. A package with only MsgHatch dependencies gets no entry, as in phase 45.
- The entry 0.2.1 names no resolved version, because the pack of a release can resolve a newer version than the pack of this phase.
- Section 5.2 of the design said that a package version changes only in its own commit. Now a new major or a change of an exact version is a commit of its own.

Done when: the build has no errors and no warnings, all unit tests pass, `pwsh ./coverage.ps1` passes, and `pwsh ./pack.ps1` passes with 36 packages of 0.2.1.


### Phase 48: Provider-agnostic EF Core stores, with SQL Server packages

Goal: `MsgHatch.Data.EFCore` has no SQL text and no provider name, and runs on each relational EF Core provider with no change. The new packages `MsgHatch.Data.EFCore.SqlServer` and `MsgHatch.Subscriptions.Data.EFCore.SqlServer` hold the parts for SQL Server: the claim with `READPAST`, the default collation, the schema migrations, and a setup with one call (D318 to D320).

Starting point: the commits of phase 47. The stores select their SQL by the provider of the context (D120), and only SQL Server has SQL. A context of another provider fails the startup validation (D175). The host makes the schema with its own migrations. These parts are for SQL Server only:
- `SqlServerStatements`: names in brackets, an insert if absent with `WITH (UPDLOCK, HOLDLOCK)`, the claim with `TOP`, `WITH (ROWLOCK, READPAST, UPDLOCK)`, and `OUTPUT deleted.NextTryAtUtc`, and the functions `JSON_QUERY`, `JSON_VALUE`, `JSON_MODIFY`, and `OPENJSON`.
- `SqlArguments`: a time is `DbType.DateTime2`.
- `StoreModel`: the provider name, and the binary collation `Latin1_General_100_BIN2`.
- `MsgHatchDbContext`: the filter `Status = 'Pending'` of the due indexes.

The subscription store, the LINQ of the registry store, the error mapping, the execution strategy, and the schema option have no part for SQL Server only.

1. The claim of the base package with no SQL text:
   - A LINQ query reads the due candidates of a claim in the order of `NextTryAtUtc` and `Sequence` (D144).
   - One `ExecuteUpdate` claims the candidates that are still pending and due. It sets a new claim token, the old due time, the due time, and the lease end. The old due time comes first, because some databases, for example MySQL, apply the assignments from left to right.
   - The store reads the rows of its token. When another dispatcher took a candidate first, the store reads the next candidates, until it has the maximum count or no due message is left. So two parallel claims of 5 get 10 different messages, as the contract test requires.
2. The writes of the base package with no SQL text:
   - An add is an insert on the unique key. When the key exists, the store reads the stored row and treats the add as done. When an outbox batch meets a stored id, the store adds the other messages in a new transaction, because some databases, for example PostgreSQL, end a transaction after an error.
   - A channel state row is an insert on the unique key of the channel and the version. A stored version gives false, so `ChannelState.ChangeAsync` reads the latest row again.
   - The store splits a message into its columns in C#, and builds the document in C# (D176).
   - A try record and a cancel write the new text of the tries with an `ExecuteUpdate` on the condition of the `TryCount` that the store read. When another writer changed the row first, the store reads it again.
3. The model of the base package with no provider name:
   - The due indexes have no filter. `Status` is a column of each due index.
   - The new option `TextCollation` sets the collation of each id and name. With no value, the collation comes from the provider package, or else from the database.
   - Each time is a `DateTime` in the time type of the provider (D319). The value converter also sets the kind UTC on a write, because a provider can refuse a time with no kind.
   - The startup check of D175 accepts each relational provider, and refuses a provider that is not relational. It also fails when a registered provider package does not match the provider of the context.
4. The public contract of a provider package in the base package, for example `IEntityFrameworkStoreDialect`:
   - The name of the EF Core provider that it serves.
   - The default collation of the ids and the names.
   - An optional claim statement. The base package gives it the names of the tables and the columns with the quotes of the provider, from the EF Core model and `ISqlGenerationHelper`, and runs it with `FromSqlRaw`. With no claim statement, the base package uses the claim of item 1.
   - The contract does not expose the row types of the stores.
5. The package `MsgHatch.Data.EFCore.SqlServer`:
   - It references `MsgHatch.Data.EFCore` and `Microsoft.EntityFrameworkCore.SqlServer`.
   - Its dialect has the claim of D120 with `READPAST` and `OUTPUT`, and the default collation `Latin1_General_100_BIN2`.
   - It holds the migrations of `MsgHatchDbContext` for SQL Server, which the EF Core tools generate (D320).
   - `UseEntityFrameworkSqlServerStores` registers the stores with `UseSqlServer`, the dialect, and the migrations in one call.
   - It has its `README.md`, its `Description`, its `PackageTags`, and its README tests.
6. The package `MsgHatch.Subscriptions.Data.EFCore.SqlServer`:
   - It references `MsgHatch.Subscriptions.Data.EFCore` and `MsgHatch.Data.EFCore.SqlServer`, so the store packages never reference `MsgHatch.Subscriptions`.
   - It holds the migrations of `MsgHatchSubscriptionDbContext` for SQL Server, and uses the dialect of `MsgHatch.Data.EFCore.SqlServer`.
   - `UseEntityFrameworkSqlServerSubscriptionStore` registers the subscription store with `UseSqlServer`, the dialect, and the migrations in one call.
   - It has its `README.md`, its `Description`, its `PackageTags`, and its README tests.
7. The migration step of the base package (D320):
   - `MigrateMsgHatchAsync` applies the migrations of each registered MsgHatch context. No other code of MsgHatch changes the schema.
   - An optional `Action<DbContextOptionsBuilder>` gives the migration its own provider setup, for example a connection string with the rights to change the schema. With no action, the migration uses the setup of the stores. MsgHatch never logs a connection string.
   - A host can call the method at its start. In a setup where only the pipeline has the rights to change the schema, a separate console app calls the same method with the connection string of the pipeline, and the service gets only the rights to read and write rows.
   - `ScriptMsgHatchMigrationsAsync` gives an idempotent SQL script of the MsgHatch migrations, for a pipeline or a database administrator that runs only SQL.
   - The option `RequireCurrentSchema` makes the start of a host fail when a MsgHatch migration is not applied, with an error that names the context and the migration. The check reads only the history tables, so it needs no right to change the schema.
   - Each context has a history table of its own in the schema of the option, for example `__MsgHatchMigrations` and `__MsgHatchSubscriptionMigrations`, so the history of the host does not change.
   - Each migration takes the schema of the option at run time.
   - For a provider with no MsgHatch package, the host generates the migrations of the MsgHatch contexts in its own assembly with `MigrationsAssembly`, and the same method applies them.
   - The new example `examples/SchemaMigrator` is a console app for a pipeline. It reads the connection string from an environment variable, applies the MsgHatch migrations, or writes the script with an argument. Its README shows a step of a pipeline, and the setup of the service with `RequireCurrentSchema`.
8. `SqlServerStatements`, `SqlArguments`, and the provider name of `StoreModel` go away from the base package.
9. Tests:
   - The new unit test projects `tests/MsgHatch.Data.EFCore.Tests.Unit` and `tests/MsgHatch.Subscriptions.Data.EFCore.Tests.Unit` run the contract bases on the EF Core SQLite provider, with a file in a temporary folder (D71). So the coverage includes the base packages.
   - `tests/MsgHatch.Data.EFCore.Tests.Integration` and `tests/MsgHatch.Subscriptions.Data.EFCore.Tests.Integration` run the contract bases on SQL Server with no dialect, so the claim of item 1 meets the concurrency of a real server.
   - The new projects `tests/MsgHatch.Data.EFCore.SqlServer.Tests.Integration` and `tests/MsgHatch.Subscriptions.Data.EFCore.SqlServer.Tests.Integration` run the contract bases on SQL Server with the dialect, on a database that the migrations of their package created, and the README tests of their package. They use the fixture and the test data of `MsgHatch.Data.EFCore.Tests.Integration`.
10. `VersionPrefix` becomes `0.3.0`. The schema of the EF Core stores changes: a claim token, the old due time, the due indexes with no filter, and the collation of the option. Before 1.0.0, a breaking change raises the minor. The READMEs of `MsgHatch.Data.EFCore` and `MsgHatch.Subscriptions.Data.EFCore` get the entry 0.3.0, which starts with "Breaking:", and show the setup with the SQL Server packages, with `UseSqlite`, and with the migration step.
11. Describe the phase:
    - In the design: D318 to D320, the changes of D120, D175, and D178, and sections 4.2, 4.5, 4.7, 5.1, 5.6, and 7.
    - In `docs/stores.md`: the section of the EF Core stores, with the two claims, the writes, the types, the dialect contract, the migrations, and the limits.
    - The count of 38 packages in `AGENTS.md`, `README.md`, and the design.

Checks before the code:
- An `ExecuteUpdate` that sets a column from the old value of another column works on SQLite and SQL Server.
- Parallel claims on one SQLite file get no `SQLITE_BUSY` error within the timeout of the connection.
- `ISqlGenerationHelper` gives the quoted names of the schema, the tables, and the columns for the claim statement of a dialect.
- How a migration takes the schema of the option at run time, for example through a custom `IMigrationsAssembly` that gives the schema to each migration.
- Whether `MigrateAsync` of EF Core 10 locks the database, so two hosts that start at the same time do not apply one migration two times.
- A console app with `MsgHatchRoles.None` and no message type passes the startup validation of MsgHatch.

Tests:
- The contract bases of the inbox, the outbox, the registry settings, and the subscription store, with the scenario of Acme and Globex, pass on SQLite, on SQL Server with no dialect, and on SQL Server with the dialect. They include two parallel claims, 160 parallel adds, parallel cancels, parallel try records, and parallel channel states.
- A claim of the base package whose first candidates another dispatcher took claims the next due messages.
- Two tenants that differ only in case stay apart on SQL Server with the collation of the dialect, and with the collation of the option.
- The migrations create the schema of each package on an empty SQL Server database, in the schema of the option, with two history tables. A second call of `MigrateMsgHatchAsync` changes nothing.
- The model of each context has no pending change against the migrations of its package.
- A migration with its own provider setup uses its own connection string, and the stores keep theirs.
- The script of `ScriptMsgHatchMigrationsAsync` creates the same schema on an empty database, and a second run of it changes nothing.
- With `RequireCurrentSchema`, a start with a pending migration fails with the names of the context and the migration, and a start with each migration applied passes.
- `examples/SchemaMigrator` applies the migrations on an empty SQL Server database with the connection string of its environment variable, and writes the script with its argument.
- The setup: SQLite, SQL Server with no dialect, and SQL Server with the dialect pass the startup validation. A provider that is not relational fails, and a dialect for another provider fails.
- The README snippets.
- Each new test fails first. The SQLite tests fail before the change, because SQLite has no SQL statements.

Check for the owner: run the EF Core integration projects on SQL Server.

Commits:
1. "Run the EF Core stores on each relational provider"
2. "Add the dialect contract and the collation option of the EF Core stores"
3. "Add the SQL Server package of the EF Core stores with its migrations"
4. "Add the SQL Server package of the EF Core subscription store"
5. "Add the schema migrator example"
6. "Describe the provider-agnostic EF Core stores in the design and the store guide"
7. "Record the commits and the checked facts of phase 48 in the plan"
8. "Record phase 48 as done in README and AGENTS.md"

The plan of this phase is in commit 1 of phase 47. Commit 1 holds items 1, 2, and 8, the claim of D120 in place until commit 3, the SQLite tests of item 9, and the version of item 10. Commit 2 holds items 3 and 4. Commit 3 holds items 5 and 7 with their tests, except the example of item 7. Commit 4 holds item 6 with its tests. Commit 5 holds the example of item 7 with its test. Each commit of a package holds its README of item 10.

Checked facts (2026-11-24), on Windows 11 build 26300 with the .NET SDK 10.0.404, EF Core 10.0.15, and SQL Server 2025 of the local container dev-mssql:

| Fact | Source |
|---|---|
| An `ExecuteUpdate` that sets `ClaimedDueAtUtc` from the old `NextTryAtUtc` works on SQLite and on SQL Server. | The claim tests of the contract bases, and `ClaimDueAsync_DueMessage_WritesTheClaimTokenAndTheDueTimeBeforeTheClaim` |
| Parallel claims and 160 parallel adds on one SQLite file get no `SQLITE_BUSY` error with the default busy timeout of `Microsoft.Data.Sqlite`, 30 seconds. With `Default Timeout=5`, one full run of the unit project hit the timeout in the 160 parallel adds with the claim statement of a dialect, so the tests use the default. | The SQLite unit tests, two full runs |
| `ISqlGenerationHelper.DelimitIdentifier` gives `[msghatch].[MsgHatchOutbox]` and `[NextTryAtUtc]` on SQL Server, and `"MsgHatchOutbox"` with no schema on SQLite. `RelationalTypeMapping.CreateParameter` gives each parameter the type of its column, with the value converter. | The log of the executed claim statement of the SQL Server dialect, and the contract tests with the SQLite test dialect |
| SQL Server cannot use the filtered due index `WHERE Status = 'Pending'` for the parameter `@pending`. The subquery then read each due row, and the test of two parallel claims failed in some full runs. The due index with `Status` as a column and no filter passed three full runs. | The integration tests of commit 1 |
| `IMigrationsAssembly` of EF Core 10 has 5 public members: `Migrations`, `ModelSnapshot`, `Assembly`, `FindMigrationId`, and `CreateMigration`. The default implementation is in a namespace `Internal`, so the base package implements the public interface. | The XML documentation of `Microsoft.EntityFrameworkCore.Relational` 10.0.15 |
| `MigrationsAssembly(Assembly)` keeps the assembly in `RelationalOptionsExtension.MigrationsAssemblyObject`, and `MigrationsAssembly` stays null. The first version of the migrations assembly read only the name, found no migration, and created no table. | The first run of the SQL Server package tests |
| A model with the schema `other` and the collation `Latin1_General_100_CS_AS` has no pending model change against the migrations of each SQL Server package, because the snapshot takes the schema and the collation of the options. | `HasPendingModelChanges_SchemaAndCollationOfTheOptions_HasNoChangeAgainstTheMigrationsOfThePackage` |
| EF Core 10 has `HistoryRepository.AcquireDatabaseLock` and `IMigrationsDatabaseLock`: `MigrateAsync` takes an exclusive lock on the database, so two hosts that start at the same time do not apply one migration two times. | The XML documentation of `Microsoft.EntityFrameworkCore.Relational` 10.0.15 |
| `GetPendingMigrations` reads only the history table, and gives each migration when the database or the history table is missing. So `RequireCurrentSchema` needs no right to change the schema. | The tests of `RequireCurrentSchema` on SQLite and on SQL Server |
| A console app with `MsgHatchRoles.None` and no message type passes the startup validation of MsgHatch. | `Build_HostWithNoRoleAndNoMessageType_PassesTheStartupValidationOfMsgHatch` |
| The global tool `dotnet-ef` 10.0.2 was installed already, so the phase downloaded no tool. With the runtime 10.0.15, it writes the warning "older than that of the runtime" and generates the migrations. It uses the `IDesignTimeDbContextFactory` of the test project, does not start the entry point of xUnit, and finds the generator through `DesignTimeServicesReference` of the startup assembly. | The verbose output of `dotnet ef migrations add` |
| The analyzers check a generated migration with no header `// <auto-generated />`, for example IDE0161 and CA1861. A file `.editorconfig` with `generated_code = true` in the folder `Migrations` stops them. | The first build of the SQLite migrations of the host |
| EF Core writes no idempotent migration script for SQLite, so the tests of `ScriptMsgHatchMigrationsAsync` run on SQL Server. The script of SQL Server has the batch separator `GO`. | The EF Core documentation of the migration scripts, and the script tests |
| `Microsoft.EntityFrameworkCore.SqlServer` 10.0.15 brings `Microsoft.Data.SqlClient` 6.1.7 with `System.Security.Cryptography.Pkcs` 10.0.13, and the restore of the SQL Server package gives no audit warning. So the package has no direct reference of `Microsoft.Data.SqlClient`. | `project.assets.json`, `dotnet restore --force` |
| `RegularExpressionAttribute` accepts an empty text, so `TextCollation` also has `MinLength(1)`. | `Validate_TextCollation_FailsWhenItHasACharacterOutsideTheNameOfACollation` |
| `GetCollation` of a property needs the design-time model of `IDesignTimeModel`. The read-optimized model of `DbContext.Model` throws. | The first run of `Model_TextCollation_IsTheCollationOfEachTextColumn` |
| EF Core writes a time on SQLite as the text `yyyy-MM-dd HH:mm:ss.FFFFFFF`. | The raw reads of the SQLite unit tests |
| The build of the solution with `--artifacts-path` in a scratch folder has no errors and no warnings. The 40 unit test projects pass 6,500 tests and skip 1, the path limit test of the named pipe signal. The line coverage is 98.3 %, and 98 % for `MsgHatch.Data.EFCore`. Its open lines are the script, which needs SQL Server, and the unreadable history of `RequireCurrentSchema`. | `dotnet build`, `pwsh ./coverage.ps1` |
| `pwsh ./pack.ps1` passes with 38 packages of version 0.3.0. The two new packages depend on their MsgHatch packages of 0.3.0, and `MsgHatch.Data.EFCore.SqlServer` on `Microsoft.EntityFrameworkCore.SqlServer` 10.0.15. The pack warning "packaging has been disabled" names only the 4 web examples, as in phase 47. | `pwsh ./pack.ps1` |
| The EF Core integration projects pass on dev-mssql: `MsgHatch.Data.EFCore.Tests.Integration` 332 tests with no dialect and the binary collation of the option, `MsgHatch.Subscriptions.Data.EFCore.Tests.Integration` 52, `MsgHatch.Data.EFCore.SqlServer.Tests.Integration` 308 with the dialect on a database of the migrations, `MsgHatch.Subscriptions.Data.EFCore.SqlServer.Tests.Integration` 43, and `SchemaMigrator.Tests.Integration` 6. No run started a container: `docker events` show no create of a container from 10:00 to 11:50 UTC, and the three new projects read the settings of `MsgHatch.Data.EFCore.Tests.Integration`, which reach their output. | `dotnet test` of each project, `docker events`, `docker ps` |

Checks that the phase did not do:
- The owner check: the EF Core integration projects on SQL Server, on the machine of the owner. The phase ran them on dev-mssql.
- A run on Linux before the push. The workflow run of the push builds and tests on Linux, with no integration project.

Commits:
1. "Run the EF Core stores on each relational provider"
2. "Add the dialect contract and the collation option of the EF Core stores"
3. "Add the SQL Server package of the EF Core stores with its migrations"
4. "Add the SQL Server package of the EF Core subscription store"
5. "Add the schema migrator example"
6. "Describe the provider-agnostic EF Core stores in the design and the store guide"
7. "Record the commits and the checked facts of phase 48 in the plan"
8. "Record phase 48 as done in README and AGENTS.md"

Commit 1 is `dda16a0`, commit 2 `922f1ee`, commit 3 `f09a7b7`, commit 4 `0c0942a`, commit 5 `20683d6`, and commit 6 `c80ec8b`.

The implementation changed the plan in these points:
- The due indexes with no filter of item 3 are in commit 1, because the claim of D120, which stays until commit 3, has the status as a parameter. `Sequence` is the last column of each due index, so the index gives the claim order on each provider.
- Commit 1 also accepts each relational provider in the startup check, so the SQLite tests run. The provider name of `StoreModel` stays for the collation until commit 2. The claim of D120 stays as the internal `SqlServerClaim`, chosen by the provider name, until commit 3 moves it into `SqlServerStoreDialect`.
- `TextCollation` sets the collation of each text column, not only of the ids and the names, as the binary collation of D178 did.
- A provider package gives its dialect to the options of each context with `UseEntityFrameworkStoreDialect`, not through DI. So the stores and the subscription store of one host can use two providers. `SqlServerStoreDialect` is public with `Instance`.
- `ClaimStatementNames` is a public record with the quoted names of the table and the columns, and the placeholders of the parameters. The base package gives each parameter the type of its column.
- The migrations derive from the public base classes `EntityFrameworkStoreMigration` and `EntityFrameworkStoreModelSnapshot`. The internal `StoreMigrationsAssembly` replaces `IMigrationsAssembly`, and gives them the schema and the collation of the options. The generator `StoreMigrationsCodeGenerator` of `tests/MsgHatch.Data.EFCore.Tests.Integration` writes `Schema` and `TextCollation` into the generated code, and makes the classes internal.
- `MigrateMsgHatchAsync` and `ScriptMsgHatchMigrationsAsync` are extension methods of `IServiceProvider` in `MsgHatch.Data.EFCore.DependencyInjection`. A failed migration throws the exception of EF Core, because a migration step must stop the pipeline. `RequireCurrentSchema` is in the shared `EntityFrameworkStoreOptions`.
- `UseEntityFrameworkSqlServerStores` has the parameters `connectionString`, `configureOptions`, and `configureSqlServer`, and `UseEntityFrameworkSqlServerSubscriptionStore` has `connectionString` and `configureSqlServer`.
- An outbox batch drops a second message with the same id before the insert. The old `INSERT ... WHERE NOT EXISTS` stored the first one, and the contract test requires it.
- The README tests of the two base packages stay in their integration projects, which reference the SQL Server packages for the snippets of their setup. The snippet of the migration step runs on SQL Server, and the async snippets take a cancel token for the rule xUnit1051.
- `tests/MsgHatch.Data.EFCore.Tests.Unit` keeps the migrations of a host on SQLite in the folder `SqliteMigrations`. They test the migration step in the unit tests, and the path of a provider with no MsgHatch package.
- The three new integration projects have no appsettings files: the files of `MsgHatch.Data.EFCore.Tests.Integration` reach their output. `TestDatabase` gets a create step and `CreateEmptyAsync`, and `SqlServerSchema` reads the schema and runs a script.
- The test project of the example is `tests/SchemaMigrator.Tests.Integration`, because the example needs SQL Server. The example reads its connection string through `SchemaMigratorOptions` with a source-generated validator.
- The options tests of `EntityFrameworkStoreOptions` move to `MsgHatch.Data.EFCore.Tests.Unit`. The tests use the new package versions `Microsoft.EntityFrameworkCore.InMemory` and `Microsoft.EntityFrameworkCore.Design` `10.*`.
- The test "two tenants that differ only in case stay apart" runs with the collation of the dialect in the contract tests of the SQL Server package, with the binary collation of the option in the base integration project, and with the collation `Latin1_General_100_CS_AS` of the option on a migrated database.

Done when: the build has no errors and no warnings, all unit tests pass, `pwsh ./coverage.ps1` passes, `pwsh ./pack.ps1` passes with 38 packages of 0.3.0, and the EF Core integration projects pass on SQL Server.

### Phase 49: PostgreSQL packages of the EF Core stores

Goal: the new packages `MsgHatch.Data.EFCore.PostgreSql` and `MsgHatch.Subscriptions.Data.EFCore.PostgreSql` run the EF Core stores on PostgreSQL with a claim with `SKIP LOCKED`, the default collation `C`, the schema migrations, and a setup with one call. The base packages do not change (D318 to D320).

Starting point: the commits of phase 48. The base packages run on each relational provider, and the SQL Server packages show a dialect and a migration set.

1. The package `MsgHatch.Data.EFCore.PostgreSql`:
   - It references `MsgHatch.Data.EFCore` and `Npgsql.EntityFrameworkCore.PostgreSQL`.
   - Its dialect has the claim `UPDATE ... FROM` a subquery with `ORDER BY` of the due time and `"Sequence"`, `LIMIT`, and `FOR UPDATE SKIP LOCKED`. `RETURNING` gives the old due time from the subquery (D144).
   - The default collation is `C`, so an id or a name is case-sensitive and sorts in ordinal order.
   - It holds the migrations of `MsgHatchDbContext` for PostgreSQL (D320).
   - `UseEntityFrameworkPostgreSqlStores` registers the stores with `UseNpgsql`, the dialect, and the migrations in one call.
   - It has its `README.md`, its `Description`, its `PackageTags`, and its README tests.
2. The package `MsgHatch.Subscriptions.Data.EFCore.PostgreSql`:
   - It references `MsgHatch.Subscriptions.Data.EFCore` and `MsgHatch.Data.EFCore.PostgreSql`.
   - It holds the migrations of `MsgHatchSubscriptionDbContext` for PostgreSQL, and uses the dialect of `MsgHatch.Data.EFCore.PostgreSql`.
   - `UseEntityFrameworkPostgreSqlSubscriptionStore` registers the subscription store with `UseNpgsql`, the dialect, and the migrations in one call.
   - It has its `README.md`, its `Description`, its `PackageTags`, and its README tests.
3. A time is `timestamptz`, which keeps microseconds (D319).
4. Tests:
   - The new projects `tests/MsgHatch.Data.EFCore.PostgreSql.Tests.Integration` and `tests/MsgHatch.Subscriptions.Data.EFCore.PostgreSql.Tests.Integration` run the contract bases on PostgreSQL with the dialect, on a database that the migrations of their package created, and their README tests. The fixture `PostgreSqlFixture` uses `PostgreSqlIntegration:ConnectionString` of `appsettings.Local.json` (D180). With no connection string, Testcontainers starts the image `postgres:18.7`.
   - `tests/MsgHatch.Data.EFCore.Tests.Integration` and the subscription integration project also run the contract bases on PostgreSQL with no dialect, in a folder `PostgreSql`, so the base packages show a third provider with no change.
   - A database name of PostgreSQL has at most 63 bytes, and PostgreSQL cuts a longer name with no error. The prefix of the subscription project has 53 characters, so its names `subscriptions`, `setup_alone`, and `setup_schema` get names of at most 10 characters on PostgreSQL.
5. Packages: `Npgsql.EntityFrameworkCore.PostgreSQL` `10.*`, and `Testcontainers.PostgreSql` `4.*` for the tests.
6. `VersionPrefix` becomes `0.4.0`, because the new packages are a new feature. The READMEs of the two base packages show the setup with the PostgreSQL packages, and get the entry 0.4.0.
7. `examples/SchemaMigrator` also applies the PostgreSQL migrations, and also writes their script.
8. Describe the phase: the design (sections 4.2, 4.5, 5.1, and 5.6), the EF Core section of `docs/stores.md`, `AGENTS.md` with the commands and the settings of the PostgreSQL tests, and the count of 40 packages.

Checks before the code:
- Npgsql cuts a time down to the microsecond, and does not round it up. A stored due time that is later than the given time delays its claim.
- `FromSqlRaw` of an `UPDATE ... RETURNING` gives the rows with no composition.
- The image `postgres:19.0` also exists. The phase checks whether Npgsql 10 supports PostgreSQL 19, and uses 18.7 when it does not.

Tests:
- The contract bases pass on PostgreSQL with the dialect and with no dialect.
- Two tenants that differ only in case stay apart with the collation `C`.
- A time with a part of a microsecond comes back cut down to the microsecond (D319).
- The migrations create the schema of each package on an empty PostgreSQL database, in the schema of the option, and a second call changes nothing. The model of each context has no pending change against its migrations.
- `examples/SchemaMigrator` applies the PostgreSQL migrations on an empty database, and writes their script.
- The setup with the two PostgreSQL packages passes the startup validation.
- The README snippets.
- Each new test fails first.

Check for the owner: run the EF Core integration projects on PostgreSQL, with a local PostgreSQL in `appsettings.Local.json` or with Docker.

Commits:
1. "Add the PostgreSQL package of the EF Core stores with its migrations"
2. "Add the PostgreSQL package of the EF Core subscription store"
3. "Test the base EF Core stores on PostgreSQL"
4. "Describe the PostgreSQL packages in the design and the store guide"
5. "Record the commits and the checked facts of phase 49 in the plan"
6. "Record phase 49 as done in README and AGENTS.md"

The plan of this phase is in commit 1 of phase 47. Commit 1 also holds item 7 with its test.

Checked facts (2026-11-24), on Windows 11 build 26300 with the .NET SDK 10.0.404, EF Core 10.0.15, Npgsql 10.0.4, SQL Server 2025 of the local container dev-mssql, and PostgreSQL 18.7 of the local container dev-postgres:

| Fact | Source |
|---|---|
| The images `postgres:18.7` and `postgres:19.0` exist, and `postgres:19.1` does not. | `docker manifest inspect`, with no pull |
| No page of Npgsql 10 names PostgreSQL 19. The compatibility page names only the policy of the supported PostgreSQL versions, and the release notes of the EF Core provider 10 name PostgreSQL 18 only. So the tests use `postgres:18.7`. | npgsql.org: the compatibility page, and the release notes of Npgsql 10.0 and of the EF Core provider 10.0 |
| Npgsql writes a `DateTime` to `timestamptz` as `(value.Ticks - PostgresTimestampOffsetTicks) / 10`, so it cuts a time down to the microsecond and never rounds it up. The claim parameter `nowUtc` is cut in the same way, so a due time with a part of a microsecond does not delay its claim. A time of `2030-01-01T00:00:00.0000019Z` comes back as `2030-01-01T00:00:00.0000010Z`. | `PgTimestamp.Encode` in the source of Npgsql, and `QueryAsync_DueTimeWithAPartOfAMicrosecond_GivesTheDueTimeCutDownToTheMicrosecond` |
| `FromSqlRaw` of the `UPDATE ... RETURNING` of the dialect runs with `AsNoTracking().ToListAsync()` and no composition, and gives the claimed rows. | The contract tests of the PostgreSQL package, and the log of the statement in `ClaimDueAsync_DueMessage_ClaimsItWithTheSkipLockedStatementOfTheDialect` |
| The restore takes `Npgsql.EntityFrameworkCore.PostgreSQL` 10.0.4 with `Npgsql` 10.0.4, and `Testcontainers.PostgreSql` 4.17.0. | `project.assets.json` |
| The EF Core tools write the PostgreSQL types `character varying(256)`, `character(36)`, `text`, `timestamp with time zone`, `boolean`, and `bigint` with the identity strategy `IdentityByDefaultColumn`. After the generator, the migrations have no literal `"C"` and no literal `"msghatch"`. | The generated migrations of both PostgreSQL packages |
| PostgreSQL allows 100 connections by default, and Npgsql keeps a pool of up to 100 connections for each connection string. The first run of the PostgreSQL package tests failed 6 of 309 tests with the error 53300, "too many clients already", in the tests of 160 parallel adds, parallel try records, parallel cancels, and the migration of the README. With a pool of at most 10 connections for each test database, each run passed. | `show max_connections` on dev-postgres, the first two runs of `MsgHatch.Data.EFCore.PostgreSql.Tests.Integration` |
| After about 8 calls of `docker manifest inspect`, Docker Hub answered "toomanyrequests" for the unauthenticated pulls of this machine. The owner then started the local container dev-postgres from `postgres:18.7`, so the phase pulled no image. | The output of `docker manifest inspect`, `docker ps` |
| The build of the solution with `--artifacts-path` in a scratch folder has no errors and no warnings. The 40 unit test projects pass 6,500 tests and skip 1, the path limit test of the named pipe signal. The line coverage is 98.3 %. | `dotnet build`, `pwsh ./coverage.ps1` |
| `pwsh ./pack.ps1` passes with 40 packages of version 0.4.0. `MsgHatch.Data.EFCore.PostgreSql` depends on `MsgHatch.Data.EFCore` 0.4.0 and on `Npgsql.EntityFrameworkCore.PostgreSQL` 10.0.4. The pack warning "packaging has been disabled" names only the 4 web examples, as in phase 48. | `pwsh ./pack.ps1`, the nuspec of the package |
| The EF Core integration projects pass on dev-mssql and on dev-postgres: `MsgHatch.Data.EFCore.Tests.Integration` 624 tests, 333 on SQL Server and 291 on PostgreSQL with no dialect, `MsgHatch.Subscriptions.Data.EFCore.Tests.Integration` 87, 53 and 34, `MsgHatch.Data.EFCore.PostgreSql.Tests.Integration` 309, `MsgHatch.Subscriptions.Data.EFCore.PostgreSql.Tests.Integration` 43, `MsgHatch.Data.EFCore.SqlServer.Tests.Integration` 308, `MsgHatch.Subscriptions.Data.EFCore.SqlServer.Tests.Integration` 43, and `SchemaMigrator.Tests.Integration` 10. No run started a container, and after the runs dev-postgres has only the databases `postgres`, `template0`, and `template1`. | `dotnet test` of each project, `docker ps` before and after each run, `pg_database` |
| Each new test failed first. A dialect with no claim statement, no collation, and another provider name failed the 2 tests of the `SKIP LOCKED` statement, the collation test, and the startup validation. The PostgreSQL packages with no migrations failed 301 of 309 and 37 of 43 tests. The base claim with no read of the next candidates failed the two parallel claim tests on PostgreSQL with no dialect. A subscription update with no revision condition failed the 2 revision tests on PostgreSQL. A migrator that ignores the provider failed the 2 PostgreSQL runs, the row of the unknown provider, and the startup test of the PostgreSQL host. | The runs of the broken code, which the phase then restored |

Checks that the phase did not do:
- The owner check: the EF Core integration projects on PostgreSQL on the machine of the owner. The phase ran them on dev-postgres.
- A run on PostgreSQL 19, and a run of the PostgreSQL tests through Testcontainers.
- A run on Linux before the push. The workflow run of the push builds and tests on Linux, with no integration project.

Commits:
1. "Add the PostgreSQL package of the EF Core stores with its migrations"
2. "Add the PostgreSQL package of the EF Core subscription store"
3. "Test the base EF Core stores on PostgreSQL"
4. "Describe the PostgreSQL packages in the design and the store guide"
5. "Record the commits and the checked facts of phase 49 in the plan"
6. "Record phase 49 as done in README and AGENTS.md"

Commit 1 is `d20ebb6`, commit 2 `bd8d21c`, commit 3 `cbaf97e`, and commit 4 `74b41e6`.

The implementation changed the plan in these points:
- The change of `examples/SchemaMigrator` (item 7) is in commit 2, not in commit 1, because the example applies the migrations of both PostgreSQL packages. The new option `Provider` of `SchemaMigratorOptions`, `SqlServer` or `PostgreSql`, comes from the environment variable `SchemaMigrator__Provider`. An unknown provider gives the usage error.
- A database name of a PostgreSQL test starts with the name of the test project in lower case, with no `.Tests.Integration`, each `.` as `_`, and `__`, not with the prefix of D180. The name of `MsgHatch.Subscriptions.Data.EFCore.PostgreSql.Tests.Integration` alone has 63 characters, so the prefix of D180 leaves no byte for the name of a database. The `__` keeps `msghatch_data_efcore__` from being the start of `msghatch_data_efcore_postgresql__`, and `PostgreSqlFixture` refuses a name of more than 63 bytes. So the subscription project keeps its names `subscriptions`, `setup_alone`, and `setup_schema`.
- `PostgreSqlFixture` gives each test database a pool of at most 10 connections (checked fact).
- The tests run on the local container dev-postgres of the owner, from `PostgreSqlIntegration:ConnectionString` of `appsettings.Local.json`, not on a container of Testcontainers.
- `tests/MsgHatch.Data.EFCore.Tests.Integration` has the PostgreSQL types of the tests in its folder `TestTypes`: `PostgreSqlIntegration`, `PostgreSqlFixture`, `PostgreSqlTestDatabase`, `PostgreSqlSchema`, and the test data of the inbox, the outbox, and the registry settings, which read the documents with `json_build_object`. `TestDatabase` stays the type of SQL Server. The `appsettings.json` files of both base projects describe the key `PostgreSqlIntegration:ConnectionString`.
- The contracts on PostgreSQL with no dialect use the collation of the database, with no option `TextCollation`. A deterministic collation of PostgreSQL is case-sensitive.
- The test of the time cut down to the microsecond reads the due time with a query. The claim needs no test of its own, because Npgsql cuts the parameter of the claim in the same way.
- The test "no pending model change" uses the collation `POSIX` of PostgreSQL in the row with the schema `other`.
- The README tests of the setup with the PostgreSQL packages in the two base integration projects use a constant connection string, because they open no connection.
- The design also changes D10, D180, section 4.7, and section 5.5.

Done when: the build has no errors and no warnings, all unit tests pass, `pwsh ./coverage.ps1` passes, `pwsh ./pack.ps1` passes with 40 packages of 0.4.0, and the EF Core integration projects pass on SQL Server and on PostgreSQL.

### Phase 50: EF Core tables in their schema with no prefix

Goal: the EF Core stores keep their tables in the schema of `EntityFrameworkStoreOptions.Schema` with no prefix `MsgHatch`, because the schema already keeps them apart from the tables of the host. SQLite and MongoDB keep the prefix, because their databases have no schemas (D321). The base package `MsgHatch.Data.EFCore` also gets feature folders (D50), and the EF Core stores classify exceptions in the same order as the transports (D141, D322). The JSON columns get the JSON type of the dialect or of an option (D323).

Starting point: the commits of phase 49. `MsgHatch.Data.EFCore` has 27 files at its root and 7 files in `DependencyInjection`, because the package grew in phase 48 with no new folders. The private static method `ErrorOf` of `StoreContexts<TContext>` gives `Errors.Unavailable` for each `DbException`, so a missing permission or a missing table is transient, and neither a provider package nor a host can change the mapping. Each JSON column is `nvarchar(max)` on SQL Server and `text` on PostgreSQL. `MsgHatchDbContext` maps `MsgHatchInbox`, `MsgHatchOutbox`, `MsgHatchChannelState`, `MsgHatchChannelEntry`, and `MsgHatchMessageTypeEntry` in the schema of the option, default `msghatch`, so a name such as `msghatch.MsgHatchOutbox` repeats the schema. `MsgHatchSubscriptionDbContext` maps `MsgHatchSubscription`. The indexes have the names of the model, for example `IX_MsgHatchInbox_Due`. The history tables are `__MsgHatchMigrations` and `__MsgHatchSubscriptionMigrations`. The 4 provider packages of phases 48 and 49 hold the `Initial` migrations with these names. No package is on nuget.org.

1. `MsgHatchDbContext` maps `Inbox`, `Outbox`, `ChannelState`, `ChannelEntry`, and `MessageTypeEntry`. `MsgHatchSubscriptionDbContext` maps `Subscription`. The names of the indexes drop the prefix, for example `IX_Inbox_Due` and `IX_Outbox_Due`.
2. The history tables are `__StoreMigrations` and `__SubscriptionMigrations`. A history table that the host set in the provider setup stays.
3. The EF Core tools make the `Initial` migrations of `MsgHatch.Data.EFCore.SqlServer`, `MsgHatch.Subscriptions.Data.EFCore.SqlServer`, `MsgHatch.Data.EFCore.PostgreSql`, and `MsgHatch.Subscriptions.Data.EFCore.PostgreSql` again, with the same steps as phases 48 and 49. The phase adds no rename migration, because no database of a consumer has the old names.
4. The SQL text and the test data of the EF Core tests, and the tests of `examples/SchemaMigrator`, use the new names.
5. The SQLite and MongoDB stores do not change.
6. `MsgHatch.Data.EFCore` gets feature folders (D50). The path of each folder is its namespace, and no folder has the name of a type:
   - The root keeps the types that a host uses: the three stores, `EntityFrameworkStoreOptions` with its validator, and `MsgHatchDbContext`. So a host still needs only the namespace `MsgHatch.Data.EFCore`.
   - `DependencyInjection` does not change.
   - `Messages`: `MessageRow`, `InboxRow`, `OutboxRow`, `MessageRows`, `MessageDocuments`, `MessageQueries`, `MessageClaims`, `PublishTries`, `RowWrites`, and `ChannelStateRow`, which only the outbox uses.
   - `Registry`: `ChannelEntryRow` and `MessageTypeEntryRow`.
   - `Model`: `StoreModel`, `StoreContexts`, and `StoreOptionsExtension`.
   - `Providers`, the API of a provider package: `IEntityFrameworkStoreDialect`, `EntityFrameworkStoreDialectExtensions`, and `ClaimStatementNames`.
   - `Migrations`: `EntityFrameworkStoreMigration`, `EntityFrameworkStoreModelSnapshot`, and `StoreMigrationsAssembly`.
   - The 5 public types of `Providers` and `Migrations` get new namespaces, which is a breaking change. The provider packages, the subscription package, the tests, and the README code blocks change their `using` directives. The other store packages have 4 to 12 files, so they stay flat.
7. Exception classifiers of the EF Core stores (D322):
   - `StoreContexts<TContext>` takes the registered `IExceptionClassifier<TContext>` services and reads the dialect of the context. `ErrorOf` becomes an instance method, but not a virtual one. The order: a cancelled token, the classifiers of the host, the dialect, and then the built-in mapping.
   - The 4 EF Core stores get the optional parameter `IEnumerable<IExceptionClassifier<TContext>>? classifiers = null`, as the transports have, and their setup methods give them the registered classifiers. A host adds one with `AddExceptionClassifier<MsgHatchDbContext, TClassifier>()`.
   - `IEntityFrameworkStoreDialect` gets the default method `ErrorType? ErrorTypeOf(DbException exception)`, which gives null.
   - The SQL Server dialect maps `SqlException.Number`: 229, 230, 262, and 18456 to `Errors.Rejected`, and 207, 208, 2628, and 8152 to `Errors.ValidationFailed`.
   - The PostgreSQL dialect maps `PostgresException.SqlState`: `42501`, `28000`, and `28P01` to `Errors.Rejected`, and `42P01`, `42703`, and `22001` to `Errors.ValidationFailed`.
   - The README of each changed package shows a classifier of the host.
8. The JSON column type (D323):
   - The new option `EntityFrameworkStoreOptions.JsonColumnType`, with a validation attribute that accepts a type name such as `json`, `jsonb`, or `nvarchar(max)`. With no value, the type comes from the dialect, or else it is the text type of the provider.
   - `IEntityFrameworkStoreDialect` gets the default property `string? JsonColumnType`, which gives null. The PostgreSQL dialect gives `json`. The SQL Server dialect gives null, so its columns stay `nvarchar(max)`.
   - `StoreModel` gives the type to each JSON column of both contexts, and the migrations take it at run time, as they take the schema and the collation.
   - The READMEs show the option in the options table, with the reason for `json` and not `jsonb` on PostgreSQL.
9. `VersionPrefix` becomes `0.5.0`, because the schema of the EF Core stores, the namespaces of 5 public types, and the dialect contract change, and before 1.0.0 a breaking change raises the minor. The READMEs of `MsgHatch.Data.EFCore`, `MsgHatch.Subscriptions.Data.EFCore`, and the 4 provider packages get the entry 0.5.0, which starts with "Breaking:".
10. Describe the phase: the EF Core text of section 4.5 of the design, the EF Core section of `docs/stores.md`, and `AGENTS.md`.

Checks before the code:
- Each error code of item 7 in the documentation of SQL Server and PostgreSQL, and the exception that EF Core gives for it, for example the provider exception inside a `DbUpdateException`.
- Npgsql writes a `string` into a `json` and a `jsonb` column, also in an `ExecuteUpdate` and in the claim statement. EF Core and `Microsoft.Data.SqlClient` read and write a `string` in a `json` column on SQL Server 2025, the version of dev-mssql.
- The migrations that the tools make again have no literal schema and no literal collation, as in phases 48 and 49.
- The generated migrations of a provider package, in for example the namespace `MsgHatch.Data.EFCore.SqlServer.Migrations`, compile with the base classes in `MsgHatch.Data.EFCore.Migrations`.
- Each place that names an old table, index, or history table, in `src`, `tests`, `examples`, and `docs`.

Tests:
- Each public type of `MsgHatch.Data.EFCore` is in the namespace `MsgHatch.Data.EFCore`, `MsgHatch.Data.EFCore.DependencyInjection`, `MsgHatch.Data.EFCore.Providers`, or `MsgHatch.Data.EFCore.Migrations`.
- On SQLite: a classifier of the host wins over the dialect and the built-in mapping, a classifier that gives null passes the exception to the next step, and a cancelled token gives `Errors.OperationCancelled` before each classifier.
- A store on a database with no migrations gives `Errors.ValidationFailed` on SQL Server and on PostgreSQL.
- The PostgreSQL dialect gives the error type of each code of item 7, from a `PostgresException` that the test builds.
- On PostgreSQL, each JSON column has the type `json`, and an insert of invalid JSON into `Content` fails. The contract bases also pass with the option `jsonb` on PostgreSQL and with the option `json` on SQL Server.
- With no dialect, on SQLite, each JSON column keeps the text type. The migrations with the option create the type of the option, with no pending model change.
- Each table of both contexts is in the schema of the option, and no name of a table, an index, or a history table starts with `MsgHatch`.
- A host with the schema `other` gets `other.Outbox` and `other.__StoreMigrations`.
- The model of each context has no pending change against the migrations of each provider package.
- The EF Core integration projects pass on dev-mssql and on dev-postgres.
- The tests of the SQLite and MongoDB stores pass with no change.
- Each new test fails first.

Check for the owner: run the EF Core integration projects on SQL Server and on PostgreSQL.

Commits:
1. "Move the types of the base EF Core package into feature folders"
2. "Keep the EF Core tables in their schema with no prefix"
3. "Add the exception classifiers of the EF Core stores"
4. "Give the JSON columns of the EF Core stores the JSON type of the dialect"
5. "Describe the changes of the EF Core stores in the design and the store guide"
6. "Record the commits and the checked facts of phase 50 in the plan"
7. "Record phase 50 as done in README and AGENTS.md"

Commit 1 only moves types, so commit 2 makes the migrations with the base classes in their new namespace.

The plan of this phase and D321 to D323 are in their own commit before commit 1.

Checked facts (2026-11-24), on Windows 11 build 26300 with the .NET SDK 10.0.404, EF Core 10.0.15, `Microsoft.Data.SqlClient` 6.1.8, Npgsql 10.0.4, SQL Server 2025 (17.0.4065.4) of the local container dev-mssql, and PostgreSQL 18.7 of the local container dev-postgres:

| Fact | Source |
|---|---|
| Before the code, 563 places in 98 files named an old table, index, or history table. The phase changes the places of the EF Core stores, their tests, `examples/SchemaMigrator`, and the documents. The SQLite and MongoDB stores, their tests, and `tests/ExampleApp.Tests.Unit`, whose example app uses the SQLite stores, keep the prefix. | `git grep` of the old names in `src`, `tests`, `examples`, and `docs` |
| The error numbers of the SQL Server dialect are the messages 207 "Invalid column name", 208 "Invalid object name", 229 and 230 "permission was denied on the object" and "on the column", 262 "permission denied in database", 2628 and 8152 "String or binary data would be truncated", and 18456 "Login failed for user". | `sys.messages` of dev-mssql, read by a temporary test that the phase did not commit |
| The states of the PostgreSQL dialect are the conditions `insufficient_privilege` 42501, `invalid_authorization_specification` 28000, `invalid_password` 28P01, `undefined_table` 42P01, `undefined_column` 42703, and `string_data_right_truncation` 22001. The constants of `PostgresErrorCodes` have these values, because the dialect test with the literal states passes. | Appendix A of the PostgreSQL documentation, and `PostgreSqlStoreDialectIntegTests` |
| A query of a missing table throws the provider exception, 208 or 42P01, with no wrap. `SaveChanges` wraps the provider exception of an insert in `DbUpdateException`: a target id of 300 characters gives 2628 or 8152 on SQL Server and 22001 on PostgreSQL inside it. Npgsql does not cut the value to the size of the column. With the dialect, each of these gives `Errors.ValidationFailed`. | The EF Core documentation of `SaveChanges`, and the integration tests of the database with no migrations and of the long target id |
| PostgreSQL refuses a collation on a `json` column: the first migration with the JSON type failed with "42804: collations are not supported by type json". So a JSON column gets no collation. | The migration test of the PostgreSQL package |
| Npgsql writes a `string` into a `json` and a `jsonb` column with an insert, an `ExecuteUpdate`, and the claim statement, and reads it back. A write of invalid JSON into a `json` column fails with 22P02. | The contract bases of the PostgreSQL packages with the dialect and with the option `jsonb`, and the test of invalid JSON |
| EF Core 10 and `Microsoft.Data.SqlClient` 6.1.8 write and read a `string` in a `json` column on SQL Server 2025, and the claim with `OUTPUT inserted.*` reads it. SQL Server keeps the order of the keys, so `$type` stays the first key. | The contract bases of the SQL Server packages with the option `json` |
| The EF Core tools 10.0.2 made the `Initial` migrations of the 4 provider packages again. With the generator, they have no literal schema, no literal collation, and no literal `"json"`, and they compile with the base classes in `MsgHatch.Data.EFCore.Migrations`. A JSON column has `type: JsonColumnType` and no collation. With no JSON type in the options or the dialect, EF Core gives the column the type of a `string` with no length of the provider. | The generated migrations, and the tests "no pending model change" with the schema `other`, a collation, and the options `json` and `jsonb` |
| The build of the solution with `--artifacts-path` in a scratch folder has no errors and no warnings. The 40 unit test projects pass 6,527 tests and skip 1, the path limit test of the named pipe signal. The line coverage is 98.3 %. | `dotnet build`, `pwsh ./coverage.ps1` |
| `pwsh ./pack.ps1` passes with 40 packages of version 0.5.0. The pack warning "packaging has been disabled" names only the 4 web examples, as in phase 49. | `pwsh ./pack.ps1` |
| The EF Core integration projects pass on dev-mssql and on dev-postgres: `MsgHatch.Data.EFCore.Tests.Integration` 625 tests, `MsgHatch.Subscriptions.Data.EFCore.Tests.Integration` 88, `MsgHatch.Data.EFCore.SqlServer.Tests.Integration` 604, `MsgHatch.Subscriptions.Data.EFCore.SqlServer.Tests.Integration` 75, `MsgHatch.Data.EFCore.PostgreSql.Tests.Integration` 613, `MsgHatch.Subscriptions.Data.EFCore.PostgreSql.Tests.Integration` 76, and `SchemaMigrator.Tests.Integration` 10. No container started, and no image was pulled. | `dotnet test` of each project, `docker ps` before and after each run |
| Each new test failed first. The namespace test failed with the two namespaces of the root. The tests of the names failed with the prefix. The classifier tests gave 503 in place of 409 and 403, and the cancel test failed when the classifiers came before the cancel. The dialect tests gave null and 503. The tests of the JSON type failed with no type in the options of a context, and the rows of the text type failed with `json` for each JSON column. The collation tests failed with the collation on the JSON columns. | The test runs before the code, and the temporary changes of the code |

Checks that the phase did not do:
- The owner check: the EF Core integration projects on SQL Server and on PostgreSQL on the machine of the owner. The phase ran them on dev-mssql and dev-postgres.
- A test of a missing permission, of a failed login, and of a missing column against a server. The dialect test of PostgreSQL builds each state, and `sys.messages` gives the SQL Server numbers.
- A run of the EF Core tests through Testcontainers, and a run on Linux before the push. The workflow run of the push builds and tests on Linux, with no integration project.

Commits:
1. "Move the types of the base EF Core package into feature folders"
2. "Keep the EF Core tables in their schema with no prefix"
3. "Add the exception classifiers of the EF Core stores"
4. "Give the JSON columns of the EF Core stores the JSON type of the dialect"
5. "Describe the changes of the EF Core stores in the design and the store guide"
6. "Record the commits and the checked facts of phase 50 in the plan"
7. "Record phase 50 as done in README and AGENTS.md"

Commit 1 is `c86cebb`, commit 2 `7972cf8`, commit 3 `2128a52`, commit 4 `e0be691`, and commit 5 `dc31331`. The plan of this phase is in `35286e0` and `942a30c`.

The implementation changed the plan in these points:
- A JSON column has no collation, because PostgreSQL refuses a collation on `json` (checked fact). The collation tests of both contexts check that the JSON columns have none. A host with migrations of its own makes them again.
- The design-time contexts of the EF Core tools set the option `JsonColumnType` to `json`, and the generator writes `JsonColumnType` in place of the literal `"json"`, because the type `nvarchar(max)` of the design time is also the type of `LastError` and `TraceParent`. At run time, the migration gets the type of the options or of the dialect, or null, and with null EF Core gives the column the text type of the provider. So the migrations need no type mapping source.
- Commit 1 also changes the `using` directives of the migrations of phase 49 and the base namespace of the generator, so commit 1 builds. Commit 2 makes the `Initial` migrations again, and commit 4 makes them a third time for the JSON type. Commit 2 also makes the SQLite migrations of the host in `tests/MsgHatch.Data.EFCore.Tests.Unit` again.
- The test of invalid JSON is an `UPDATE` of a stored row, not an insert, because an insert needs each column of the row.
- The phase adds two integration tests on each server that the plan does not list: a database with no migrations gives `Errors.ValidationFailed` for the inbox, the outbox, and the registry settings, and a target id longer than its column gives `Errors.ValidationFailed`. The second test checks the wrap in `DbUpdateException`.
- The contract classes with the JSON option use databases of their own, and the subscription classes also a scenario fixture of their own, because two scenario fixtures on one database fail. A PostgreSQL test database of the subscription project has the name `subs_jsonb`, because `subscriptions_jsonb` gives more than 63 bytes. `MigratedStores` and `MigratedSubscriptionStores` of the 4 provider projects take the options of a database.
- The READMEs of `MsgHatch.Data.EFCore`, `MsgHatch.Subscriptions.Data.EFCore`, and the 2 store provider packages show a classifier of the host. The subscription provider packages change no code in commit 3, so their READMEs have no classifier.
- The README entries of 0.5.0 start with "Breaking:" for the names, the namespaces, the error types of the dialects, the dialect contract, and the JSON type. The option and the classifiers of the subscription store are entries with no "Breaking:".

Done when: the build has no errors and no warnings, all unit tests pass, `pwsh ./coverage.ps1` passes, `pwsh ./pack.ps1` passes with 40 packages of 0.5.0, and the EF Core integration projects pass on SQL Server and on PostgreSQL.

### Phase 51: Channel packages under MsgHatch.Channels

Goal: the 7 channel packages get the role segment `Channels` in their names, as the other package families have a role segment, and `AmazonSES` becomes `AmazonSes` (D324). Section 5.6 of the design gets the step that sets the baseline of the package validation after the first publish.

Starting point: the commits of phase 50. The channel packages are `MsgHatch.Email`, `MsgHatch.Email.AmazonSES`, `MsgHatch.Email.Resend`, `MsgHatch.SignalR`, `MsgHatch.Broker`, `MsgHatch.Broker.Wolverine`, and `MsgHatch.Broker.AmazonSns`, with 12 test projects. On 2026-11-24, 274 files of the repository name one of them: 72 in `src`, 169 in `tests`, 26 in `examples`, and 7 others. `pack.ps1`, `coverage.ps1`, and the workflow name no channel project. The solution folders `/src/Channels/` and `/tests/Channels/` already hold the channel projects. `Directory.Build.props` sets `EnablePackageValidation` with no baseline. No package is on nuget.org.

1. `git mv` the 7 project folders in `src` and the 12 test project folders in `tests` to the new names, with their project files. Each test project takes the name of its production project and its level, for example `tests/MsgHatch.Channels.Email.AmazonSes.Tests.Integration`.
2. Change each namespace and each `using` directive in `src`, `tests`, and `examples`. The class names do not change.
3. `MsgHatch.slnx`, each `ProjectReference`, and the labels of the item groups in `Directory.Packages.props` use the new names.
4. The READMEs:
   - The README of each renamed package, with its README tests.
   - The READMEs of `MsgHatch.Domain`, `MsgHatch.Templates`, and `MsgHatch.Templates.Liquid` name a channel package. They get the new names with no version entry, because their code does not change.
   - The root `README.md`, `docs/signalr-client.md`, and `examples/WolverineExample.Consumer/README.md`.
5. Git ignores the `appsettings.Local.json` files of the SES, Resend, Wolverine, and SNS integration projects, so `git mv` leaves them in the old folders. The owner moves them. The phase never reads or changes them, and it does not delete the old folders.
6. Section 5.6 of the design gets a step after the first publish: set `PackageValidationBaselineVersion` in `Directory.Build.props` to the published version, because `EnablePackageValidation` with no baseline checks no breaking change against an earlier version.
7. `VersionPrefix` becomes `0.6.0`, because the package ids and the namespaces change, and before 1.0.0 a breaking change raises the minor. The README of each renamed package gets the entry 0.6.0, which starts with "Breaking:" and names the old package id.
8. Describe the phase: section 4.2 and each other mention of an old name in the design, and `AGENTS.md` with the project table and the test commands.

Checks before the code:
- Each file that names an old package, project, or namespace, in `src`, `tests`, `examples`, `docs`, and the root folder.
- `examples/ExampleApp` and `examples/WolverineExample.Consumer` have a folder `Channels` with the namespaces `ExampleApp.Channels` and `WolverineExample.Consumer.Channels`. Inside these namespaces, a name that starts with `Channels.` resolves to the namespace of the example first. Each file of these folders builds with the new `using` directives.

Tests:
- The build has no errors and no warnings.
- All unit tests and the README tests pass.
- `pwsh ./pack.ps1` passes with 40 packages of 0.6.0 with the new ids.
- No file names an old package id, project, or namespace, except the "Breaking:" entries of the version history and the done phases of this roadmap, which record the history.

Check for the owner: move the 4 `appsettings.Local.json` files to the new folders, then run the SES, Resend, Wolverine, and SNS integration projects.

Commits:
1. "Rename the channel packages to MsgHatch.Channels"
2. "Describe the channel package names in the design and AGENTS.md"
3. "Record the commits and the checked facts of phase 51 in the plan"
4. "Record phase 51 as done in README and AGENTS.md"

The plan of this phase and D324 are in their own commit before commit 1.

Checked facts (2026-11-25), on Windows 11 build 26300 with the .NET SDK 10.0.404 and Git 2.56.0:

| Fact | Source |
|---|---|
| Before the code, 274 files named an old package, project, or namespace: 72 in `src`, 169 in `tests`, 26 in `examples`, 3 in `docs`, and `AGENTS.md`, `Directory.Packages.props`, `MsgHatch.slnx`, and `README.md`. | `git grep` of the old names |
| A `git mv` of a folder also moves the files of the folder that git ignores. So item 5 of the plan is wrong: a folder move of an integration project moves its `appsettings.Local.json` too. | A test with a tracked file and an ignored file in a scratch repository |
| Only 3 `appsettings.Local.json` files exist, of the SES, Resend, and Wolverine integration projects. The SNS integration project has none. | The untracked files of the old folders, listed by name only |
| One test used the partly qualified name `SignalR.SignalRChannel`, which resolved to the old namespace `MsgHatch.SignalR` from inside the namespace `MsgHatch.Subscriptions.Tests.Unit.Resolution`. The build failed with CS0246 and CS0103 until the name became `Channels.SignalR.SignalRChannel`. The files of the folders `Channels` of `examples/ExampleApp` and `examples/WolverineExample.Consumer` build with the new `using` directives. | `dotnet build` of the solution |
| A text replacement of the old names also changes the names of earlier packages that never get the new names: `MsgHatch.Email.Razor`, `MsgHatch.Email.Liquid`, and the namespace `MsgHatch.Email.Templates` in `README.md` and in D196, D204, D205, D215, and D216 of the design. The phase keeps these names. | `git grep` of each distinct new name |
| A folder that moved as a whole keeps its old `bin` and `obj`. The build of the new project does not remove the old assemblies, for example `MsgHatch.Email.dll`, and coverlet gives each of them a line coverage of 0 %. The first coverage run gave 93.8 %. With no `bin` and `obj` in the 15 folders that moved as a whole, it gives 98.3 %. 5 other integration and performance projects also had old assemblies in `bin`. | The assemblies of `artifacts/coverage/Summary.json`, and the second run of `pwsh ./coverage.ps1` |
| The build of the solution with `--artifacts-path` in a scratch folder has no errors and no warnings. The 40 unit test projects pass 6,527 tests and skip 1, the path limit test of the named pipe signal. The line coverage is 98.3 %. | `dotnet build`, `pwsh ./coverage.ps1` |
| `pwsh ./pack.ps1` passes with 40 packages of version 0.6.0, with the 7 new channel ids. The pack warning "packaging has been disabled" names only the 4 web examples, as in phase 50. | `pwsh ./pack.ps1` |
| The SES integration project passes 4 tests, and the Wolverine integration project passes 3 tests on the local container dev-rabbit. The Resend integration project first failed 4 of 6 tests with `Resend: HTTP 401 validation_error`, as in phase 6, with the same `appsettings.Local.json` of 2026-11-02 23:44. So Resend refused the API key of that file. With the new API key of the owner, it passes 6 tests. | `dotnet test` of each project, on the word of the owner |
| No file names an old package id, project, or namespace, except the "Breaking:" entries of the 7 READMEs and the done phases of this roadmap. | `git grep` of the old names |

The phase adds no test, because it changes no behavior.

Checks that the phase did not do:
- The SNS integration project, which needs the AWS resources of the owner.
- A run on Linux before the push. The workflow run of the push builds and tests on Linux, with no integration project.

Commit 1 is `a4161f8`, and commit 2 `bc8730f`. The plan of this phase is in `5aa5df8`.

The implementation changed the plan in these points:
- The 4 integration projects moved file by file, because a folder move also moves the ignored files (checked fact). The other 15 folders moved as a whole.
- The owner: "yes, move the appsettings.Local.json files and cleanup orphaned project folders". So the phase moved the 3 files with no read, and removed the 4 old integration folders, which then held only build output.
- The owner: "run the SES, Resend and Wolverine integration tests and cleanup stale bin and obj folders". So the phase ran these 3 projects, and removed `bin` and `obj` of the 15 folders that moved as a whole and of the 5 projects with old assemblies.
- Section 5.3 of the design gets the naming rule of a channel package, because its example of the project names was `MsgHatch.Email.AmazonSES`.
- The section "Later phases" names the planned MassTransit client `MsgHatch.Channels.Broker.MassTransit`.
- The owner: "Updated Resend api key, retry running its tests". So a fifth commit records the second run of the Resend integration project.

Done when: the build has no errors and no warnings, all unit tests pass, `pwsh ./coverage.ps1` passes, and `pwsh ./pack.ps1` passes with 40 packages of 0.6.0.

### Phase 52: MySQL packages of the EF Core stores

Goal: the new packages `MsgHatch.Data.EFCore.MySql` and `MsgHatch.Subscriptions.Data.EFCore.MySql` run the EF Core stores on MySQL 8.4 with the binary collation, the schema migrations, and a setup with one call (D325). On MySQL, the tables keep the prefix `MsgHatch` (D326). On each provider, the subscription key of the EF Core store moves into a hash column (D327).

Starting point: the commits of phase 51. The base packages run on each relational provider, and the SQL Server and PostgreSQL packages show a dialect and a migration set. MySQL has no `UPDATE ... RETURNING`, so the base claim runs. The base claim already sets the old due time first, because MySQL applies the assignments of an `UPDATE` from left to right (`docs/stores.md` section 4.4). The unique index `UX_Subscription_Owner` has 7 columns with 1,344 characters, and no MySQL index key can hold them (D327).

1. The base packages (D326): `IEntityFrameworkStoreDialect` gets the default property `bool HasSchemas => true`. With false, `StoreModel` puts the prefix `MsgHatch` on each table name and each history table name of both contexts, and uses no schema. With such a dialect, the startup validation fails when `Schema` is not the default `msghatch`, because the option has no effect. The SQL Server and PostgreSQL packages do not change.
2. The subscription key (D327):
   - `MsgHatchSubscriptionDbContext` gets the column `OwnerKey`, a binary column of 32 bytes. The unique index `UX_Subscription_Owner` has only this column.
   - The store calculates `OwnerKey` in C# before each insert and each update: the SHA-256 of `TenantId`, `MessageType`, `Level`, `CompanyId`, `UserId`, `Channel`, and `Recipients`. Each value goes into the hash as its byte count and then its UTF-8 bytes.
   - The new index `IX_Subscription_Type` on `TenantId` and `MessageType` is not unique, and serves `FindForDeliveryAsync`. Its key has at most 2,048 bytes on MySQL and 768 bytes on SQL Server, so it needs no column prefixes.
   - An add of a second subscription with the same key still gives the error of the unique key.
   - The SQL Server and PostgreSQL subscription packages make their `Initial` migrations again, as in phase 50. No package is on nuget.org.
3. The package `MsgHatch.Data.EFCore.MySql`:
   - It references `MsgHatch.Data.EFCore` and `Microting.EntityFrameworkCore.MySql` (D325). Its public API has no type of the provider, for example no `ServerVersion`.
   - Its dialect gives no claim statement, so the base claim runs: a LINQ read of the due candidates and one `ExecuteUpdate` with a claim token.
   - The default collation is `utf8mb4_bin`, so an id or a name is case-sensitive and sorts in binary order. MariaDB also has this collation.
   - The JSON type of the dialect is null, so each JSON column is `longtext`. The MySQL type `json` sorts the keys and drops duplicate keys, as `jsonb` does. So a host selects it only with the option `JsonColumnType` (D323).
   - The dialect maps the error numbers 1044, 1045, 1142, and 1143 to `Errors.Rejected`, and 1054, 1146, and 1406 to `Errors.ValidationFailed` (D322).
   - Its dialect gives `HasSchemas` false. So the tables are `MsgHatchInbox`, `MsgHatchOutbox`, `MsgHatchChannelState`, `MsgHatchChannelEntry`, and `MsgHatchMessageTypeEntry`, and the history table is `__MsgHatchStoreMigrations`, in the database of the host (D326).
   - It holds the migrations of `MsgHatchDbContext` for MySQL (D320).
   - `UseEntityFrameworkMySqlStores` registers the stores with the provider, the dialect, and the migrations in one call.
   - It has its `README.md`, its `Description`, its `PackageTags`, and its README tests. The README says why the package uses Microting (D325): the MIT license, EF Core 10, and MariaDB. The Oracle provider has the GPL-2.0 with the Universal FOSS exception, which limits a closed-source host that ships its binaries. Pomelo has no EF Core 10 build.
4. The package `MsgHatch.Subscriptions.Data.EFCore.MySql`:
   - It references `MsgHatch.Subscriptions.Data.EFCore` and `MsgHatch.Data.EFCore.MySql`, and uses the dialect of `MsgHatch.Data.EFCore.MySql`.
   - It holds the migrations of `MsgHatchSubscriptionDbContext` for MySQL, with the column `OwnerKey` of item 2.
   - The subscription table is `MsgHatchSubscription`, and its history table is `__MsgHatchSubscriptionMigrations` (D326).
   - `UseEntityFrameworkMySqlSubscriptionStore` registers the subscription store in one call.
   - It has its `README.md`, its `Description`, its `PackageTags`, and its README tests. The README gives the reason for the provider, as the README of item 3 does.
5. A time is `datetime(6)`, which keeps microseconds, as on PostgreSQL (D319).
6. `docker/mysql.compose.yml`: the container dev-mysql from `mysql:8.4` on 127.0.0.1:3306, with the password from `MYSQL_ROOT_PASSWORD` in `docker/.env`. The owner adds the password to `docker/.env`. The owner pulls the image.
7. Tests:
   - The new projects `tests/MsgHatch.Data.EFCore.MySql.Tests.Integration` and `tests/MsgHatch.Subscriptions.Data.EFCore.MySql.Tests.Integration` run the contract bases on MySQL with the dialect, on a database that the migrations of their package created. They also run their README tests.
   - The fixture `MySqlFixture` uses `MySqlIntegration:ConnectionString` of `appsettings.Local.json` (D180). With no connection string, Testcontainers starts the image `mysql:8.4`.
   - The two base integration projects also run the contract bases on MySQL with no dialect, in a folder `MySql`.
   - MySQL allows at most 64 characters in a database name, and the name of the subscription project has 58. So the name of a test database follows the PostgreSQL rule of D180: `msghatch_subscriptions_data_efcore_mysql__` has 42 characters.
   - Each test database has a pool of at most 10 connections, because MySQL allows 151 connections by default.
8. Packages: `Microting.EntityFrameworkCore.MySql` `10.*`, because its 11.x line needs .NET 11, and `Testcontainers.MySql` `4.*` for the tests.
9. `VersionPrefix` becomes `0.7.0`, because the new packages are a new feature. Version entries:
   - The README of `MsgHatch.Data.EFCore` gets the entry 0.7.0 for `HasSchemas`, and shows the setup with the MySQL package.
   - The READMEs of `MsgHatch.Subscriptions.Data.EFCore`, `MsgHatch.Subscriptions.Data.EFCore.SqlServer`, and `MsgHatch.Subscriptions.Data.EFCore.PostgreSql` get the entry 0.7.0. It starts with "Breaking:", and names the column `OwnerKey` and the new `Initial` migrations.
10. `examples/SchemaMigrator` also applies the MySQL migrations, and writes their script (`SchemaMigrator__Provider` `MySql`).
11. Describe the phase: the design (sections 4.2, 4.5, 5.1, and 5.6, and D178), the EF Core section of `docs/stores.md`, `AGENTS.md` with the commands and the settings of the MySQL tests, and the count of 42 packages.

Checks before the code:
- The exception type of the Microting provider (`MySqlConnector.MySqlException`), and how the provider treats a schema.
- How the setup gets the server version with no provider type in the API of MsgHatch.
- How the provider maps a text column with `IsUnicode(false)`, and whether the collation `utf8mb4_bin` fits its character set.
- The restore takes a 10.x version of `Microting.EntityFrameworkCore.MySql` with EF Core 10.
- MySQL 8.4 has no `UPDATE ... RETURNING`, so a dialect claim statement cannot return the claimed rows.
- The provider cuts a time down to the microsecond, and does not round it up. The MySQL server rounds a time with more fractional digits than the column, unless the SQL mode has `TIME_TRUNCATE_FRACTIONAL`. A rounded-up due time delays its claim.
- The MySQL type `json` sorts the keys of an object (the reason for the JSON type in item 3).
- The key length of each index of both contexts in `utf8mb4` against 3,072 bytes. On 2026-11-24, only `UX_Subscription_Owner` is over the limit.
- The image tag `mysql:8.4` exists, with `docker manifest inspect` and no pull.

Tests:
- The contract bases pass on MySQL with the dialect and with no dialect.
- On MySQL, each table name and each history table name of both contexts starts with `MsgHatch`, and no table is in another database. On SQLite, a test dialect with `HasSchemas` false gives the same names, and a `Schema` that is not the default fails the startup validation (D326).
- A subscription with each key column at its maximum length is stored on SQL Server, PostgreSQL, and MySQL, and a second add with the same key fails (D327). Before the hash column, the insert fails on SQL Server, because the key has 2,112 bytes and SQL Server allows 1,700 (D178).
- Two keys that differ only at the border of two values give two subscriptions, for example `UserId` `ab` with `Channel` `c`, and `UserId` `a` with `Channel` `bc` (D327).
- Two tenants that differ only in case stay apart with `utf8mb4_bin`.
- A time with a part of a microsecond comes back cut down to the microsecond (D319).
- The migrations create the schema of each package on an empty MySQL database, and a second call changes nothing. The model of each context has no pending change against its migrations, on each provider.
- The dialect gives the error type of each number of item 3.
- `examples/SchemaMigrator` applies the MySQL migrations on an empty database, and writes their script.
- The setup with the two MySQL packages passes the startup validation.
- The README snippets.
- Each new test fails first.

Check for the owner: start dev-mysql, and put `MySqlIntegration:ConnectionString` into the `appsettings.Local.json` files. Then run the EF Core integration projects on SQL Server, PostgreSQL, and MySQL.

Commits:
1. "Add the MySQL compose file for the local tests"
2. "Keep the EF Core tables of a database with no schemas under the prefix MsgHatch"
3. "Keep the subscription key of the EF Core store in a hash column"
4. "Add the MySQL package of the EF Core stores with its migrations"
5. "Add the MySQL package of the EF Core subscription store"
6. "Test the base EF Core stores on MySQL"
7. "Describe the MySQL packages in the design and the store guide"
8. "Record the commits and the checked facts of phase 52 in the plan"
9. "Record phase 52 as done in README and AGENTS.md"

The plan of this phase and D325 to D327 are in their own commit before commit 1.

Checked facts (2026-11-25), on Windows 11 build 26300 with the .NET SDK 10.0.404, EF Core 10.0.15, `Microting.EntityFrameworkCore.MySql` 10.0.14, `MySqlConnector` 2.6.2, MySQL 8.4.13 of the local container dev-mysql, SQL Server 2025 of the local container dev-mssql, and PostgreSQL 18.7 of the local container dev-postgres:

| Fact | Source |
|---|---|
| The restore takes `Microting.EntityFrameworkCore.MySql` 10.0.14 with `MySqlConnector` 2.6.2, and `Testcontainers.MySql` 4.17.0. The local image `mysql:8.4` has MySQL 8.4.13. | The NuGet cache after the restore, and `docker image inspect mysql:8.4` |
| The provider throws `MySqlConnector.MySqlException`, and each constructor of it is not public. So the dialect test makes each error number through reflection, with the constructor `(MySqlErrorCode, string)`. | `MySqlStoreDialectIntegTests` |
| The default schema behavior of the provider is `Throw`, so a model with a schema fails. The setup with no dialect needs `SchemaBehavior(MySqlSchemaBehavior.Ignore)`. | A probe app with no server, and the folders `MySql` of the base projects |
| `ServerVersion.Create(8, 4, 0, ServerType.MySql)` opens no connection, and `ServerVersion.AutoDetect` opens one. So the setup uses a fixed version 8.4, and its public API has no `ServerVersion`. | The probe app |
| A text column with `IsUnicode(false)` is `varchar` in `utf8mb4` with the collation `utf8mb4_bin`, a time is `datetime(6)`, and a fixed `byte[]` of 32 bytes is `binary(32)`. | The generated migrations |
| By default, each migration and each script of the provider starts with `ALTER DATABASE CHARACTER SET utf8mb4`. `HasCharSet("utf8mb4", DelegationModes.ApplyToTables)` in a model customizer puts the character set on each table instead. A combined value of the flags fails with `ArgumentOutOfRangeException`, because the provider checks the value with `Enum.IsDefined`. | The probe app, and the script test of the MySQL package |
| The provider maps the store type `char(36)` to `Guid`, so `HasPendingModelChanges` threw a `NullReferenceException` for a fixed-length text column of 36 characters. MySqlConnector reads a `CHAR(36)` column as a `Guid`: with no dialect, 80 contract tests of the base store project failed with `InvalidCastException` until the connection got `GuidFormat=None`. The customizer of the MySQL package makes these columns `varchar(36)`. | The probe app, and the first run of the base store project |
| `HasPendingModelChanges` gives false with the JSON type null and `json`, and with the collation `utf8mb4_0900_as_cs`. | The probe app |
| The idempotent script has no `ALTER DATABASE`, and runs each migration in a procedure between `DELIMITER` lines. So the test runs it with a splitter of `DELIMITER` on one connection. | The script tests of both MySQL packages |
| A time with a part of a microsecond comes back cut down to the microsecond: `AddTicks(19)` comes back as `AddTicks(10)`. | The time test of the MySQL inbox |
| The largest real key of the old index `UX_Subscription_Owner` on SQL Server has 1,553 bytes, below 1,700, because an owner has a company id or a user id, never both. The test of each key column at its maximum length passed on the old index on SQL Server and on PostgreSQL. So the test line "Before the hash column, the insert fails on SQL Server" of this plan is wrong. | The new test on the commit before the hash column |
| The hash with no byte count fails the border test and the format test. An update with no new `OwnerKey` fails the contract test `UpdateAsync_ToTheChannelOfAnotherSubscriptionOfTheOwner_GivesConflict`. A model cache key with no `HasSchemas` fails the test of two dialects of one type. | A change of the code for each test, and then the change back |
| MySQL applies the assignments of an `UPDATE` from left to right. The retry set `Status` first, so the new try limit read the new status, and a failed message kept 8 tries in place of 11. 2 retry contract tests failed until the try limit came first. | The first run of the MySQL store project |
| MySQL refuses the channel check with a subquery of the latest version: "You can't specify target table 'm' for update in FROM clause" (error 1093). 5 channel check contract tests failed until the store read the latest version first. | A probe test of the store error |
| The provider locks the migrations with `GET_LOCK('__{database}_EFMigrationsLock')`, and MySQL refuses a lock name with more than 64 characters. A test database name of 46 characters failed, and one of 43 characters passed. So a database name has at most 45 characters, and the prefix of a test database of 42 characters left 3 characters for a name. | The first run of the MySQL store project, and the strings of the provider assembly |
| With a reset that deletes the rows, the test of two parallel `SetChannelDownAsync` calls failed in 3 of 4 runs with the deadlock 1213. 200 isolated runs with new channel names gave no error. InnoDB keeps a deleted key as a delete-marked record, and the two inserts of that key take shared gap locks. With `TRUNCATE TABLE`, 9 of 9 runs passed. A truncate of each table made a run of the MySQL store project last about 1 minute 50 seconds, and a truncate of only the tables with a row about 21 seconds. | The runs of the MySQL store project with a message of the error in the test |
| On this machine `localhost` gives `::1` and then `127.0.0.1`. A connect to `::1:3306` was refused after about 2,050 ms, and a connect to `127.0.0.1:3306` took 0 ms. dev-mysql listens only on `127.0.0.1`. | A TCP connect to each address |
| With `localhost` in place of `127.0.0.1`, the MySQL package project took 2 min 19 s in place of 22 s, and the PostgreSQL package project 1 min 52 s in place of 7 s. The SQL Server package project took 15 s in place of 14 s, and the MongoDB store project 6 s for both, because dev-mssql and dev-mongo of `C:\GIT\Transcend.LocalDev` also listen on `::1`. With `replicaSet=rs0`, the host of the MongoDB connection string changes only the first contact. Each project passed all its tests with each host, and the times with the settings of the owner were the times with `127.0.0.1`. | `dotnet test` of each project with a temporary switch of the host in the fixtures, then reverted |
| The MySQL store project passes 324 tests, the MySQL subscription project 47, the base store project 917 on SQL Server, PostgreSQL, and MySQL, the base subscription project 120, and `SchemaMigrator.Tests.Integration` 12. The SQL Server packages pass 604 and 76 tests, and the PostgreSQL packages 613 and 77. | `dotnet test` of each project |
| The build of the solution with `--artifacts-path` in a scratch folder has no errors and no warnings. The 40 unit test projects pass 6,536 tests and skip 1, the path limit test of the named pipe signal. The line coverage is 98.3 %. | `dotnet build`, `pwsh ./coverage.ps1` |
| `pwsh ./pack.ps1` passes with 42 packages of version 0.7.0. The pack warning "packaging has been disabled" names only the 4 web examples, as in phase 51. | `pwsh ./pack.ps1` |

Checks that the phase did not do:
- A run on MariaDB.
- A run of the MySQL tests through Testcontainers.
- A run on Linux before the push. The workflow run of the push builds and tests on Linux, with no integration project.

Commit 1 is `cce104f`, commit 2 `a6cbd94`, commit 3 `a9f7dac`, commit 4 `8d89900`, commit 5 `c60132c`, commit 6 `7431b33`, and commit 7 `834b112`. The plan of this phase is in `5aa5df8`.

The implementation changed the plan in these points:
- The owner: "Yes, change MySQL". So the commit `f4c0158` after commit 3 puts `127.0.0.1` in place of `localhost` in the connection string example of the compose file, because `localhost` gives `::1` first (checked fact). The `appsettings.json` examples of commits 4 and 6 also use `127.0.0.1`.
- The owner: "Yes, Adminer". So the commit `9543913` adds the container dev-adminer from `adminer:6.3.1` on `127.0.0.1:8082`, with dev-mysql as its default server, to `docker/mysql.compose.yml` of item 6.
- The owner: "Fix the localhost VS 127.0.0 issue everywhere". So the commit `4bd5b01` after commit 9 puts `127.0.0.1` in each example that reaches a container of the compose files of this repository, also as the replica set member of MongoDB. The example web apps keep `localhost`, because Kestrel binds it to both loopback addresses.
- The commit `00e7737` before commit 4 changes the base package, because two contracts failed on MySQL (checked facts): the retry sets the new try limit before the status, and the channel check reads the latest version first, as the MongoDB store does. The README of `MsgHatch.Data.EFCore` gets a line in the entry 0.7.0.
- The MySQL package has a model customizer, which the plan did not name. It puts the character set on each table and not on the database, and it makes each fixed-length text column `varchar`, so a message id and a claim token are `varchar(36)` on MySQL (checked facts).
- The setup of the MySQL packages uses the fixed server version 8.4, with no parameter, so the public API has no type of the provider (D325).
- The name of a MySQL test database has at most 45 characters, because of the migration lock of the provider (checked fact). So its prefix is the prefix of D180 with no `_data_efcore`, for example `msghatch_subscriptions_mysql__`, and not the prefix of item 7. The README of `MsgHatch.Data.EFCore.MySql` gives the limit of 45 characters to a host.
- A reset of a MySQL test database empties the tables that have a row with `TRUNCATE TABLE`, because a reset with `DELETE` gave the deadlock 1213 (checked fact).
- The base projects run the contracts on MySQL with no dialect on a connection with `GuidFormat=None`, because MySqlConnector reads a `char(36)` column as a `Guid` (checked fact).
- The test line "Before the hash column, the insert fails on SQL Server" is wrong, because a real key of the old index has at most 1,553 bytes (checked fact). The hash column stays for MySQL and for one rule on each provider. Commit 7 corrects the sentence of D327.
- The example of the classifier in the README of `MsgHatch.Data.EFCore.MySql` rejects the error 1290, `OptionPreventsStatement`, of a server with the option `read_only`.

Done when: the build has no errors and no warnings, all unit tests pass, `pwsh ./coverage.ps1` passes, `pwsh ./pack.ps1` passes with 42 packages of 0.7.0, and the EF Core integration projects pass on SQL Server, PostgreSQL, and MySQL.

### Phase 53: Package icon

Goal: each package has the MsgHatch icon, so nuget.org and the package managers show it (section 5.6). The owner gave the number 53, so that the phases "keep the real order but call the icon a real phase". The phase needs no other open phase.

Starting point: the commits of phase 52, at version 0.7.0. No package has an icon. nuget.org takes a PNG or a JPEG of at most 1 MB as the icon in a package, and recommends 128 × 128.

1. `assets/icon.svg`: the icon that the owner selected. A glass egg stands on a floor in a dark tile. A white envelope comes in from the back, and beams go out to a red envelope, a yellow chat bubble, a green bell, and a blue envelope. The size of each symbol and the width of its beam show its distance from the viewer.
2. `assets/icon.png`: a 128 × 128 PNG of the SVG, transparent outside the rounded tile.
3. `Directory.Build.props`: `PackageIcon` `icon.png`, and the file in the root of each package.
4. `pack.ps1` fails when a package has no icon `icon.png`, or when its icon is not a 128 × 128 PNG of at most 1 MB.
5. The root README shows the icon under the title.
6. `VersionPrefix` becomes `0.7.1`, the patch, because only the content of the packages changes. The README of each of the 42 packages gets the entry 0.7.1.
7. Describe the phase in section 5.6 of the design.

Checks before the code:
- A way to make the PNG with no new download.
- The icon at 64 px and at 32 px: each symbol stays visible.

Tests:
- `pwsh ./pack.ps1` passes with the icon in each package.
- `pwsh ./pack.ps1` fails for each package with no icon (break it one time).
- The icon check fails for a PNG of 64 px, for an SVG, and for a file of more than 1 MB.

Commits:
1. "Add the package icon"
2. "Record the commits and the checked facts of phase 53 in the plan"
3. "Record phase 53 as done in README and AGENTS.md"

The plan of this phase is in its own commit before commit 1.

Checked facts (2026-11-26), on Windows 11 build 26300 with the .NET SDK 10.0.404:

| Fact | Source |
|---|---|
| Microsoft Edge in headless mode draws the SVG on a canvas, and the canvas gives an RGBA PNG of 8 bits for each channel. So the PNG needs no new download. `assets/icon.png` has 12,357 bytes. | The render script of the session |
| At 128 px, 0 of the 532 pixels outside the rounded tile are visible. The same check finds each pixel outside the tile of a test icon with square corners: 1,748 of 1,748 at 220 px. | A check of the alpha value of each pixel |
| At 64 px and at 32 px, the egg, the beams, and the five symbols stay visible. | The renders at 64 px and at 32 px |
| `pwsh ./pack.ps1` passes with 42 packages of version 0.7.1. The nuspec of each package has `<icon>icon.png</icon>`, and the `icon.png` of `MsgHatch.Domain` has the bytes of `assets/icon.png`. The pack warning "packaging has been disabled" names only the 4 web examples, as in phase 52. | `pwsh ./pack.ps1`, `unzip`, and `cmp` |
| With no `PackageIcon` and no packed file, `pwsh ./pack.ps1` fails with 42 failures "has no icon icon.png." and no other failure. | `pwsh ./pack.ps1` on a temporary change of `Directory.Build.props`, then reverted |
| The icon check of `pack.ps1` gives "is not a 128 x 128 PNG" for a PNG of 64 px and for an SVG, and "of more than 1 MB" for a file of 1 MB and 1 byte. | The function `Get-IconFailures` on each file |

Checks that the phase did not do:
- A run of the unit tests, because the phase changes no code and no code block of a README.
- A run on Linux before the push.
- A view of the icon on nuget.org, because no package is published.

Commit 1 is `e86e89e`. The plan of this phase is in `420687f`.

Done when: the build has no errors and no warnings, and `pwsh ./pack.ps1` passes with 42 packages of 0.7.1, each with the icon. The phase changes no code, so it adds no unit test.

### Phase 54: Root of the configuration sections

Goal: a host moves all configuration sections of MsgHatch under a root of its choice with one parameter of `AddMsgHatch`, for example `Messaging` or `App:Messaging` (D328). The constant `SectionName` goes from each options class, because a constant full path cannot follow a root that the host gives at run time (D329).

Starting point: the commits of phase 53, at version 0.7.1:
- 22 options classes have a `public const string SectionName` with a full path that starts with `MsgHatch`: 6 in `MsgHatch.Domain`, and 16 in 14 other packages.
- Each setup method binds its section with `BindConfiguration(SectionName)`. The core builds its child sections from the constant, for example `MsgHatch:Retry:{channel}`. So a host cannot move the sections, for example under the section of its application.
- `AddMsgHatch` is safe to call more than one time, because a later call reuses the setup of the first call (D314). About 20 README tests call `AddMsgHatch` for a fixture before the README snippet. A module of a host can also get the builder again with a second call.
- No package is on nuget.org, so the phase changes the API with no compatibility members.

1. `AddMsgHatch` (D328):
   - It gets the parameter `string? configSectionPath = null` after `configure`. Null gives `MsgHatchOptions.DefaultSectionKey`, which is `"MsgHatch"`. A value is a full path, for example `App:Messaging`. An empty value or a value of white space throws `ArgumentException`.
   - The first call sets the root in the shared setup. A later call with null keeps the root. A later call with a different root adds a setup error, and the startup validation names both roots (D62).
   - `MsgHatchBuilder` gets the property `ConfigSectionPath` and the method `SectionPathOf(string sectionKey)`, which gives `{ConfigSectionPath}:{sectionKey}`.
2. The 6 core options classes (D329):
   - `MsgHatchOptions.SectionName` becomes `DefaultSectionKey = "MsgHatch"`, the default root that `configSectionPath` replaces.
   - `RetryOptions`, `DispatchOptions`, `ChannelDownOptions`, `TestDeliveryOptions`, and `RegistryOptions` get `const string SectionKey` in place of `SectionName`, for example `RetryOptions.SectionKey = "Retry"`.
   - Each core bind site builds its path from the root at run time: `{root}`, `{root}:Retry:Inbox`, `{root}:Retry:{channel}`, `{root}:Retry:{contentType}`, `{root}:Dispatch:Inbox`, `{root}:Dispatch:Outbox`, `{root}:ChannelDown:{channel}`, `{root}:TestDelivery:{channel}`, and `{root}:Registry`.
3. The 16 options classes of the packages (D329):
   - `DeliveryApiClientOptions`, `RegistryApiClientOptions`, `AmazonSnsOptions`, `AmazonSesOptions`, `ResendOptions`, `EntityFrameworkStoreOptions`, `FileStoreOptions`, `MongoDbStoreOptions`, `SqliteStoreOptions`, `SqliteTenantStoreOptions`, `NamedPipeSignalOptions`, `RabbitMqSignalOptions`, `SubscriptionCacheOptions`, `SubscriptionApiClientOptions`, `TemplateApiClientOptions`, and `FileTemplateOptions`.
   - Each class gets `const string SectionKey` in place of `SectionName`, with the last segment of the old path, for example `ResendOptions.SectionKey = "Resend"` and `EntityFrameworkStoreOptions.SectionKey = "EntityFramework"`.
   - Each setup method binds `builder.SectionPathOf(...)` with the `SectionKey` of its class. The setup methods of a shared options class, for example `UseFileStores` and `UseFileSubscriptionStore`, bind through the one helper of the base package, so they cannot bind two paths.
   - No setup method of a package gets a path parameter. A host that needs one section in another place adds its own `services.Configure<TOptions>(configuration.GetSection(...))` after the setup call, because a later configure step wins.
   - The region errors of `UseAmazonSes` and `UseAmazonSnsBroker` name the bound path.
4. The XML docs of each setup method, of `AddMsgHatch`, of `ConfigureTestDelivery`, and of `ConfigureChannelDown` name the section under the root, with the default path.
5. The READMEs:
   - The 15 packages whose code changes get the entry 0.8.0: `MsgHatch.Domain`, `MsgHatch.Api.Client`, `MsgHatch.Channels.Broker.AmazonSns`, `MsgHatch.Channels.Email.AmazonSes`, `MsgHatch.Channels.Email.Resend`, `MsgHatch.Data.EFCore`, `MsgHatch.Data.FileSystem`, `MsgHatch.Data.MongoDb`, `MsgHatch.Data.Sqlite`, `MsgHatch.Dispatch.NamedPipes`, `MsgHatch.Dispatch.RabbitMq`, `MsgHatch.Subscriptions`, `MsgHatch.Subscriptions.Api.Client`, `MsgHatch.Templates`, and `MsgHatch.Templates.Api.Client`. The entry starts with "Breaking:", says that `SectionName` is removed, and says that the sections follow the root of `AddMsgHatch`.
   - Each README that names a section names it under the root, with the default path, for example "the section `Resend` under the root of `AddMsgHatch`, by default `MsgHatch:Resend`". The 12 READMEs of packages whose code does not change get the new text with no version entry, as in phase 51.
   - The README of `MsgHatch.Domain` shows `configSectionPath` in its setup section.
6. `VersionPrefix` becomes `0.8.0`, because before 1.0.0 a breaking change raises the minor.
7. Describe the phase in the design: a line for phase 54 in D65 and D314, the options of section 4.4 with the table of the sections and the retry steps, the rows of `AddMsgHatch`, `ConfigureTestDelivery`, `ConfigureChannelDown`, `UseEmailClient`, `UseSignalR`, and `UseBrokerClient` in section 4.7, and the sections of the clients in section 4.23. `docs/stores.md` names the sections of the stores under the root.

The examples keep the default root, so their settings files do not change.

Checks before the code:
- The configuration binding source generator intercepts `BindConfiguration` with a path that is not a constant. The build gives no warning of the generator, and no trim or AOT warning in the packages with `IsAotCompatible` (D237).
- Each setup method of a package that binds a shared options class goes through one helper of the base package.
- Each file in `src`, `tests`, `examples`, and `docs` that names a `SectionName` of the library, or a fixed path that starts with `MsgHatch:`.

Tests:
- `AddMsgHatch_ConfigSectionPath_BindsTheCoreOptionsUnderTheRoot`: with the root `Messaging`, these options bind from `Messaging:...`:
  - `MsgHatchOptions`.
  - The `RetryOptions` of the inbox, of a channel, and of a content type.
  - The `DispatchOptions` of the inbox and of the outbox.
  - `ChannelDownOptions`, `TestDeliveryOptions`, and `RegistryOptions`.
- With the root `Messaging`, a value under `MsgHatch:...` does not apply.
- A root with two segments, for example `App:Messaging`, binds the same options.
- With no root, each core option still binds from `MsgHatch:...`.
- `AddMsgHatch_SecondCallWithNoRoot_KeepsTheRootOfTheFirstCall`.
- `AddMsgHatch_SecondCallWithAnotherRoot_FailsTheStartupValidation`. The test asserts the type of the exception, not its text (section 5.5).
- An empty root, and a root of white space, throw `ArgumentException`.
- Each setup method of a package: with the root `Messaging`, its options bind from `Messaging:{SectionKey}`, and a value under `MsgHatch:{SectionKey}` does not apply.
- The README snippets and the options tables.
- Each new test fails first.

Commits:
1. "Add the root of the configuration sections to AddMsgHatch": items 1, 2, and 6, with the XML docs and the README of `MsgHatch.Domain`.
2. "Bind the sections of the packages under the root of AddMsgHatch": items 3 to 5 for the other packages.
3. "Describe the root of the configuration sections in the design": item 7.
4. "Record the commits and the checked facts of phase 54 in the plan"
5. "Record phase 54 as done in README and AGENTS.md"

The plan of this phase and D328 and D329 are in their own commit before commit 1.

Checked facts (2026-11-26), on Windows 11 build 26300 with the .NET SDK 10.0.404:

| Fact | Source |
|---|---|
| The configuration binding source generator binds a path that the code builds at run time, for example `builder.SectionPathOf(ResendOptions.SectionKey)`. The build has no errors and no warnings, also no trim, AOT, or generator warning, and the built assemblies `MsgHatch.Domain`, `MsgHatch.Channels.Email.Resend`, and `MsgHatch.Templates.Api.Client` contain the generated namespace `Microsoft.Extensions.Configuration.Binder.SourceGeneration`. | `dotnet build`, a search of the built assemblies |
| Each subscription setup method of a shared options class binds through one internal helper of its base package: `FileStoreExtensions.AddOptions`, `SqliteStoreExtensions.AddOptions` and `AddTenantOptions`, `EntityFrameworkStoreExtensions.AddOptions`, and `MongoDbStoreExtensions.AddOptionsAndClient`. The EF Core provider packages bind only through `UseEntityFrameworkStores` and `UseEntityFrameworkSubscriptionStore`. | A search of `BindConfiguration` in `src` |
| Before the code, 70 files named `SectionName`: 40 in `src` (the 22 options classes, and 18 files of the bind sites and the region errors), 19 in `tests` (7 with a constant of the library, 12 with an options class of their own), 9 in `examples` (options classes of their own), and 2 in `docs`. 114 files named a path that starts with `MsgHatch:`: 48 source files and 25 READMEs in `src`, 36 files in `tests`, 2 in `examples`, and 3 in `docs`. The settings of the tests and the examples use the default root, so they stay. | `git grep` on the plan commit `5b6adb7` |
| A later root that differs from the first root only in the case is the same root, because the keys of the configuration ignore the case. | `MsgHatchSetup.UseConfigSectionPath` |
| Each of the 36 new tests failed first: a root that `AddMsgHatch` ignores failed the 4 tests of the core binds and the README test of the root, a missing root error and a missing guard failed the other 3 core tests, a later null root that counts as the default failed its test, and a `SectionPathOf` that gives the default root failed the 27 bind tests of the packages. | A break of the code, then restored |
| A break of `MsgHatchSetup.SectionPathOf` that reads no data of the instance fails the build with CA1822, so the break kept a read of the instance. | `dotnet build` |
| The 6 unit test projects of the EF Core provider packages made `coverage.ps1` count the 6 provider assemblies, at 40 to 43 %, and the line coverage fell from 91.6 % to 83 %. The migrations `Initial` that the EF Core tools wrote were at 0 %. With these files out of the coverage, the report has no generated migration class, the hand-written classes of the same packages still count, and the line coverage is 91.7 %. The hand-written base class `EntityFrameworkStoreMigration` stays at 0 %, because only a migration on a server runs it. | `pwsh ./coverage.ps1` |
| The README check of both test projects of a package fails with "The snippet migrate (csharp) has no source." when the region is in neither project, and with "The region readme:migrate is in the test projects of the package two times." when it is in both. | A break in the SQL Server package, then restored |
| `new MongoClient(...)` starts the server monitor of the driver, so a test that resolves a MongoDB store tries to connect to its host. The validation, the options, and the DI registrations of the MongoDB setup resolve no client. | The classification of the tests, the setup code |
| The build has no errors and no warnings. The 49 unit test projects pass 6,693 tests and skip 1, the path limit test of the named pipe signal. The line coverage is 91.7 %. | `dotnet build`, `pwsh ./coverage.ps1` |
| `pwsh ./pack.ps1` passes with 42 packages of version 0.8.0. | `pwsh ./pack.ps1` |

Checks that the phase did not do:
- A run of the integration projects. The test move changed 11 of them, for the owner to run: `MsgHatch.Data.EFCore.Tests.Integration`, `MsgHatch.Subscriptions.Data.EFCore.Tests.Integration`, the 3 projects of the EF Core store providers and the 3 of the subscription providers, `SchemaMigrator.Tests.Integration`, `MsgHatch.Data.MongoDb.Tests.Integration`, and `MsgHatch.Subscriptions.Data.MongoDb.Tests.Integration`.
- A test of the text of the region errors of `UseAmazonSes` and `UseAmazonSnsBroker`, because a test asserts no message text (section 5.5).
- The rewrite of the 46 integration tests that use a server only for an error case or an input check, with a doubled connection. The review of all tests against the test guide does it after the phase.
- A run on Linux before the push.

Commit 1 is `f267575`, commit 2 `f05e018`, commit 3 `0960a90`, commit 4 `a334dda`, commit 5 `639ee56`, and commit 6 `4677500`. The plan of this phase is in `5b6adb7`.

The implementation changed the plan in these points:
- The plan had no test move and named no new test project. The owner: "Move all tests that doesn't require a real running database server to unit tests because those run fast, as part of PR quality gate before merging and integration tests are slower and run on a container or a real deployed environment having a database server." So commit 2 puts the bind tests of `UseMongoDbStores` and `UseMongoDbSubscriptionStore` into the new projects `MsgHatch.Data.MongoDb.Tests.Unit` and `MsgHatch.Subscriptions.Data.MongoDb.Tests.Unit`.
- The owner: "move them as part of the same transition in phase 54". So commit 4 moves 79 test methods from 11 integration projects to the unit projects, with their names and their asserts, and adds 7 unit test projects: the 3 EF Core store providers, the 3 subscription providers, and `SchemaMigrator.Tests.Unit`. A moved test gets a literal connection string to a closed port in place of the database of the fixture, and opens no connection.
- The README check of each project alone could not split a README class whose migration example needs a server. The owner chose the check that reads the unit and the integration project of a package together, so commit 4 changes the shared `ReadmeCheck`.
- The owner gave the rule of the level in steps, which D330 records word for word: "Keep them as integ tests only if they test an interface or behavior that requires a real connection to a real database.", "Data provider packages can have both unit and integration tests, the rule is the same: the test cases covering connection and real communication with the server requires integration tests, but those ones that cover error cases, input validations or other codes that can use a mocked connection for example, those should be unit tests.", "Even trying to create a database connection is an integration tests, even in the case when intentionally a not valid connection string is given.", "unit tests should test a unit, which is a method, or a decision branch within a method.", and "Would a basic build agent in the cloud be able to execute those tests as part of the PR validation?". So the 6 MongoDB tests against a closed port and the 2 MongoDB tests that build a client stay in their integration projects. The owner: "Keep the closed-port MongoDB tests as integration tests".
- The coverage fell below 90 % with the provider projects. The owner: "generated codes and EFCore migrations shouldn't require test coverage and shouldn't decrease the coverage %", and chose "Exclude migrations". So commit 3 leaves the migrations of the EF Core tools out of the coverage, and D70 gets a line for phase 54.
- The owner asked for a test guide of the repository and approved it, so commit 5 adds the local skill `writing-tests`. For realistic test data, the owner: "If there would be a need to realistic test data, then I'd use Bogus, which is a great NuGet library." D69 gets a line for it. The guide also requires a unit test of one implementation to verify the calls on its doubles with their count and their arguments, which the owner asked for.
- The design gets more than the rows of item 7: the startup check of one root in section 4.7, D330, the rule and the 9 new projects in section 5.5, and the lines of D69, D70, and D311. The README of `MsgHatch.Api.Client` named no path, and now names both sections under the root. The XML docs of `ConfigureInboxDispatch`, `ConfigureOutboxDispatch`, `UseStoredRegistry`, and `ChannelBuilder.WithRetry` also name their sections under the root.

Done when: the build has no errors and no warnings, all unit tests pass, `pwsh ./coverage.ps1` passes, and `pwsh ./pack.ps1` passes with 42 packages of 0.8.0. No integration test is necessary, because the binding needs no server.

### Phase 55: Inbox in the transaction of the host

Goal: an app with its own `DbContext` adds an event to the inbox in the transaction of that context, which is the transactional outbox pattern (D331). The host maps the inbox table in its context with `modelBuilder.MapMsgHatchInbox(this)`, and selects the mode with the generic overload of the setup method of its provider package, for example `UseEntityFrameworkPostgreSqlStores<AppDbContext>(connectionString)`. `AcceptAsync` then stages the inbox row in the scoped context of the host, and the `SaveChangesAsync` of the host writes it with the rows of the host (D332). The inbox loop wakes after the commit of the host (D333). An app with no `DbContext` of its own keeps the setup method with no type parameter, which does not change.

Starting point: the commits of phase 54, at version 0.8.0:
- The EF Core stores have their own contexts, `MsgHatchDbContext` and `MsgHatchSubscriptionDbContext`, each with a pooled factory and the migrations of the provider packages (D320).
- The tenant stores are keyed singletons (D130), and each add commits in its own transaction. D11 needs no shared transaction.
- `AcceptAsync` is the only caller of `IInboxStore.AddAsync`. `DeliveryManager` only counts, queries, gets, retries, and cancels the rows of the inbox. `EntityFrameworkInboxStore` uses only the inbox table.
- `ProcessAsync` and the inbox loop add the outgoing messages through one method, `StoreAsync` of the pipeline. So an outbox in the transaction of the host must tell the two callers apart. The owner chose the inbox only (D331).
- The tables are in a schema of the database of the host (D321), so one transaction can change the tables of the host and the inbox.
- Each EF Core provider package has a unit test project, and `coverage.ps1` counts the provider assemblies (D330).

1. The core (D332): `MsgHatchBuilder.UseInboxStore` gets an overload with a `ServiceLifetime`, so a storage package can select a scoped inbox tenant store with its logging wrapper. The other stores stay singletons.
2. The model (D331):
   - `MapMsgHatchInbox(this ModelBuilder modelBuilder, DbContext context)` maps the inbox entity type with the table name, the key, the indexes, and the column rules of `MsgHatchDbContext`. It marks the table with `ExcludeFromMigrations`.
   - `MsgHatchDbContext` maps its inbox with the same code, so both contexts have the same inbox table.
   - The schema or the prefix (D321, D326), the UTC converter, the collation, and the JSON type go on the inbox entity type only. So the tables and the conventions of the host do not change.
   - `IEntityFrameworkStoreDialect` gets the default method `void CustomizeEntity(IMutableEntityType entity)`, which does nothing. The MySQL dialect puts the character set and `varchar` on the entity type. `MySqlStoreModelCustomizer` calls the same method for each MsgHatch entity type.
3. The setup (D331):
   - `UseEntityFrameworkSqlServerStores<TContext>`, `UseEntityFrameworkPostgreSqlStores<TContext>`, and `UseEntityFrameworkMySqlStores<TContext>` have the parameters of the method with no type parameter.
   - Each one registers the stores and their own contexts as that method does. It adds the dialect, the MsgHatch options, and the interceptor of item 5 to the options of `TContext` with `ConfigureDbContext`. It selects the scoped inbox tenant store of item 4.
   - The options bind as in the method with no type parameter: `EntityFrameworkStoreOptions` at `builder.SectionPathOf(EntityFrameworkStoreOptions.SectionKey)`, through the one bind helper of phase 54.
   - The startup validation fails when no scoped `TContext` is registered, and when the model of `TContext` has no inbox entity type, with the hint `modelBuilder.MapMsgHatchInbox(this)`. It also fails when `TContext` and the store contexts use different databases.
   - A second selection of the stores gives the setup error of D62.
4. The staged add (D332): the scoped inbox tenant store adds the row to the scoped `TContext`, and does not save. Each other member uses a context of the factory, as before. An existing inbox id fails the save of the host with the `DbUpdateException` of EF Core. With no save of the host, nothing is stored.
5. The wake after the commit (D333): the interceptor notifies `DispatchTopic.Inbox` after a save that wrote an inbox row. With no transaction of the host, it notifies after `SavedChangesAsync`. Else it notifies after `TransactionCommittedAsync`. A notify error only logs a Warning, as in the pipeline. The notify of the pipeline after the add stays, and costs at most one empty claim.
6. The migrations (D320 stays): the migrations of the host never contain the inbox table. `MigrateMsgHatchAsync`, `ScriptMsgHatchMigrationsAsync`, and `RequireCurrentSchema` work as in the mode with only the contexts of MsgHatch.
7. The decisions:
   - D11 gets this text: "Deterministic outgoing message ids (UUID version 5 from SHA-1) and stores that ignore an insert of an existing id, so the inbox and the outbox need no shared transaction. With the inbox in the transaction of the host (D331), `AcceptAsync` stages the inbox row in the context of the host, and the save of the host writes it with the rows of the host (D332). An existing inbox id then fails that save."
   - D130 names the scoped inbox tenant store of item 1 as its one exception.
   - D320 says that the context of the host maps the inbox with no migration, so the migrations of the provider packages still own the table.
8. `VersionPrefix` becomes 0.9.0, because the phase adds a feature with no breaking change:
   - `MsgHatch.Domain`, `MsgHatch.Data.EFCore`, `MsgHatch.Data.EFCore.SqlServer`, `MsgHatch.Data.EFCore.PostgreSql`, and `MsgHatch.Data.EFCore.MySql` get the README entry 0.9.0.
   - The README of `MsgHatch.Data.EFCore` shows the two modes. The README of each provider package shows its generic setup method and `MapMsgHatchInbox`.
9. Describe the phase: the design (sections 4.5, 4.7, 4.8, and 4.9), the EF Core section of `docs/stores.md`, and `AGENTS.md`.

Checks before the code:
- `AddDbContext` and `AddDbContextFactory` of EF Core 10 both register a scoped `TContext`, and `ConfigureDbContext` adds an interceptor and an options extension in both cases.
- A keyed scoped registration with `KeyedService.AnyKey` resolves one instance for each scope and key.
- `SavedChangesAsync` and `TransactionCommittedAsync` on each provider: their order, and the value of `CurrentTransaction` in `SavedChangesAsync`.
- `ExcludeFromMigrations` on each provider: a migration of a test host has no inbox table.
- How the startup validation compares the databases of two contexts with no open connection, for example with `DbConnection.DataSource` and `DbConnection.Database` of each provider.

Tests, by the level rule of D330 and the test guide `writing-tests`. Each test project below exists after phase 54.

Unit tests, in `MsgHatch.Domain.Tests.Unit`, `MsgHatch.Data.EFCore.Tests.Unit`, and the unit test project of each provider package:
- `UseInboxStore` with `ServiceLifetime.Scoped` resolves one inbox tenant store for each scope and tenant, with its logging wrapper.
- The contract base of the inbox passes on SQLite with the staged add, in a subclass that saves the context of the host after each add.
- On SQLite: after `AcceptAsync`, the inbox row is tracked as added, and is not in the table before the save of the host. `SaveChangesAsync` stores the row of the host and the inbox row. With no save, or with a rollback, neither row is stored. An existing inbox id fails the save with `DbUpdateException`, and the row of the host is not stored.
- The interceptor, with a substitute of `IDispatchSignal` that replaces the registration after the setup call: it calls `NotifyAsync(DispatchTopic.Inbox)` one time after the commit of a save with an inbox row, with and without a transaction of the host. It makes no call before the commit, after a rollback, or for a save with no inbox row.
- The inbox table of the host model equals the inbox table of `MsgHatchDbContext`: the name, the schema, the columns, their types, and the key. Each provider unit test project checks its provider, and the model needs no connection.
- A host context with its own entities: the host tables keep their schema, their collation, and their conventions. The migration operations that the test builds from the host model have no MsgHatch table.
- `ProcessAsync` with the generic setup stores the outgoing messages through the contexts of MsgHatch, as the setup method with no type parameter does.
- The setup errors of item 3, in the unit test project of each provider package, with a connection string that names a closed port.
- The README snippets.

Integration tests, in the integration test project of each provider package, on its server:
- The contract base of the inbox with the staged add.
- In a transaction of the host, the commit stores the row of the host and the inbox row, and the rollback stores neither. An existing inbox id fails the save on the unique key of the server.
- The interceptor notifies after the commit of a transaction of the provider, and not before it.

On each level:
- The tests of the setup methods with no type parameter pass with no change.
- Each new test fails first.

Commits:
1. "Let a storage package select a scoped inbox tenant store": item 1, with the README of `MsgHatch.Domain` and the version 0.9.0.
2. "Map the inbox of the EF Core stores in a context of the host": item 2, with the README entries of `MsgHatch.Data.EFCore` and `MsgHatch.Data.EFCore.MySql`.
3. "Add an event to the inbox in the transaction of the host": items 3, 4, and 6, with the READMEs of the 4 EF Core store packages and the integration tests of the staged add.
4. "Wake the inbox loop after the commit of the host": item 5.
5. "Describe the inbox in the transaction of the host in the design and the store guide": items 7 and 9.
6. "Test the wake after a rollback and a failed save, and the store check of the host": the tests of 3 behaviors that the coverage report showed with no test.
7. "Record the commits and the checked facts of phase 55 in the plan"
8. "Record phase 55 as done in README and AGENTS.md"
9. "Compile only the half of ErrorProblems that each package calls": the 6 packages that compile `src/Shared/ErrorProblems.cs` get only the half that they call, with the 0.9.0 entry of their READMEs.
10. "Test the MongoDB stores on a database of test doubles": the unit tests of the MongoDB stores with an `IMongoDatabase` of NSubstitute doubles.
11. "Record the coverage work of phase 55 in the plan"
12. "Add a switch for the integration projects to the coverage script": `coverage.ps1 -IncludeIntegration`, with D70, AGENTS.md, the test guide, and this record.

The plans of phases 55 and 56 and D331 to D334 are in their own commit before commit 1.

Checked facts (2026-11-27), on Windows 11 build 26300 with the .NET SDK 10.0.404:

| Fact | Source |
|---|---|
| `AddDbContext`, `AddDbContextFactory`, and `AddPooledDbContextFactory` of EF Core 10 register a scoped `TContext`. `ConfigureDbContext` adds an `IDbContextOptionsConfiguration<TContext>` with the default lifetime `Singleton`, so a pooled registration reads it from the root provider too, and the configurations run in the order of their registration. | The source of `EntityFrameworkServiceCollectionExtensions` on the branch `release/10.0`, and the unit tests of the startup check |
| A keyed scoped registration with `KeyedService.AnyKey` gives one instance for each scope and key. | `UseInboxStore_ScopedLifetime_CreatesOneStoreForEachScopeAndKey` |
| `CurrentTransaction` is null in `SavedChangesAsync` of a save with no transaction of the host, and is not null in a transaction of the host. `TransactionCommittedAsync` comes after the `SavedChangesAsync` of each save in that transaction. A rollback calls `TransactionRolledBackAsync`, and no commit interceptor. | The unit tests of the wake on SQLite. The integration test of each provider checks the order on its server. |
| The migration operations of a host model with `ExcludeFromMigrations` on the inbox have only the table of the host: no MsgHatch table, no index of the inbox, and no `EnsureSchemaOperation` for the schema of the inbox. `CreateTablesAsync` of the context of the host creates only its own table. | `MapMsgHatchInbox_ModelOfTheHost_GivesAMigrationOfTheHostTableOnly`, and the host tests on SQLite |
| `DataSource` and `Database` of an unopened connection of SqlClient, Npgsql, MySqlConnector, and Microsoft.Data.Sqlite come from the connection string, so the startup check opens no connection. A connection string with another database or another server fails the check, on a closed port. | The setup tests of the 3 provider unit projects and of SQLite |
| `StoreOptionsExtension.Of(context)` reads the options of a context of the host in `OnModelCreating`. | The SQLite tests of `MapMsgHatchInbox` with a collation, a JSON type, and a dialect with no schemas |
| On MySQL, a character set on the entity type changes the model of `MsgHatchDbContext` against the migrations of the package, so `HasPendingModelChanges` failed. The character set also goes to each column of a host table. So the character set stays on the model of the store contexts, and `CustomizeEntity` makes only the texts of a fixed length `varchar`. | `HasPendingModelChanges_CollationAndJsonTypeOfTheOptions_HasNoChangeAgainstTheMigrationsOfThePackage`, and the dump of both inbox tables |
| The first coverage run showed 3 behaviors with no test: the sync rollback, a save after a failed save, and the check of the host with store contexts that are not relational. Commit 6 tests them. A save reads its inbox rows again at its start, so the two `SaveChangesFailed` overrides of the interceptor changed nothing, and commit 6 removes them. | The coverage report of `coverage.ps1` |
| The migrator makes its context with options of its own, which the test configuration of `EntityFrameworkTestHost` does not reach. EF Core counts its internal service providers for the whole process, so the new tests raised the count above 20, and `ScriptMsgHatchMigrationsAsync_SqlServerContextWithNoMigrations_GivesTheScriptOfItsHistoryTableInItsSchema` failed with `ManyServiceProvidersCreatedWarning`, depending on the order of the tests. | The run of `MsgHatch.Data.EFCore.Tests.Unit` |
| Each new unit test failed first or failed with a break of the code it covers: the lifetime and the logging wrapper of `UseInboxStore`, the explicit column names, the column rules, `ExcludeFromMigrations`, a schema on the whole host model, `CustomizeEntity` on MySQL, the staged add, the check of a tracked id, the copy of the store options, the scoped check, the inbox check, the database check on SQLite and on the 3 providers, the interceptor, the wait for the commit, the check of the added rows, the log of a notify error, the reset at the start of a save, the end of the wait at a rollback, the guard of the store provider, and a changed README snippet. | The runs with each break |
| The build has no errors and no warnings. The 49 unit test projects pass 6,931 tests and skip 1, the path limit test of the named pipe signal. The line coverage is 92.2 %. | `dotnet build`, `pwsh ./coverage.ps1` |
| `pwsh ./pack.ps1` passes with 42 packages of version 0.9.0. | `pwsh ./pack.ps1` |
| The owner ran the integration projects of the 3 EF Core store providers on SQL Server, PostgreSQL, and MySQL after commit 8, and they passed. | The run of the owner |
| Before commits 9 and 10, the line coverage was 92.2 % and the branch coverage 88.7 %, 6,329 of 7,129 branches. Each risk hotspot of the report had the CRAP score c² + c for its cyclomatic complexity c, so each one had 0 % coverage in the assembly of its row. Each one is a flat mapping: one condition for each optional field of a query, one case for each BSON type, or one pattern for each family of exceptions. With full coverage, the score is the complexity. | `artifacts/coverage/Summary.json` and the risk hotspots of `index.html` |
| The 6 packages that compiled `src/Shared/ErrorProblems.cs` each call only one half of it: the `.AspNetCore` packages call `StatusCodeOf`, and the generated code of the client packages calls `ErrorOf`. The other half gave 51 lines and 96 branches with no caller. | A search of the callers, and the coverage report |
| The 2 MongoDB packages had 1,235 lines and 305 branches with no unit test. The constructors of the stores take an `IMongoDatabase`, so a database of NSubstitute doubles runs them with no server and no server monitor. `WriteError` and `BulkWriteError` of MongoDB.Driver 3.14.1 have no public constructor, so the true path of `IsDuplicateKey` stays with the integration tests. | The coverage report, and the constructors of the driver |
| `PipePathValidator` and `UnixFiles` run only on Linux and macOS, so a coverage run on Windows does not reach them. The workflow runs `coverage.ps1` on `ubuntu-latest`. | `OperatingSystem.IsWindows()` in `PipePathValidator`, and `.github/workflows/build.yml` |
| In `BsonDocuments.IsTime`, a document with a BSON date `d` and a `t` that is no 64-bit integer gives `SerializationFailed` on both paths, because JSON has no BSON date. So its test row covers the branch, and no break of the check makes it fail. Each other new unit test of the MongoDB stores failed with a break of the code that it covers, in 56 breaks. | The runs with each break |
| After commits 9 and 10, the line coverage is 96 % and the branch coverage 93.1 %. The 49 unit test projects pass 7,027 tests and skip 1. | `pwsh ./coverage.ps1` |
| `pwsh ./pack.ps1` passes with 42 packages of version 0.9.0 after commit 9. | `pwsh ./pack.ps1` |
| After commit 10, the 2 MongoDB integration projects pass 355 and 49 tests on the local container `dev-mongo`. Their coverage, merged with the unit runs, is 99.7 % of the lines and 94.6 % of the branches of `MsgHatch.Data.MongoDb`, and 100 % and 97.7 % of `MsgHatch.Subscriptions.Data.MongoDb`. The integration tests give `MongoDbDispatchSignal` 99.2 % of its lines. | The runs with `--collect 'XPlat Code Coverage'`, and ReportGenerator |
| On this machine, `-IncludeIntegration` selects 14 integration projects. It leaves out `MsgHatch.Channels.Broker.AmazonSns.Tests.Integration` and `MsgHatch.Dispatch.RabbitMq.Tests.Integration`, which have no local settings. The EF Core provider projects and `SchemaMigrator.Tests.Integration` reach the settings of the base project that they reference. | The selection function of `coverage.ps1`, run on its own |
| With no switch, `coverage.ps1` runs the same 49 unit test projects as before, and gives the line coverage 96 % after commit 12. | `pwsh ./coverage.ps1` |

Checks that the phase did not do:
- A break of the code under `EntityFrameworkInboxStoreInTheHostTransactionIntegTests`, the new class of the 3 integration projects of the EF Core store providers. The owner ran these projects, and they passed, but no run showed that their new tests fail first.
- A run of `coverage.ps1 -IncludeIntegration` with its 14 projects, because the SES and Resend projects send real emails. The owner runs it.
- A run of `MsgHatch.Dispatch.RabbitMq.Tests.Integration`, which has no local settings, so each of its tests is skipped.
- A host with a pooled context, `AddDbContextPool`. The startup check accepts it, because the context is scoped, and the interceptor keeps its state for each context instance.
- A run on Linux before the push.

Commit 1 is `6ef4905`, commit 2 `77db59c`, commit 3 `973f9c6`, commit 4 `e75598c`, commit 5 `2fbf3d2`, commit 6 `42ea2d8`, commit 7 `f5ccbb8`, commit 8 `13de0aa`, commit 9 `eb80822`, commit 10 `5f45bf7`, and commit 11 `b159bc7`. The plans of phases 55 and 56 are in `04295e3`.

The implementation changed the plan in these points:
- Item 1 planned an overload of `UseInboxStore` with a `ServiceLifetime`. The owner asked why it was not an optional parameter of the existing method, and then: "There are no consumers yet, MsgHatch is not yet published to NuGet, so we can make breaking changes now." So `UseInboxStore` with a factory gets the optional parameter `lifetime`, and the README of `MsgHatch.Domain` starts its entry with "Breaking:", because a caller compiled against 0.8.0 must compile again.
- The base package also gets `UseEntityFrameworkStores<TContext>`, for a provider with no provider package. The unit tests on SQLite need it, because the base package has no SQLite package. The context of the host gets the dialect from the provider setup of the store contexts, so the reason of D331 against a generic base method does not apply. D331 records it.
- On MySQL, `CustomizeEntity` makes only the texts of a fixed length `varchar`, and puts no character set on the inbox of the host (checked facts). `MySqlStoreModelCustomizer` calls it for each table, and keeps the character set on the model.
- `MapMsgHatchInbox` also gives each column of the inbox an explicit name, so a naming convention of the host does not rename it. `TestHostContext` has such a convention.
- The staged add adds nothing for an id that the context tracks, so a second `AcceptAsync` of one event in one scope does not fail the save of the host. D332 records it.
- The startup check also fails for a context of the host whose provider is not relational, and compares the server of the two connections as well as the database.
- The inbox contract runs with the staged add through `HostSavingInboxStore`, which saves a new context of the host after each add. When the save fails because the id is stored, the add gives no error, as a host does for an event that its broker delivers again. So the contract test of an id that is stored passes, and the test of the host on SQLite asserts the `DbUpdateException`.
- `TestHostContext`, `TestOrder`, and `HostSavingInboxStore` are in `tests/Shared/EntityFrameworkHostContext.cs`, which `Directory.Build.props` links into the test projects of `MsgHatch.Data.EFCore` and its provider packages, because the integration projects do not reference the unit projects. The README region of `MapMsgHatchInbox` is in the README test class, because the README check reads only the files of the project folder.
- The interceptor reads the added inbox rows with no detection of changes, logs a notify error as the event 2700, and keeps the wait for the commit through a later save in the same transaction. D333 records it.
- The migration tests of the base package ignore the warning of many EF Core service providers in the provider setup of the stores (checked facts).
- Commit 6 is new. The coverage report showed 3 behaviors with no test, and the plan had no commit for them, so the recording commits become 7 and 8.
- Commits 9 to 11 are new. After the integration run, the owner asked: "Can we increase the test coverage to get back above 90%", and named `PipePathValidator`, the MongoDB stores, `ErrorProblems`, and the risk hotspots of the report. The owner chose the split of `ErrorProblems` with the unit tests of the MongoDB stores, before the tag `phase-55`. The line coverage passed the gate of 90 % already, and the branch coverage was 88.7 %.
- Commit 12 is new. After the run of the MongoDB integration projects, the owner wrote: "If the MongoDB and RabbitMQ dispatch signals need a server, then they need integration tests for coverage", and chose a switch of `coverage.ps1` that also merges the integration projects with a server set.

Done when: the build has no errors and no warnings, all unit tests pass, `pwsh ./coverage.ps1` passes, `pwsh ./pack.ps1` passes with 42 packages of 0.9.0, and the EF Core integration projects pass on SQL Server, PostgreSQL, and MySQL.

### Phase 56: PostgreSQL dispatch signal

Goal: the dispatch loops of hosts on different machines wake through `LISTEN` and `NOTIFY` of the PostgreSQL database of the EF Core stores (D102, D334). The signal needs no infrastructure other than that database.

Starting point: the commits of phase 55, at version 0.9.0:
- The PostgreSQL package runs the stores with only the contexts of MsgHatch, or with the inbox in the transaction of the host (D331).
- Phases 39 and 40 show a signal that notifies its own process at once, writes in the background, skips its own messages, and requires the poll (D190, D303, D305).
- The interceptor of phase 55 calls `NotifyAsync` after the commit of the host (D333).

1. `PostgreSqlDispatchSignal : IDispatchSignal` in `MsgHatch.Data.EFCore.PostgreSql` (D334):
   - At its first `WaitAsync`, one connection of its own runs `LISTEN msghatch_dispatch`, and waits with `WaitAsync` of Npgsql. Each notification goes to a local `InProcessDispatchSignal`.
   - The payload is `{sender}:{topic}`. The signal skips its own sender id. It wakes no loop for a payload with a topic that is not `inbox` or `outbox:{Channel}` with a valid channel name.
   - `NotifyAsync` notifies the local loops at once, and returns at once. A writer in the background runs `SELECT pg_notify('msghatch_dispatch', @payload)` on a pooled connection, one time for each topic of a wake. While the last write failed, `NotifyAsync` returns `Errors.Unavailable`.
   - A broken connection makes each `WaitAsync` return `Errors.Unavailable`, and the signal connects again after a pause of 5 seconds. It logs a Warning one time for each outage, and an Information at the next connect, with event ids in the new range 3300 to 3399.
2. `UsePostgreSqlDispatchSignal()` (D334):
   - It uses the connection string of the PostgreSQL store contexts, with or without the inbox in the transaction of the host. It has no options class.
   - The startup validation fails when the stores are not on PostgreSQL, and when `EnablePolling` is false for the inbox or the outbox (D190).
3. `VersionPrefix` becomes 0.10.0, because the phase adds a feature with no breaking change. The README of `MsgHatch.Data.EFCore.PostgreSql` gets the entry 0.10.0 and the setup of the signal.
4. Describe the phase: the design (D102, sections 4.7, 4.9, and 4.16, and the row of `MsgHatch.Data.EFCore.PostgreSql.Tests.Unit` in section 5.5 with its TCP listener), `docs/stores.md`, and `AGENTS.md`.

Checks before the code:
- `WaitAsync` of Npgsql 10 on a connection that the server ends: the exception type, and the state of the connection.
- Whether multiplexing of Npgsql allows `LISTEN` and `WaitAsync`, and what a pooler in transaction mode, for example PgBouncer, does with them.
- Whether `Keepalive` keeps an idle listening connection open through a firewall that drops idle connections.
- The exception of Npgsql against a TCP listener in the test process that closes each connection, so that the unit tests cover the outage with no server.
- Whether a unit test can reach the payload rules through the public API with no server. If it can, the payload rows move to the unit tests. If not, the checked facts give the reason.
- `coverage.ps1` counts `MsgHatch.Data.EFCore.PostgreSql` since phase 54, so the unit tests cover each branch that runs with no server.

Tests, by the level rule of D330 and the test guide `writing-tests`. The classes are `PostgreSqlDispatchSignalUnitTests` and `PostgreSqlDispatchSignalIntegTests`.

Unit tests, in `tests/MsgHatch.Data.EFCore.PostgreSql.Tests.Unit`:
- A TCP listener in the test process closes each connection, as in the unit tests of the RabbitMQ signal. `WaitAsync` returns `Errors.Unavailable`, and the signal logs one Warning for the outage. It connects again after the pause of 5 seconds, which `FakeTimeProvider` ends.
- `NotifyAsync` wakes a local wait at once. After a failed write, it returns `Errors.Unavailable`.
- The setup errors of item 2, with a connection string that names a closed port.
- The README snippets.

Integration tests, in `tests/MsgHatch.Data.EFCore.PostgreSql.Tests.Integration`, on `PostgreSqlIntegration:ConnectionString`:
- The contract tests of the dispatch signal.
- Two signals on one database: a notify of the first wakes a wait of the second, for the inbox and for a channel. A signal does not wake itself a second time.
- A `pg_notify` from a test connection wakes no loop for a payload that is not valid, in one `[Theory]` with one row for each case: the sender of the signal, an empty payload, a payload with no separator, an unknown topic, and `outbox:` with a channel name that is not valid. These rules are integration tests only when the check before the code finds no unit path.
- `pg_terminate_backend` of the listening connection makes `WaitAsync` return `Errors.Unavailable`, and the signal connects again.
- With the inbox in the transaction of the host, the commit of the host wakes the inbox loop of another signal.

Each new test fails first, or fails with a break of the code that it covers.

Commits:
1. "Share the TCP listeners of the dispatch signal unit tests": the closing and the silent TCP listener move from the RabbitMQ unit tests to `tests/Shared/TestListeners.cs`.
2. "Add the PostgreSQL dispatch signal": item 1, with the version 0.10.0, the README entry, and the unit and integration tests of the signal.
3. "Add the setup method of the PostgreSQL dispatch signal": item 2, with the setup in the README, the setup tests, and the integration test of the commit of the host.
4. "Describe the PostgreSQL dispatch signal in the design": item 4.
5. "Record the commits and the checked facts of phase 56 in the plan"
6. "Record phase 56 as done in README and AGENTS.md"
7. "Share the TCP forwarder of the dispatch signal integration tests": the TCP forwarder moves from the RabbitMQ integration tests to `tests/Shared/TcpForwarder.cs`, with a host, a port, and a count of the bytes from the clients.
8. "Give the PostgreSQL signal a default keepalive": the listening connection has the `Keepalive` of the connection string, or else 30 seconds, with D334, the README, the store guide, and 2 integration tests.
9. "Tag the tests that wait more than 20 seconds as Slow": D336, the trait on the test of the default keepalive, AGENTS.md, and the test guide.
10. "Record the keepalive and the slow tests of phase 56 in the plan"

Checked facts (2026-11-27), on Windows 11 build 26300 with the .NET SDK 10.0.404 and Npgsql 10.0.4. The probe is a console app in a scratch folder, outside the repository. It references the Npgsql assemblies of the build output, so it needs no package restore, and it uses TCP listeners in its own process:

| Fact | Source |
|---|---|
| A server that ends the listening connection with the error of `pg_terminate_backend`, the state `57P01`, makes `WaitAsync` of Npgsql throw a `PostgresException` with that `SqlState` and `IsTransient` true. The connection then has the state `Closed` and the full state `Broken`, and the next `WaitAsync` throws `InvalidOperationException`. A server that closes the socket with no message gives an `NpgsqlException` with an inner `EndOfStreamException`, and the same states. So the signal makes a new connection after each failure. On the PostgreSQL container of the owner, the Warning 3300 of the test of `pg_terminate_backend` has a `PostgresException` with `57P01`. | The probe, and `WaitAsync_ServerEndsTheListeningConnection_ReturnsUnavailableAndListensAgainAfterThePause` |
| With `Multiplexing=true`, the open and the `LISTEN` run, but `WaitAsync` throws `NotSupportedException`. Multiplexing also needs pooling. So the listening connection sets `Multiplexing=false`, and the writer keeps the connection string of the stores. | The probe, and `WaitAsync_ConnectionStringWithMultiplexing_ListensWithAConnectionWithNoMultiplexing` |
| PgBouncer lists `LISTEN` as "Never" in transaction pooling and "Yes" in session pooling, and `NOTIFY` as "Yes" in both. It documents no error for a `LISTEN` in transaction pooling. So the listening connection must reach the server or a pooler in session mode, and the README of the package says so. | The PgBouncer documentation "Features", read on 2026-11-27 |
| With `Keepalive=1`, Npgsql sends one `Sync` message each second on a connection in `WaitAsync`, and the wait continues. A cancel of `WaitAsync` throws `OperationCanceledException`, and the connection stays open. So `Keepalive` gives a listening connection traffic, which keeps it open through a firewall that drops idle connections. The probe has no firewall. The XML documentation of Npgsql prefers `Keepalive` to `TcpKeepAliveTime`. Commit 8 gives the listening connection a `Keepalive` of 30 seconds when the connection string sets none. | The probe, and `Npgsql.xml` of the package |
| Against a TCP listener that closes each connection, `OpenAsync` throws an `NpgsqlException` with `IsTransient` true, with an inner `IOException` and `SocketException`, and the state is `Closed`. With the default SSL mode and GSS encryption mode, one open makes 3 TCP connections: 2 with an SSL request, then 1 with no SSL. With both modes `Disable`, it makes 1. So the unit tests compare the count of connections with the count after the first listen. | The probe, and the first run of the unit tests |
| A notification reaches the signal only through its listening connection, so a unit test can reach the payload rules only through a fake of the PostgreSQL wire protocol in the test process. The probe showed that such a fake works with Npgsql 10.0.4 and `Server Compatibility Mode=NoTypeLoading`. The owner: "Do not write fake wire protocols, if it requires a real connection, then it's an integration test." So the 5 payload rows stay in the integration project. | The probe, and the answer of the owner |
| `GetConnectionString()` of a context of `UseNpgsql(connectionString)` gives the input string with its password, so the signal connects with the credentials of the stores. `pg_notify` with a parameter runs through the extended protocol of Npgsql. | The probe |
| `coverage.ps1` counts `MsgHatch.Data.EFCore.PostgreSql`. The unit tests give the package 77.8 % of its lines, and `PostgreSqlDispatchSignal` 64.1 %. The lines with no unit test are the path after a connect: the `LISTEN`, the wait, the handler of a notification, and a write that succeeds. With the integration tests, the package has 98.6 % of its lines and 97.6 % of its branches, and the signal 97.7 % of its lines. | `pwsh ./coverage.ps1`, a run of the integration project with `--collect 'XPlat Code Coverage'`, and ReportGenerator |
| The new tests failed with a break of the code that they cover. Unit tests: 9 breaks of the signal (the guard and the parse of the connection string, the pause, the listen after the pause, one Warning for each outage, the error of a wait, the error of a cancel, the local notify, and the error of a failed write), 7 breaks of the setup method (the check with no EF Core stores, the check of the provider, the 2 poll rules, the name of the setup method, the connection string, and the signal type), and a changed README snippet. Integration tests: 11 breaks (the skip of the own sender, a payload with no separator, the topic rule, the channel name rule, the sender in the payload, multiplexing, the end of the waits at a break, the new token after a listen, the Information at a listen, the notify after the commit of the host, and the database of the signal). A README break with a trailing space did not fail, because the README check ignores it. | The break runs |
| The build of the solution with `--no-incremental` has no errors and no warnings. The 49 unit test projects pass 7,047 tests and skip 1, the path limit test of the named pipe signal. `MsgHatch.Data.EFCore.PostgreSql.Tests.Unit` passes 47 tests, 20 more than before. The line coverage is 95.8 %, and the branch coverage 92.9 %. | `dotnet build MsgHatch.slnx --no-incremental`, and `pwsh ./coverage.ps1` |
| `pwsh ./pack.ps1` passes with 42 packages of version 0.10.0. | `pwsh ./pack.ps1` |
| Through a TCP forwarder in the test process, a signal with no `Keepalive` in its connection string sends its first bytes after 30.2 seconds with no traffic, and a signal with `Keepalive=1` after about 1 second. 3 breaks failed the 2 tests: no default, a default that replaces the value of the connection string, and a default of 1 second. | `WaitAsync_ConnectionStringWithNoKeepalive_SendsAKeepaliveAfter30SecondsWithNoTraffic`, `WaitAsync_ConnectionStringWithAKeepalive_SendsTheKeepaliveOfTheConnectionString`, and the break runs |
| The owner asked: "write a local appsettings for rabbitmq pointing to this dev-rabbit container". So `tests/MsgHatch.Dispatch.RabbitMq.Tests.Integration/appsettings.Local.json`, which git ignores, has the URI of `dev-rabbit` on port 5672 with the default user. The 10 RabbitMQ integration tests pass, also the 2 tests of a lost connection through the moved forwarder. | The run of the integration project |
| The TRX logs of the 49 unit projects and of 8 integration projects (the EF Core base, SQL Server, PostgreSQL, and MySQL projects, the schema migrator, the 2 MongoDB projects, and the RabbitMQ signal) give 10,185 tests. One test takes more than 20 seconds: the test of the default keepalive, 30.2 seconds. The next longest test takes 9.9 seconds, a SQLite unit test with parallel writes. A search of the test code finds no other wait on purpose of more than 1 second of real time. `--filter "Category=Slow"` runs 1 test of the PostgreSQL integration project, and `--filter "Category!=Slow"` runs the other 719. | The TRX logs, the search, and the filtered runs |
| After commit 9, the build of the solution with `--no-incremental` has no errors and no warnings. The 49 unit test projects pass 7,047 tests and skip 1. The line coverage is 95.8 %, and the branch coverage 92.9 %. `pwsh ./pack.ps1` passes with 42 packages of version 0.10.0. The PostgreSQL integration project passes 720 tests. | `dotnet build MsgHatch.slnx --no-incremental`, `pwsh ./coverage.ps1`, `pwsh ./pack.ps1`, and the run of the integration project |
| The owner wrote during the phase: "You can run both unit and integration test projects for validating changes. We just separated them for the CICD pipeline use-cases." So the phase ran `MsgHatch.Data.EFCore.PostgreSql.Tests.Integration` on the PostgreSQL container of the owner, and read no settings file: 718 tests pass, 17 of them of the signal. | The run of the integration project |

Checks that the phase did not do:
- A listening connection through PgBouncer, and through a firewall that drops idle connections. The checked facts come from the documentation and from the traffic of the probe.
- The integration projects of the subscription EF Core stores, Wolverine, SES, Resend, and SNS, and `coverage.ps1 -IncludeIntegration`, because the SES and Resend projects send real emails, and the settings of the other projects were not checked. The phase changes no package that they test.
- A run on Linux before the push.

Commit 1 is `cc1dfba`, commit 2 `43bafb7`, commit 3 `ea112a9`, commit 4 `d36ea3b`, commit 5 `dcb2791`, commit 6 `ad7a907`, commit 7 `77f92d0`, commit 8 `006f476`, and commit 9 `2f72196`. The plans of phases 55 and 56 are in `04295e3`.

The implementation changed the plan in these points:
- Commit 1 is new. The unit tests of the PostgreSQL signal use the same TCP listeners as the unit tests of the RabbitMQ signal, and the test guide does not allow a copy. So the listeners move to `tests/Shared`, with a port in place of an AMQP address, and the commits of the plan become 2 to 6.
- `PostgreSqlDispatchSignal` is public, with a public constructor, as `MongoDbDispatchSignal` is (D303). So the tests of commit 2 build the signal before the setup method of commit 3 exists. The constructor opens no connection, and throws `ArgumentException` for a connection string that Npgsql does not read.
- The listening connection has no multiplexing, because Npgsql does not wait for notifications in that mode (checked facts).
- The 5 payload rows stay in the integration project (checked facts). Each row waits for the topic that its payload names, so a missing rule wakes the wait of its row.
- The unit tests also cover the guard of the constructor and a cancel while the signal connects. The setup tests also cover a second signal setup (D62), and the connection string of the signal with a TCP listener in the test process, with and without the inbox in the transaction of the host.
- The integration tests also cover a connection string with `Multiplexing=true`. Each test of the signal has its own empty database, because PostgreSQL gives a notification to each listener of the same database. The test of the commit of the host uses its own database `signal_host` of the migrations, so its inbox row does not reach the inbox contract tests of the database `host`. `MigratedStores.OfHost` gets the parameter `name` for it.
- The owner allowed the runs of the integration projects (checked facts), so the phase ran the PostgreSQL integration project itself.
- Commits 7 to 10 are new. After commit 6, the owner chose a default keepalive for the listening connection: "Yes, add a default". The default is 30 seconds, and a `Keepalive` of the connection string replaces it. D334 records it. The test of the default needs the bytes of the listening connection, so the TCP forwarder of the RabbitMQ integration tests moves to `tests/Shared`, as the listeners of commit 1 did.
- The owner then asked: "Mark those tests with a test category or tag "Slow" that intentionally wait and take more than 20 sec, so we'll be able to skip them in CI if we want to." D336 records the rule, and the measurement of the checked facts found one such test.
- The owner asked for the local settings of the RabbitMQ integration project on `dev-rabbit`, so the phase also ran that project.

Done when: the build has no errors and no warnings, all unit tests pass, `pwsh ./coverage.ps1` passes, `pwsh ./pack.ps1` passes with 42 packages of 0.10.0, and the PostgreSQL integration tests pass.

### Phase 58: Live traffic example

Goal: `ExampleApp` gets a continuous stream of simulated domain events in more than one tenant, and `AdminUiExample` shows the live traffic of one tenant or of one company. A tenant admin sees all traffic of the tenant. A company admin sees only the traffic of the company. A switch shows or hides the test traffic. The phase changes no library project, so no version goes up.

Starting point: the commits of phase 57, or of phase 56 while phase 57 waits. The phase changes no package, so its order with phase 57 does not matter.
- `ExampleApp` runs the scenario "Acme and Globex" of `docs/subscription-domain.md` with no tenant. Its only email client is `LogEmailClient`, which writes each email to the log and sends nothing. Its delivery endpoints need the role `DeliveryAdmin` (D165).
- `AdminUiExample` calls only `ExampleApp`, with the one token of its user secrets.
- The meter `MsgHatch` counts each message, but it has no tenant tag and no company tag (D133). So the live traffic cannot come from the meter, and the OTel collector cannot split it by tenant either.
- `IInboxDispatchStore` and `IOutboxDispatchStore` are public singletons with no tenant key. The inbox loop calls `CompleteAsync` or `FailAsync` one time for each try of a received message. The outbox loop calls `RecordTryAsync` one time for each try of an outgoing message, also for the outcomes `Suppressed` and `Expired`, and calls it one more time after an error of the store.
- `OutgoingMessage` has the tenant, the message type, the channel, the `DeliveryTarget`, and the flags. `ReceivedMessage` has the tenant, the message type, and the flags, but no company.

1. The traffic wrappers, in `examples/ExampleApp/Traffic` (D337):
   - `TrafficInboxDispatchStore : IInboxDispatchStore` and `TrafficOutboxDispatchStore : IOutboxDispatchStore`. Each member calls the inner store, and returns its result with no change. An exception of the inner store passes through.
   - After `CompleteAsync` returns no error, the wrapper adds one processed event to `TrafficCounter`: the tenant, the message type, and the test flag. After `FailAsync` returns no error, it adds one failed try of an event.
   - After `RecordTryAsync` returns no error, the wrapper adds one try: the tenant, the target, the message type, the channel, the outcome, and the test flag. So the second call of the loop after an error of the store counts the try only one time.
   - `TrafficCounter.Add` only adds 1 to a counter in memory with `Interlocked`. It never blocks, never calls a store, and never throws.
   - `AddTrafficStores()` replaces the last service descriptor of each interface with a factory that wraps the store of the original descriptor: its factory, its type, or its instance. It throws `InvalidOperationException` when no descriptor exists, so a wrong order of the setup fails at the start. `ExampleApplication.Build` calls it after `AddExampleMsgHatch`.
   - The logging wrappers of MsgHatch stay inside the traffic wrappers, so the log of each store call does not change.
2. The traffic stats, in `examples/ExampleApp/Traffic` (D338):
   - `TrafficStatsPublisher`, a hosted service, moves the counts of each second into a ring of 10 buckets, with `PeriodicTimer` on `TimeProvider`.
   - Each tenant has its own interval of 1 to 10 seconds, in memory. It starts at `DefaultInterval` of `TrafficStatsOptions`, section `TrafficStats`: 1 to 10 seconds, 5 seconds by default, with a source-generated validator. The API of item 3 changes it at run time. When the interval of a tenant ends, the publisher adds the last buckets of the tenant into one window. It sends the window to the group `SignalRGroups.ForTenant` of the tenant, and the rows of each company to the group `SignalRGroups.ForCompany` of that company, on `TrafficHub`. The groups of the two hubs do not mix.
   - The company of a row comes from its target. A company target gives that company. A user target gives the company of the user, from `UserProfile.Company` of the recipient directory of the tenant. The publisher reads the company of each user one time, and keeps it in memory. A tenant target and a user with no company give no company, so only the window of the tenant shows them.
   - The window of a company has no received rows: a received event has no company, and an event for users can concern more than one company.
   - The publisher also sends an empty window to each tenant and company that it saw since the start, so a page shows zero.
   - The contract, in `TrafficStats.cs`: `TrafficStats(string? Tenant, string? Company, DateTime WindowStartUtc, DateTime WindowEndUtc, int IntervalSeconds, IReadOnlyList<ReceivedTraffic> Received, IReadOnlyList<OutgoingTraffic> Outgoing)`, `ReceivedTraffic(string MessageType, bool Test, long Processed, long FailedTries)`, and `OutgoingTraffic(string MessageType, string Channel, string Outcome, bool Test, long Tries)`.
   - A test message gives rows with `Test` true. The publisher always sends them, and the page hides them by default.
   - The stats go only through `TrafficHub`. They are not MsgHatch messages, so they use no channel, never reach the email client, and do not count themselves.
   - The owner chose the direct hub over stats as internal MsgHatch messages through the inbox and the outbox. Such messages write rows at each interval for each tenant and company, also with no viewer, so the store load grows with the number of scopes. They also need an expiry, a purge, and a filter on the traffic page. A self-service subscription has no role rule that limits the stats to the admins, and the group of a company holds all its users.
   - The logs show no window. `TrafficLoggerExtensions` has the log events 9010 to 9019 of the range of `ExampleApp`, as source-generated `[LoggerMessage]` extension methods of `ILogger`: the start of the publisher with its default interval and the start of the simulator with its rate and tenants (`Information`), a change of an interval through the API with the tenant and the seconds (`Information`), and a failed send of a window or a failed company lookup (`Warning`). A window, a count, and a send that succeeds write no log record. The stats never pass a logging wrapper of MsgHatch, and `"Microsoft.AspNetCore": "Warning"` keeps the sends of SignalR out of the logs of both apps.
3. The hub and the interval API (D339):
   - Three roles, each from a token of `dotnet user-jwts create --project examples/ExampleApp`:
     - `DeliveryAdmin`, the operator: each tenant and each company, also the traffic with no tenant.
     - `TenantAdmin` with the claim `tenant`: all traffic of its tenant, or one company of it.
     - `CompanyAdmin` with the claims `tenant` and `company`: only its company.
   - `TrafficAccess.CanWatch(caller, tenant, company)` and `TrafficAccess.CanSetInterval(caller, tenant)` hold these rules, for the hub and the API. A company admin cannot set the interval.
   - `TrafficHub` at `/hubs/traffic` needs a signed-in caller. `GetScopes()` gives the tenants and companies that the caller may watch, from the ones that the publisher saw, and whether it may set the interval. `Watch(tenant, company)` leaves the previous traffic group of the connection, and joins the group of the scope. A scope outside the rights gives the error type `Forbidden`, and the connection keeps its previous group.
   - `GET /api/traffic/interval?tenant={tenant}` gives `{"seconds":5}`. `PUT` on the same route with `{"seconds":3}` gives 204. A value outside 1 to 10 gives 400 with the `errorType` `Validation`. A caller with no right gives 403. No `tenant` means the traffic with no tenant, for the operator only.
4. The traffic simulator, in `examples/ExampleApp/Traffic` (D340):
   - `TrafficSimulatorOptions`, section `TrafficSimulator`, with a source-generated validator:
     - `Enabled`: false by default.
     - `EventsPerSecond`: 0.1 to 100, 2 by default.
     - `Weights`: a weight for each message type A to F, by default A=5, B=1, C=2, D=2, E=1, F=1. At least one weight is more than 0, and each key is a registered message type.
     - `Tenants`: at least one valid `TenantId`, by default `north` and `south`.
     - `TestShare`: 0 to 100 percent of the events with `MessageFlags.Test`, 10 by default.
   - At its start, the simulator writes the scenario into each tenant of the list that has no user yet, with `ExampleStartup.SeedAsync` and the directory and the subscription commands of that tenant. A company id is unique only inside its tenant (D114), so Acme of `north` and Acme of `south` are two companies.
   - A tick of 100 ms adds `EventsPerSecond` × 0.1 to a fraction, and accepts the whole events. Each event gets a random tenant, a message type from the weights, and a scope from `ExampleScenario`: one company, or one or two users. The event goes to `INotificationService.AcceptAsync` in its own DI scope (D130).
   - The simulated events reach the channels of their subscriptions: the log email client, SignalR, and the local Wolverine queue. No real email goes out, and a test locks the email client of `ExampleApp` to `LogEmailClient`. A test event gets the default test delivery `Suppress`, so its tries have the outcome `Suppressed`.
   - The launch profile `Traffic` of `ExampleApp` sets `TrafficSimulator__Enabled=true`, and the log level `Warning` for `ExampleApp.Channels`. The normal start and the tests get no simulated traffic.
5. The live page in `AdminUiExample` (D341):
   - `LiveTrafficPage` at `/live-traffic`, with the menu link "Live traffic" after "Traffic". It uses `AdminListPage` for the same layout as the other pages.
   - New options: `AdminUiExample:ExampleAppAddress`, required, `http://127.0.0.1:5080/` in `appsettings.json`, and `AdminUiExample:TrafficToken`, optional, with `ApiToken` as the fallback. So the owner can watch as a tenant admin or a company admin, and keep the operator token for the other pages.
   - The page opens a server-side `HubConnection` with the token in `AccessTokenProvider`. The token stays on the server, so the browser needs no CORS and no token.
   - A select of the tenant and a select of the company, with "All companies" first, come from `GetScopes()`. Each change calls `Watch`. A company admin gets one fixed company.
   - A select of the interval, 1 to 10 seconds, calls the `PUT`. It is disabled when `GetScopes()` gives no right to set the interval.
   - The switch "Test traffic", off by default, shows or hides the rows with `Test` true, with no call to the server.
   - The table "Received" shows each message type with the processed events per second and the failed tries. Only the window of a tenant has it.
   - The table "Outgoing" shows each message type and channel, with one column for each outcome of the window, as tries per second.
   - A sparkline in inline SVG shows the total tries of the last 60 windows. The page uses no chart library.
   - `TrafficHistory` keeps the last 60 windows, applies the test switch, and computes the rates, so a unit test covers it with no browser.
   - `AdminUiExample.csproj` links `examples/ExampleApp/Traffic/TrafficStats.cs` with `<Compile Link>`, as the packages link `src/Shared`. No contracts project is necessary.
6. Describe the phase: D337 to D341 in the design, sections 4.24 and 5.1, the README of `ExampleApp` with a section "Live traffic" and the token commands of the three roles, the command of the profile `Traffic` in `AGENTS.md`, and the root `README.md`.

Checks before the code:
- Whether `UseSqliteStores` registers the two dispatch stores as descriptors with a factory and no key, and whether another registration resolves them before `AddTrafficStores` runs.
- Whether `RecordTryAsync` gets the tries of `Suppressed` and `Expired`, which do not call the transport.
- Whether the directory and `ISubscriptionCommands` resolve for `TenantKey.For("north")` in `ExampleApp`, as in `WolverineExample.Consumer`.
- Whether the JWT bearer handler of `ExampleApp` gives the role claims of `--role` and the claims `tenant` and `company` of `--claim`.
- Whether the .NET SignalR client of `AdminUiExample` sends the token in a header that the JWT bearer handler of `ExampleApp` reads with no query fallback.

Tests (each new test fails first):
- `tests/ExampleApp.Tests.Unit`:
  - `TrafficOutboxDispatchStoreUnitTests` and `TrafficInboxDispatchStoreUnitTests`: each member gives the result of a substitute store with no change. A success counts one, an error of the inner store counts nothing, and an exception passes through and counts nothing.
  - `AddTrafficStores`: the resolved stores wrap the SQLite stores. With no store registered, the setup throws `InvalidOperationException`.
  - `TrafficStatsPublisherUnitTests`, with `FakeTimeProvider` and a substitute of the hub clients:
    - 5 seconds of counts give one window with their sum, and the next window is empty and still sent.
    - Each tenant group gets only the rows of its tenant.
    - The group of Acme of `north` gets the rows of the company target Acme and of the users of Acme. It gets no rows of Globex, of a tenant target, of a user with no company, or of Acme of `south`.
    - A change of the interval of `north` to 2 seconds ends the next window of `north` after 2 seconds, and does not change `south`.
    - A test event gives rows with `Test` true.
  - `TrafficAccessUnitTests`: each of the three roles with its own tenant or company, another tenant, another company, and no role.
  - The options of the publisher: a `DefaultInterval` of 0 or 11 seconds fails, and the first window of a tenant uses `DefaultInterval`.
  - The logs of the publisher, with `FakeLogger` at the level `Trace`: three windows with traffic give no log record. A send that throws gives one `Warning` with the event id of a failed send, and the next window goes out.
  - The options of the simulator: a rate of 0 or 101, all weights at 0, an unknown message type, no tenant, and a test share of 101 each fail.
  - The pick of the message type from the weights, with the edge values of the random number.
  - The app on the test server: 1 second at a rate of 5 gives 5 received events, and the scenario is in `north` and in `south`. `Enabled` false gives no event.
  - The hub with SignalR test clients: a company admin of Acme of `north` gets `Forbidden` for Globex and for `south`, and gets only the rows of Acme. A tenant admin of `north` gets `Forbidden` for `south`. The operator can watch each scope.
  - The interval API: 0 and 11 give 400 `Validation`. 3 gives 204, and the next window has `IntervalSeconds` 3. A company admin gets 403. No token gives 401.
  - The email client that `ExampleApplication.Build` registers is `LogEmailClient`.
- `tests/AdminUiExample.Tests.Unit`:
  - `TrafficHistory`: it keeps 60 windows and drops the oldest one, hides the test rows while the switch is off, and gives the tries divided by the interval.
  - The options: no `ExampleAppAddress` fails at the start, and no `TrafficToken` gives `ApiToken`.
  - The menu has "Live traffic" after "Traffic".

Check for the owner: start both apps with the profile `Traffic`. Watch `north`, then Acme of `north`, then `south`. Turn the test traffic on and off. Set the interval to 1 and to 10 seconds. Then put a token of a company admin into `TrafficToken`: the page shows only its company, and the interval select is disabled.

Commits:
1. "Plan phase 58: live traffic example"
2. "Add the traffic wrappers of the dispatch stores to ExampleApp"
3. "Add the traffic stats publisher, its hub, and the interval API"
4. "Add the traffic simulator with the tenants north and south"
5. "Add the live traffic page to AdminUiExample"
6. "Describe the live traffic example in the READMEs and the design"
7. "Record the commits and the checked facts of phase 58 in the plan"
8. "Record phase 58 as done in README and AGENTS.md"

Commit 1 holds the plan of this phase and D337 to D341.

The plan of this phase is in commit 1 (`c770d3a`). Commit 2 holds item 1 (`fff9f6f`), commit 3 items 2 and 3 (`da70819`), commit 4 item 4 (`917e7d1`), commit 5 item 5 (`acec9e8`), and commit 6 item 6 (`a6dabbb`). Two commits of the owner's requests came between commit 1 and commit 2: "Correct the versions of phases 55 and 56 in README" (`1a3e6e2`) and "Draw the message flow in docs/architecture.md" (`86c6d7d`).

Checked facts (2026-11-30), on Windows 11 build 26300 with the .NET SDK 10:

| Fact | Source |
|---|---|
| `UseSqliteStores` registers each dispatch store through `UseInboxDispatchStore` and `UseOutboxDispatchStore`, as a singleton descriptor with a factory and no key. Nothing resolves them before `AddTrafficStores`. | `SqliteStoreExtensions`, `MsgHatchBuilder.AddInboxDispatchStore` |
| The outbox loop records the tries `Suppressed` and `Expired` with `RecordTryAsync` through the path of `NoSendTry`, with no call of the transport. It calls `RecordTryAsync` one more time after an error of the store. | `OutboxChannelWork` |
| The keyed directory and `ISubscriptionCommands` resolve for `TenantKey.For("north")`, so the simulator writes the scenario into each tenant. | The seed tests of `TrafficSimulatorUnitTests` |
| The JWT bearer handler of `ExampleApp` gives the claims `role`, `tenant`, and `company` of a token in the form of `dotnet user-jwts create --role ... --claim tenant=north`. `dotnet user-jwts create --help` describes `--claim` in the format `name=value`. | The hub and API tests, `dotnet user-jwts create --help` |
| The .NET SignalR client sends the token in the header `Authorization`, which the JWT bearer handler of `ExampleApp` reads with no query fallback. The tests send it in the same way through `WebSocketClient.ConfigureRequest`. | `TrafficHubClient`, the run of both apps |
| A break of each rule makes its new test fail: the count after an error of the outbox store, a complete counted as a failed try, no outbox wrapper, the test flag of a received count, the company filter of a company group, the countdown of a new interval, the company claim of a company admin, the range of the interval API, a log record for each window, the seed of each start, the part of an event, the test share, the order of the parts of the weights, a start with `Enabled` false, all weights at 0, no traffic wrappers in `ExampleApplication.Build`, the scope with no tenant first, 61 windows in the history, the test rows with the switch off, a rate with no interval, the API token in place of the traffic token, and no menu link. | Break runs |
| A tuple that holds a list compares the list by reference in `Assert.Equal`. So each list gets its own assert. | The first runs of the wrapper and publisher tests |
| A run of both apps with the profile `Traffic` in the browser pane of the desktop app: the page showed the received and the outgoing rows of `north`, the interval 1 s with a window of 1 s and the sparkline, and the company 100 with only outgoing rows and a test row `Suppressed` while the switch was on. The browser console showed no error. The log of `ExampleApp` showed no warning and no error, only the start events 9010 and 9011. | The browser pane, `dotnet run --launch-profile Traffic` |
| The three Mermaid blocks of `docs/architecture.md` render with Mermaid 11.4.1, with 11, 7, and 7 nodes. | A check page in the browser pane |
| The build of the solution has no errors and no warnings. The 49 unit test projects pass 7,174 tests and skip 1, the path limit test of the named pipe signal. `ExampleApp.Tests.Unit` has 156 tests and `AdminUiExample.Tests.Unit` 38. The line coverage is 95.8 %, and the coverage counts only the assemblies `MsgHatch.*`, so the examples do not change it. `pwsh ./pack.ps1` passes with 42 packages of version 0.10.0, because the phase changes no package. | `dotnet build MsgHatch.slnx`, `pwsh ./coverage.ps1`, `pwsh ./pack.ps1` |

The implementation changed the plan in these points:
- The default interval is the whole number `TrafficStatsOptions.DefaultIntervalSeconds`, not a `TimeSpan`, because an interval has whole seconds.
- `TrafficStats.cs` also holds `TrafficScope`, `TrafficInterval`, and `TrafficNames` with the routes, the hub methods, the error type `Forbidden`, and the limits 1 and 10, so the page uses the same values.
- `Watch` gives null, `ValidationFailed`, or `Forbidden`, and adds the watched scope to the publisher, so a scope gets windows before its first traffic. `GetScopes` also adds the scope of the claims of the caller. The hub lists the traffic with no tenant last, so the page starts on a tenant (the browser check).
- The simulator counts the due events from the time since the last tick, not from the number of ticks. `PeriodicTimer` gives one tick for each wait, so a slow tick or a move of the fake clock by one second still gives the right count. An empty list `Tenants` means `north` and `south`, because the configuration binder adds to a list that a default fills.
- `PickType`, `SeedTenantsAsync`, and `TickAsync` of the simulator and `TickAsync` of the publisher are public, so a test drives them after a move of the fake clock.
- The log event 9015 `SimulatedEventFailed` reports an event that the inbox did not accept.
- The token helper of the web app tests moves to `TestTypes/ExampleTokens`, for `ExampleApplicationUnitTests` and the traffic tests.
- The test of the email client is the test `Build_FirstStart_SendsTheEmailsOfTheSubscriptionExampleAndOfThePasswordReset`, which waits for the event 9000 of `LogEmailClient`. Another email client fails it, so the phase adds no test of its own.
- The hub tests got a test of the whole chain: with the simulator on, an operator who watches `north` gets a window with processed events and tries `Succeeded`.
- The test of the next window after a `PUT` uses 2 seconds, so the test waits less.

Checks that the phase did not do:
- A test of the page `LiveTrafficPage` with a hub connection. `TrafficHistory`, `TrafficApi`, the options, and the menu have unit tests, and the run in the browser pane covered the page.
- The owner check with a token of a company admin in `TrafficToken`. The hub and API tests cover the rules of each role.

Done when: the build has no errors and no warnings, all unit tests pass, `pwsh ./coverage.ps1` passes, `pwsh ./pack.ps1` passes with 42 packages of the current version, and the check of the owner shows the traffic of each scope with no rows of another scope.

After the tag `phase-58`, the owner changed the live traffic in these commits: a launch profile of Visual Studio with traffic (`377527a`), stacked bars with the test traffic in orange (`6495a60`), bars with the width of their interval and a tooltip (`fa598e6`), closed seconds with a backfill, a counter with no allocation for each count, and bars of the interval of the page with a y-axis and a time axis (`8524b7d`, `282a9d9`), and the select of the simulated events of each second for `DeliveryAdmin` (D340). The commits after the tag also add the FusionCache log filter of `ExampleApp` with a section "Logging" in the README of `MsgHatch.Subscriptions.Caching.FusionCache`, and the busy wait of the SQLite stores with `PRAGMA busy_timeout`, version 0.10.1 (D342).

### Phase 59: Traffic monitoring in the library

Goal: the live traffic of the example becomes a feature of the library. A host turns it on with one setup call, maps one SignalR hub, and the core admin UI shows the live traffic of a tenant or of one company, in process or through the API client. The counts, the closed seconds, the backfill, and the bars stay as phase 58 and its later commits built them. No count allocates in the steady state.

Starting point: the commits of phase 58 and the commits after it:
- `ExampleApp` holds `TrafficCounter`, the two traffic wrappers of the dispatch stores, `TrafficStatsPublisher`, `TrafficHub`, `TrafficAccess`, and the contract `TrafficStats.cs`. `AdminUiExample` holds `LiveTrafficPage` and `TrafficHistory`.
- The example measured 54 bytes for each idle tenant-second and 619 bytes for each busy tenant-second of history, and 0 bytes for each count.
- The core registers no hosted service: a host runs `IInboxProcessor.RunAsync` and `IOutboxDispatcher.RunAsync` in its own worker (D101).
- The core packages never reference `MsgHatch.Subscriptions`, so the core cannot read the company of a user.
- An admin page resolves only the query interfaces of `TenantKey.None` (D249). `MsgHatch.Api.Client`, `MsgHatch.Api.Contracts`, and `MsgHatch.AdminUI` are AOT-compatible (D237).
- Section 7 of the design puts "a time series of the traffic" out of scope.

1. The core, in `MsgHatch.Domain`, namespace `MsgHatch.Domain.Traffic` (D343):
   - `MsgHatchBuilder.UseTrafficMonitoring()` turns the feature on. `TrafficOptions`, with the key `Traffic` under the root of `AddMsgHatch` (D328, D329), has `HistorySeconds`, 60 to 3600 and 600 by default, with a source-generated validator.
   - The counter of phase 58, internal: 16 buckets by the second modulo 16, a counter for each active key, and a bit test of the flags. Its keys hold no address, no payload, and no rendered text.
   - The two traffic wrappers, internal. The setup of each dispatch store wraps the store when the feature is on, outside the logging wrapper, so the order of the setup calls does not matter. The async members use the pooling builder.
   - `ITrafficMonitor.RunAsync(ct)` closes each second two seconds after its start, and keeps the closed seconds of each tenant. A host runs it in its worker, next to the dispatch loops, as the example does.
   - `ITrafficQueries` (D344): `GetScopesAsync()` gives the tenants and companies that the monitor saw. `WatchAsync(tenant, company, ct)` gives an `IAsyncEnumerable<TrafficSecond>`: first the kept seconds of the scope, then each closed second, until the caller cancels. Each watch has a bounded channel that drops its oldest second when the reader is slow, so a slow reader never holds the monitor. `AddMsgHatch` registers it as a default tenant service with its logging wrapper (D289).
   - `ITrafficScopeResolver` (D345) gives the company of a `DeliveryTarget`. The default gives the company of a company target, and no company for a user target or a tenant target.
2. The company of a user, in `MsgHatch.Subscriptions` (D345): `UseSubscriptions()` registers a resolver that reads the company of a user from the recipient directory of the tenant, one time for each user, as the example does.
3. The hub, in `MsgHatch.AspNetCore` (D346):
   - `MapMsgHatchTraffic(pattern, configure)` maps `TrafficHub`. The hub has `GetScopes()`, and the streaming method `Watch(tenant, company)`, which streams the seconds of `ITrafficQueries.WatchAsync`. A SignalR stream replaces the groups of the example, so the hub keeps no state of a watcher.
   - `TrafficHubOptions.CanWatch` is a function of the caller, the tenant, and the company. With no function, each watch fails with `Forbidden`, so a host must state its rules. The error of a stream is a `HubException` with the name of the error type.
   - The host adds its own authorization to the route, as for the other routes of the package.
4. The contracts and the client (D347):
   - `MsgHatch.Api.Contracts` gets `TrafficSecond`, `ReceivedTraffic`, `OutgoingTraffic`, and `TrafficScope`, with their source-generated JSON, and the route of the hub in `src/Shared`.
   - `MsgHatch.Api.Client` gets `UseTrafficApiClient()`, with the options `BaseAddress`, `HubPath`, and a token provider. It implements `ITrafficQueries` with the SignalR client and its stream, and reconnects with a new watch, so the kept seconds fill the gap of the disconnect.
5. The page, in `MsgHatch.AdminUI` (D348): `LiveTrafficPage` at `/msghatch/live-traffic` (`DeliveryAdminRoutes.LiveTraffic`), with `TrafficHistory`, the stacked bars, the y-axis, the time axis, the tooltips, the test switch, and the selects of the scope and the interval. It resolves only `ITrafficQueries` of `TenantKey.None`, sets no render mode, uses the CSS classes and the color variables of Bootstrap, and keeps its own styles in the isolated CSS of the package. The orange of the test tries stays the one literal color, with its reason.
6. The examples (D349): `ExampleApp` keeps `TrafficSimulator`, `TrafficAccess`, and a small hub of the simulator with `GetSimulator` and `SetEventsPerSecond`, because the hub of the library knows no simulator. `AdminUiExample` keeps the select of the simulated events on a small page of its own. `ExampleApp` calls `UseTrafficMonitoring()`, runs the monitor in `MsgHatchWorker`, and maps the hub with `CanWatch = TrafficAccess.CanWatch`. `AdminUiExample` calls `UseTrafficApiClient()` with `TrafficToken`, and shows the page of the admin UI. The traffic code of phase 58 in the examples goes away.
7. More than one process (D350): the monitor counts the traffic of its own process. A host that runs the inbox and the outbox in different processes (D101) watches each process on its own. The section "Later phases" gets the aggregation of more than one process.
8. Section 7 of the design loses "a time series of the traffic", because the monitor keeps one in memory. The traffic page of the stores (D298) stays as it is.
9. Performance (section 4.11): a benchmark of one count in `MsgHatch.Domain.Tests.Performance`, with its time and 0 bytes, and the memory of the history: the bytes of an idle and of a busy tenant-second.
10. `VersionPrefix` raises the minor to 0.11.0, because the phase adds a feature with no breaking change. Phase 59 comes before phase 57, so 1.0.0 has the feature. The READMEs of `MsgHatch.Domain`, `MsgHatch.Subscriptions`, `MsgHatch.AspNetCore`, `MsgHatch.Api.Contracts`, `MsgHatch.Api.Client`, and `MsgHatch.AdminUI` get the setup, the options, a tested example, and the version entry.
11. Describe the phase: D343 to D350, a section "Traffic monitoring" in chapter 4 of the design, `docs/architecture.md`, the README of `ExampleApp`, the root `README.md`, and `AGENTS.md`.

Decisions of the owner:
1. The order with phase 57: decided. The owner: "do it before 1.0". So the phase comes before phase 57, as 0.11.0.
2. The stream of the hub: decided. A SignalR stream for each watch, so the hub keeps no groups and no watcher state, and the backfill and the live seconds come in one ordered sequence. The owner: "go with the recommendations".
3. More than one process: decided. One process in this phase, and the aggregation in a later phase, with the closed seconds sent between the processes, for example through a transport of the dispatch signal. The owner: "go with the recommendations".
4. The default access: decided. No watch until the host sets `CanWatch`. The owner: "ok".

Checks before the code:
- Whether the .NET SignalR client of version 10 keeps `MsgHatch.Api.Client` free of trim and AOT warnings, with a stream of a source-generated JSON type. If it does not, the client goes into a new package outside the API boundary, for example `MsgHatch.Api.Client.Traffic`.
- Whether a SignalR stream of `IAsyncEnumerable<T>` with a source-generated JSON type works on the hub of `MsgHatch.AspNetCore`, with the JSON protocol options of the host.
- Whether the bounded channel with `BoundedChannelFullMode.DropOldest` keeps the count at 0 bytes of allocation for each count, because the counter does not touch it.
- Whether an isolated CSS file of a Razor class library reaches a host that loads `{Assembly}.styles.css`, as `AdminUiExample` does.

Tests (each new test fails first):
- `tests/MsgHatch.Domain.Tests.Unit`: the counter (the second of each count, the reset, 0 bytes for each count), the wrappers (the result of the inner store, a count after a success, none after an error, the same behavior with logging off), the monitor (the closed seconds, the backfill, the history limit, the catch-up limit, a slow reader that drops its oldest second, the end of a watch at a cancel), the default scope resolver, and the options.
- `tests/MsgHatch.Subscriptions.Tests.Unit`: the resolver reads the company of a user one time, and a directory error gives no company and one Warning.
- `tests/MsgHatch.AspNetCore.Tests.Unit`: the hub on a test server with SignalR clients: the stream with the backfill, `Forbidden` with no `CanWatch` and outside the rules, `ValidationFailed`, and 401 with no token.
- `tests/MsgHatch.Api.Client.Tests.Unit`: the client against the hub on a test server, a reconnect with a new watch, and the token provider.
- `tests/MsgHatch.AdminUI.Tests.Unit`: `TrafficHistory` (the grouping, the partial bar, the axes, the tooltips, the test switch), and the page with bUnit and a substitute of `ITrafficQueries`.
- `tests/ExampleApp.Tests.Unit` and `tests/AdminUiExample.Tests.Unit`: the simulator, the access rules, the wiring of the hub, and the menu. The tests of the moved parts move with them.
- The README tests of each changed package.

Check for the owner: start both apps with the traffic profile, watch `north`, then Acme of `north`, change the interval, turn the test traffic on and off, and restart `ExampleApp` while the page is open: the page reconnects, and the chart has no gap after the restart except the seconds while no process ran.

Commits:
1. "Add D343 to D350 of the traffic monitoring to the design"
2. "Count the traffic of the dispatch stores in the core"
3. "Close the seconds of the traffic and stream them through ITrafficQueries"
4. "Read the company of a user for the traffic in MsgHatch.Subscriptions"
5. "Map the traffic hub in MsgHatch.AspNetCore"
6. "Add the traffic contracts and the traffic client"
7. "Add the live traffic page to the core admin UI"
8. "Move the examples to the traffic monitoring of the library"
9. "Measure the cost of a count and of the history"
10. "Describe the traffic monitoring in the READMEs and the design"
11. "Record the commits and the checked facts of phase 59 in the plan"
12. "Record phase 59 as done in README and AGENTS.md"

The plan of phase 59 is in its own commit before commit 1, as the plan of phase 57 is. Commit 1 adds D343 to D350 to the design.

Done when: the build has no errors and no warnings, all unit tests pass, `pwsh ./coverage.ps1` passes, `pwsh ./pack.ps1` passes with 42 packages of the new version, the benchmark of one count shows 0 bytes, and the check of the owner shows the live traffic of each scope through the admin UI package.

The plan of this phase is in its own commit (`a3ff790`). Commit 1 holds D343 to D350 (`de24663`), commit 2 item 1 with the counter and the wrappers (`5d79486`), commit 3 item 1 with the monitor and `ITrafficQueries` (`f3f64eb`), commit 4 item 2 (`c38f00f`), commit 5 item 3 (`026682f`), commit 6 item 4 (`6e141ad`), commit 7 item 5 (`a0658ea`), commit 8 items 6 and 7 (`28e594e`), commit 9 item 9 (`8475f4c`), and commit 10 items 8, 10, and 11 (`e74d8fd`).

Checked facts (2026-12-01), on Windows 11 build 26300 with the .NET SDK 10.0.404:

| Fact | Source |
|---|---|
| `Microsoft.AspNetCore.SignalR.Client` 10.0.15 keeps `MsgHatch.Api.Client` free of trim and AOT warnings with `AddJsonProtocol`, a source-generated context first in `TypeInfoResolverChain`, `InvokeAsync<T>`, and `StreamAsync<T>` of a record. A break with `Activator.CreateInstance(Type.GetType(...))` gave IL2057, so the analyzer ran. A `Func<Task<string?>>` property of an options class with `BindConfiguration` gives no warning. So the package `MsgHatch.Api.Client.Traffic` is not necessary. | A probe in the client package, and the build of the client |
| A hub method `IAsyncEnumerable<T>` of a record streams on a test server with the default JSON protocol options of the host and with the source-generated context first. Long polling with `HttpMessageHandlerFactory` of the test server sends the token of `AccessTokenProvider` in the header `Authorization`. | A probe hub, and the hub and client tests |
| A `HubException` in a stream method gives the client a `HubException` with the message "An error occurred on the server while streaming results. HubException: Forbidden", so the client reads the error type after `HubException: `. | The probe hub |
| A hub reads the metadata of the endpoint of its own mapping with long polling and server-sent events, and two mappings of one hub type give their own metadata. So `TrafficHubOptions` go to the hub as metadata of the endpoint. | A probe hub with two mappings |
| The bounded channel of a watch does not change the bytes of a count: with a watch open, 10,000 counted calls allocate less than one byte more for each call than 10,000 calls that count nothing. The benchmark of one count shows 0 B for 536,870,912 operations, and 48.9 ns. | The allocation tests of `TrafficMonitorUnitTests`, `TrafficPerfTests` |
| A Debug build makes the state machine of an async method a class, so one call of the traffic wrapper allocates 112 B (`CompleteAsync`) or 128 B (`RecordTryAsync`). The allocation tests therefore compare the calls that count with the calls that count nothing. | The first run of the allocation tests |
| The history keeps 53 B for an idle tenant-second and 453 B for a busy tenant-second with 2 received rows and 6 outgoing rows, after a full collection, for 600 closed seconds of 20 tenants. | `dotnet run -c Release --project tests/MsgHatch.Domain.Tests.Performance -- --traffic-history`, three runs |
| The isolated CSS of `LiveTrafficPage` reaches the host: `AdminUiExample.styles.css` imports `_content/MsgHatch.AdminUI/MsgHatch.AdminUI.7cfomyf8lt.bundle.scp.css`, which has the rule `.live-chart[b-pzju8cappt]`. | The build output of `AdminUiExample` and `MsgHatch.AdminUI` |
| The three Mermaid blocks of `docs/architecture.md` render with Mermaid 11.4.1, with 11, 7, and 8 nodes and no error. | A check page in the browser pane |
| Under the load of the whole test project, a render of bUnit after an event of `Change` can come after the next line of the test. So the page tests wait for each render with `WaitForAssertion`. | A failure of 1 in 4 runs of `MsgHatch.AdminUI.Tests.Unit`, then 12 runs with no failure |
| In `AdminUiExample`, a configure step of `TrafficApiClientOptions` that read `AdminUiExampleOptions` at the start failed the validation two times with no `ApiToken`. So the base address of the client comes from `MsgHatch:TrafficApiClient` in `appsettings.json`, and the token provider reads the options only when it runs. | The test `Start_NoApiToken_StopsTheStartWithAnOptionsError` |
| A break of each rule makes its new test fail: the result of each member of both wrappers, the range of the options, a count after an error of the store, a failed try counted as processed, the company filter, the kept history, the catch-up limit, the drop of the oldest second, the end at a cancel, the order of the scopes, the rule of the ids, the log of each closed second, the backfill, the test flag, the second of a count, the tenant filter, the end log of a watch, the queries with no monitoring, the selection of `UseTrafficQueries`, the cache of a user, the log and the cache of a directory error, a directory that throws, a host with no directory, the company of a company target, the order of the setup calls, the check of `CanWatch`, the order of the checks, the end of a stream at an error, a transient error, the scopes of each role, the authorization of the hub, the JSON of the outcome, the rule check of the client, the mapping of 401, of a hub error, and of a refused connection, the token provider, the skip of a second given before, the outage item, the first retry delay, the options of the client, the cancel of a watch of the page, an error of the watch and of the scopes, a company admin on the page, the switch and the interval of the page, the capacity and the clear of the history, the monitor of the worker, the authorization and the rules of the example hub, the rate of the simulator hub, and the menu and the token of `AdminUiExample`. | Break runs in batches, also of 30 seconds of hang guard where a break stopped a stream |
| The build of the solution has no errors and no warnings, also with `--no-incremental`. The 49 unit test projects pass 7,258 tests and skip 1, the path limit test of the named pipe signal. The line coverage is 95.8 %. `pwsh ./pack.ps1` passes with 42 packages of version 0.11.0. | `dotnet build MsgHatch.slnx`, `pwsh ./coverage.ps1`, `pwsh ./pack.ps1` |

The implementation changed the plan in these points:
- The owner chose `Errors.Rejected` in place of an error type `Forbidden`, and the items `ErrorOr<TrafficSecond>` in place of `TrafficSecond` (D344, D346).
- The records `TrafficSecond`, `ReceivedTraffic`, `OutgoingTraffic`, and `TrafficScope` are domain types of `MsgHatch.Domain.Traffic`, because `ITrafficQueries` gives them. The contracts package has their JSON context `TrafficHubJson`, as it has the JSON of the domain type `DeliveryActionResult`.
- The public `TrafficRules.CheckScope` holds the rule of the ids for the monitor, the hub, and the client (D234).
- `ITrafficQueries` is a singleton tenant service, not a scoped one, because the monitor and the connections of the client belong to the process. With no `UseTrafficMonitoring`, the in-process queries give `ValidationFailed`.
- `TrafficHubOptions` are metadata of the endpoint of `MapMsgHatchTraffic`, so each mapping has its own rules. The hub has the default path `/hubs/traffic`, the path of the example.
- The hub lists only the scopes that the monitor saw or that a watch named, and not the scope of the claims of the caller, as the example did. A company of a company admin shows after its first traffic.
- The client uses one connection for each call of `GetScopesAsync` and for each watch, and has the parameter `configureConnection`, for example for the transports of a test server.
- The resolver of `MsgHatch.Subscriptions` also turns an exception of the directory into no company and one `Warning`, so a directory never stops the monitor.
- The page keeps at most 600 seconds, the seconds of 60 bars of 10 seconds, in place of the `HistorySeconds` of the server, and starts its watch after its first render, so a prerender starts no watch.
- The page Simulator of `AdminUiExample` is at `/simulator`, and the hub of the simulator gives `Rejected` in place of `Forbidden`.
- The client tests reference `MsgHatch.AspNetCore.Tests.Unit` for the test host of the hub, which also signs in a bearer token.
- The memory of the history is a probe with the argument `--traffic-history`, because BenchmarkDotNet counts allocated bytes and not kept bytes.

Checks that the phase did not do:
- The check of the owner with both apps and the profile `Traffic`, also the restart of `ExampleApp` while the page is open. The owner runs both apps in the main checkout, and the hub, client, and page tests cover each part.
- `pwsh ./coverage.ps1 -IncludeIntegration`, because it sends real emails.
- A test of the removal of an idle key from a reused bucket of the counter. It changes only the memory, and a closed second shows no difference, so the lines stay with no test.

### Phase 60: Fixes of the pre-publish review

Goal: the defects that the pre-publish review of 2026-12-01 found as blockers are fixed before the first publish to nuget.org. A host can no longer read the subscriptions of another tenant through a tenant id of dots, lose a message through a failed rename, stop the outbox of a channel through one exception, route with a changed subscription from a distributed cache, open the routes of the administrators to the end users, or reach an admin page through a navigation in the circuit. A Liquid render has a limit of its output, and the trust in template authors is a documented decision (D357 to D361).

Starting point: the commits of phase 59 at the version 0.11.0, the plan of phases 61 and 62 with the decisions D351 to D356, and the review report `artifacts/review/pre-publish-review.md`, which git ignores. So the decisions of this phase start at D357.

1. Dots in file names (D359): `FileNames.Escape` of `src/Shared` escapes each `.` as `%2E`. `ScopeFolders.FolderOf` takes the rule from it. The READMEs of `MsgHatch.Data.FileSystem`, `MsgHatch.Data.Sqlite`, `MsgHatch.Subscriptions.Data.FileSystem`, `MsgHatch.Subscriptions.Data.Sqlite`, and `MsgHatch.Templates`, and `docs/stores.md`, get the rule.
2. A failed add of a file store: `MessageFiles.Add` deletes the marker and the temporary file when the rename fails, so the next add stores the message.
3. The claim loop (section 4.12): `DispatchLoop` catches an exception of a claim round, logs the event 1404 `ClaimRoundFailed`, waits the poll delay, and claims again. Its work queue completes in a `finally` block.
4. The default JSON of the cached subscriptions (D360): `HybridCacheSubscriptionEntry` gets the converter `NoDefaultJsonOfTheEntry`. The FusionCache backend skips the distributed level. `tests/Shared/SharedDistributedCache.cs` is a distributed cache in memory for both cache test projects.
5. The `/me` routes (D357): `MapMsgHatchSubscriptions(prefix)` and `MapMsgHatchMySubscriptions(configure, prefix)`, with `MySubscriptionEndpointOptions`. `ExampleApp` maps both groups with its policy of before.
6. The admin pages (D358): `AdminUIPolicy.Name` in `MsgHatch.AdminUI`, and `[Authorize(Policy = AdminUIPolicy.Name)]` in the `_Imports.razor` of the three page packages. `AdminUiExample` registers the policy, which admits each caller, and routes with `AuthorizeRouteView`.
7. The output of a Liquid render (D361): a render whose output is longer than 1,000,000 characters gives `Errors.TemplateInvalid`. The README of `MsgHatch.Templates.Liquid` says that a template author is trusted as an operator of the host, and section 7 of the design puts the other limits of memory out of scope.
8. The version 0.12.0, because items 1, 5, and 6 are breaking changes before 1.0, with an entry in the version history of each of the 13 changed packages.

Tests, each one failed first:
- `FileSystemSubscriptionStoreUnitTests`: the tenants `..` and `.` find no subscription of another tenant, and the tenant `..` with the user `bob.` stores under `tenants/%2E%2E/B/user/bob%2E`.
- `SqliteStoreExtensionsUnitTests.Tenants`: the tenants `..` and `acme.` give `msghatch-%2E%2E.db` and `msghatch-acme%2E.db`.
- `FileSystemInboxStoreUnitTests`: the tenants `acme` and `acme.` with one message id store two messages (it fails before the fix only on Windows), and an add after a failed rename stores the message.
- `OutboxDispatcherUnitTests.ChannelDown`: a health check that throws one time gives the log event 1404, and the loop claims again after the poll delay.
- `HybridCacheSubscriptionBackendUnitTests` and `FusionCacheSubscriptionBackendUnitTests`: a second instance on a shared distributed cache reads a miss, not a user opt-out with the default level.
- `ReadmeUnitTests` of `MsgHatch.Subscriptions.AspNetCore`: with the setup of the README, the `/me` routes have only the default policy, and the other routes have `SubscriptionAdmin`.
- `AuthorizationUnitTests` of the three page packages: each routable page requires the policy `MsgHatchAdmin`.
- `LiquidTemplateEngineUnitTests`: a render with an output of 1,000,001 characters gives `TemplateInvalid`, and an output of 1,000,000 characters renders.

Commits, one for each concern, with its tests and its README entries:
1. Add D357 to D361 of the pre-publish fixes to the design
2. Escape dots in the file names of ids (D359)
3. Delete the marker of a failed add of a message file
4. Keep the claim loop alive after an exception of a claim round
5. Keep the default JSON out of the subscription caches (D360)
6. Map the /me routes of the subscriptions as their own group (D357)
7. Require the admin policy on each admin page (D358)
8. Limit the output of a Liquid render (D361)
9. Raise the version to 0.12.0
10. Record the commits and the checked facts of phase 60 in the plan
11. Record phase 60 as done in README and AGENTS.md, with its lessons

Checked facts of the phase:

| Fact | Source |
|---|---|
| `[Uri]::EscapeDataString('..')` gives `..`, and `Path.GetFullPath` resolves `tenants\..\x.json` to the parent folder and `tenants\acme.\x.json` to `tenants\acme\x.json` on Windows. | PowerShell 7 |
| The default JSON of HybridCache writes a user opt-out and reads it back with `Level = Default`, `User = null`, and a message type with no name. | A probe with two HybridCache instances on one distributed cache |
| HybridCache uses no `MemoryDistributedCache` as its second level, so a test of a second level needs another distributed cache. | The same probe, first with `MemoryDistributedCache` |
| `HybridCache.SetAsync` serializes each value, also with no distributed cache, and caches nothing when the serializer throws. A converter that throws therefore turned off the cache of a host with only memory. | The probe with no second level, and the first run of the cache tests |
| A Fluid range such as `(1..10000000)` makes each number in memory: `{{ (1..10000000) \| size }}` allocates about 400 MB. | A probe on Fluid.Core 2.41.2 |
| `WebApplication` adds the authorization middleware by itself when the authorization services exist, so a break run that removes `UseAuthorization` changes nothing. A policy that refuses each caller makes 8 page tests of `AdminUiExample` fail. | The break runs of item 6 |
| Each new test failed before its fix for the reason of its defect: for example a tenant `..` that read the subscriptions of the tenant `t2`, an add after a failed rename that claimed no message, a claim loop that ended with the exception of the health check, and an output of 1,001,000 characters. | The runs before each fix |
| The build of the solution has no errors and no warnings, also with `--no-incremental`. The 49 unit test projects pass 7,273 tests and skip 1, the path limit test of the named pipe signal. The line coverage is 95.8 %. `pwsh ./pack.ps1` passes with 42 packages of version 0.12.0. | `dotnet build MsgHatch.slnx --no-incremental`, `pwsh ./coverage.ps1`, and `pwsh ./pack.ps1` in the worktree of the phase |

The implementation changed the plan in this point: the review item H-1 asked for a limit of the memory of a Liquid render. The probe above shows that a limit of the output alone is not enough, because a range, `capture` in a loop, `replace`, `join`, and the width of `format_string` also make large values in memory. The owner chose "Trust boundary only": an output limit, and a documented trust in template authors (D361).

Checks that the phase did not do:
- `pwsh ./coverage.ps1 -IncludeIntegration`, because it sends real emails.
- A run of `AdminUiExample` in a browser with `AuthorizeRouteView`. Its page tests cover the first request of each page.

### Phase 61: Email address lists, display names, sender, and Reply-To

Goal: an email can have several To addresses, Cc and Bcc addresses, and Reply-To addresses, and each address can have a display name. A host sets the sender and the Reply-To of each email registration. A subscription can send one email to a fixed list of addresses (D351 to D356).

Starting point: the commits of the fix phase 60, at the version 0.12.0. The facts below are from phase 59, at the version 0.11.0, so the phase checks them again after phase 60. The owner asked for this phase after a review of the Transcend Messenger service. That service sends emails with several To addresses, a Bcc list for some companies, a sender name for each message type, and a Reply-To for each company.
- `EmailMessage(To, Subject, HtmlBody, TextBody, From, Cc, Bcc)` has one `To` string and no Reply-To. Its envelope has the version 1, with the sample `OutgoingEmailMessage.v1.json`.
- `EmailComposer` sets only `To`, `Subject`, and the bodies. It checks only that the route address is not blank.
- The SES and the Resend clients send `From`, or else the sender of their options, one `To` address, `Cc`, and `Bcc`. No client sends a Reply-To. The SES client encodes only the sender name of its options.
- `EmailChannelSettings` has `Language` and `Format`. The subscription editor of the admin UI edits the settings as JSON text (D229), so a new member of the settings needs no new field on the edit page.
- The subscription router gets each address from the directory. `RecipientKind` has `ScopeUsers`, `Company`, and `NamedUsers`. `DeliveryTargetKind` has `User`, `Company`, and `Tenant`.
- The 4 subscription stores keep the recipient kind as text, and map each kind to `SubscriptionRecipients` in a switch.
- The delivery filters of `MsgHatch.AspNetCore` and `MsgHatch.AdminUI` accept a `Tenant` target only with an empty id, and each other kind only with an id.
- A probe of the plan with the SDK 11.0.100 showed how `MailAddress.TryCreate` reads addresses. It accepts `Ödön Űr <odon@pelda.hu>`, `Smith, John <john@acme.example>`, and `<john@acme.example>`, and it refuses `not an address` and a text after `>`. It accepts `a@acme.example, b@acme.example` as one address with the display name `a@acme.example,`. It also accepts the domain `példa.hu`, which SES refuses.

1. The domain (`MsgHatch.Domain`, D351, D352):
   - `DeliveryTargetKind.Addresses` at the end of the enum. `DeterministicId` writes the byte `l` for it.
   - `IAddressListSettings` with `To`, `Cc`, and `Bcc` as nullable lists of strings.
   - The core traffic scope resolver gives no company for an address target.
   - The delivery filters of `MsgHatch.AspNetCore` and `MsgHatch.AdminUI` accept an address target with an id or with an empty id.
2. The email envelope (`MsgHatch.Channels.Email`, D353):
   - `EmailMessage.To` becomes `IReadOnlyList<string>`, and `ReplyTo` is a new nullable list at the end of the record.
   - The envelope keeps the version 1, with no upgrade, because no package is on nuget.org yet (D353). The sample `OutgoingEmailMessage.v1.json` gets a `to` list and a `replyTo` list.
   - `EmailTransport` redirects a test message to the one address `redirectTo`, removes `Cc` and `Bcc`, and keeps `ReplyTo`.
3. The email settings, the sender options, and the composer (D351, D354, D355):
   - `EmailChannelSettings` gets the nullable lists `To`, `Cc`, `Bcc`, and `ReplyTo` at the end, and implements `IAddressListSettings`. The settings keep the version 1, because each new member is nullable (section 4.13).
   - `EmailSenderOptions` with `From` and `ReplyTo`, its source-generated validator, its configuration sections, and the optional `sender` action of both `AsEmail` overloads.
   - `EmailChannelSettingsValidator` checks each address with the rules of D355. It refuses a duplicate address in the lists, and more than 50 addresses in `To`, `Cc`, and `Bcc` together.
   - `EmailComposer` sets `To` to the route address, when the route has one, and then to the `To` list of the settings. A route with no `To` address fails with `Errors.ValidationFailed`, as before. `Cc` and `Bcc` come from the settings. `ReplyTo` comes from the settings, or else from the options. `From` comes from the options.
   - The composer checks each address of an email with the rules of D355. So a bad address from the directory fails only its route.
4. The email clients:
   - SES: `ToAddresses` gets the list, and `ReplyToAddresses` gets `ReplyTo`. A display name with letters outside 7-bit ASCII gets the encoded-word form of `EncodedWords`. A domain with letters outside 7-bit ASCII gets Punycode through `IdnMapping`.
   - Resend: `to` gets the list, and the request gets `reply_to`.
   - The integration tests of both clients send one email with two To addresses, a display name with accents, a Cc address, a Bcc address, and a Reply-To address.
5. The subscriptions (`MsgHatch.Subscriptions`, D351, D352):
   - `RecipientKind.Addresses` at the end of the enum, and `SubscriptionRecipients.Addresses`.
   - New rules of a change (section 2.3 of `docs/subscription-domain.md`):
     - The recipients `Addresses` are only for the default and the company levels.
     - Their settings implement `IAddressListSettings`, with at least one `To` address.
     - A subscription with other recipients has no `To`, `Cc`, or `Bcc` list.
     - The rule 13 already keeps a subscription for addresses from being mandatory.
   - The resolution gives one route for each subscription for addresses that applies. A company subscription applies to each event that concerns its company (D90), and a default subscription applies to each event. The route has:
     - The target `Addresses`, with the id of the owner company, or with an empty id for a default subscription.
     - No address.
     - The language of the settings, or else the default language of the owner company, or else `MsgHatchOptions.DefaultLanguage`.
     - The template scope of the owner company, or no scope for a default subscription.
   - The resolution trace gets `TargetSource.Addresses` and `AddressSource.ChannelSettings` at the end of their enums.
   - The traffic scope resolver of the directory gives the company of the id of an address target.
   - The 4 subscription stores map the new kind. Their schemas do not change, because they keep the kind as text and the lists in the settings JSON.
   - The contracts, the HTTP endpoints, the HTTP client, and the subscription editor of the admin UI accept the kind `Addresses`. The editor shows a short text that the lists are in the settings JSON.
6. The documents:
   - `docs/subscription-domain.md` gets the recipient kind, the new rules, and the examples R20 to R22, M23 to M27, and T9. The examples add their subscriptions to the scenario, so the shared scenario does not change.
   - The design gets D351 to D356 in the sections 4.4, 4.8, 4.10, and 4.17, and in the table of `DeliveryTargetKind`. Section 4.13 gets the note of D353: before the first publish, a persisted type of the library changes with no new version.
   - `docs/architecture.md` does not change, because the flow does not change.
7. `VersionPrefix` raises the minor of the version of phase 60, from 0.12.0 to 0.13.0, because a new feature and a breaking change before 1.0.0 raise the minor. The README of each changed package gets an entry for that version. The entry starts with "Breaking:" for the change of `EmailMessage.To` and for the new member of each public enum. The README of `MsgHatch.Channels.Email` shows the sender options and the address lists of the settings, as snippets that a test runs.
8. The texts of the version 0.11.0 in the release phase become the version of this phase (D356, D366).

Not in this phase:
- `From` in the settings of a subscription (D354).
- Fields for the address lists on the subscription edit page. The JSON editor shows them.
- The SMTP client of the section "Later phases".

Checks before the code:
- The limit of SES on the recipients of one email in `To`, `Cc`, and `Bcc` together. Also whether SES accepts `Name <address>` in each of the four lists.
- Whether Resend accepts `Name <address>` and a display name with accents in `to`, `cc`, `bcc`, and `reply_to`, and its limit of addresses.
- The probe of `MailAddress.TryCreate` again, in a `net10.0` test project. Its rows become the first rows of the validator test.
- How the composer gets the content type of its registration, so that it reads its named sender options.
- Whether the routing verification (D85) and the preview need a change for an address route. A preview stores and sends nothing, so it shows the lists of the settings.

Tests:
- The changed sample `OutgoingEmailMessage.v1.json` reads with a `to` list of two addresses and a `replyTo` list.
- The validator, with one row for each rule of D355: a plain address, a name with accents, a quoted name with a comma, the list `a@x, b@y`, a name with `@`, a duplicate with other letter case, 51 addresses, and an empty list.
- The composer: the route address and the `To` list of the settings in their order, no route address and no list, `Cc` and `Bcc` from the settings, `ReplyTo` from the settings and from the options, `From` from the options of its registration, and a bad directory address that fails only its route.
- The sender options: the section of all registrations, the section of one registration, the `sender` action that wins over both, and a bad `From`.
- The transport: a redirect keeps `ReplyTo`, removes `Cc` and `Bcc`, and sends to one `To` address.
- The SES request: the `To` list, `ReplyToAddresses`, an encoded display name, and a Punycode domain. The Resend request: the `to` list and `reply_to`.
- `DeterministicId`: an address target gives an id that differs from the id of a company target and of a tenant target with the same id.
- The subscriptions: the examples R20 to R22, M23 to M27, and T9. The store contract bases write and read the new kind. The contracts and the HTTP client map the new kind. The editor saves a subscription for addresses.
- The delivery filters accept an address target with an id and with an empty id.
- Each new test fails first.

Commits:
1. "Plan phase 61: email address lists, display names, sender, and Reply-To"
2. "Add the address target and the address list settings"
3. "Send several To addresses and a Reply-To in an email"
4. "Check named email addresses, and add the sender options"
5. "Add subscriptions for a list of email addresses"
6. "Accept the address target and recipients in the APIs and the admin UIs"
7. "Describe the email address lists in the design and the subscription domain"
8. "Record the commits and the checked facts of phase 61 in the plan"
9. "Record phase 61 as done in README and AGENTS.md"

Commit 1 holds the plan of this phase and the decisions D351 to D356. Commit 2 holds the version of item 7. Commit 9 holds item 8.

Done when: the build has no errors and no warnings, all unit tests pass, `pwsh ./coverage.ps1` passes, `pwsh ./pack.ps1` passes with 42 packages of the version of item 7, and the SES and Resend integration tests pass on the machine of the owner.

The plan of this phase is in its own commit (`1f4e46e`). Commit 2 holds item 1 and item 7 (`c91a83f`), commit 3 items 2 and 4 (`58bf79f`), commit 4 item 3 (`db160b1`), commit 5 item 5 with the core package and the four stores (`64c4785`), commit 6 item 5 with the contracts, the endpoints, the HTTP client, and the editor, and the delivery filters of item 1 (`ef71ab2`), and commit 7 item 6 (`c402ba8`). Commit 9 holds item 8.

Checked facts (2026-12-02), on Windows 11 build 26300 with the .NET SDK 10.0.404:

| Fact | Source |
|---|---|
| The facts of the starting point hold after phase 60: `EmailMessage` has one `To` string and no Reply-To, the composer sets only `To`, `Subject`, and the bodies, the SES and Resend clients send one `To` address and no Reply-To, SES encodes only the sender name of its options, the editor edits the settings as JSON text, the four subscription stores map each unknown kind to `ScopeUsers` in a switch, and the delivery filters accept a `Tenant` target only with an empty id. | The code at `5eadd3f` |
| SES accepts at most 50 recipients in To, Cc, and Bcc together. The SES API version 2 says that a domain with letters outside 7-bit ASCII must be in Punycode, and the API version 1 says that a sender name with such letters must be in the encoded-word syntax of RFC 2047. Neither version says whether the recipient lists and `ReplyToAddresses` accept `Name <address>`. | The quota page of SES and the API references of `Destination` and `SendEmail` |
| Resend accepts at most 50 addresses in `to`, and sends several `reply_to` addresses as an array. Its reference documents `Name <address>` only for `from`, and says nothing about a display name with accents or a limit of `cc` and `bcc`. So only the integration tests of the owner prove the display names in the lists of both providers. | The reference of `POST /emails` of Resend |
| `MailAddress.TryCreate` gives the results of the plan again: it accepts `Ödön Űr <odon@pelda.hu>`, `Smith, John <john@acme.example>` with the name `Smith, John`, `<john@acme.example>`, and `odon@példa.hu` with the host `példa.hu`. It refuses `not an address`, a text after `>`, an empty text, and a text of white space. It reads `a@acme.example, b@acme.example` as the address `b@acme.example` with the name `a@acme.example,`. | A file-based program on the runtime 11.0.0, and the first rows of `EmailChannelSettingsValidatorUnitTests` on `net10.0` |
| The composer of a registration gets no content type: `MessageBuilder` builds it with `ActivatorUtilities` as a tenant service, `PayloadBuilder` had only the generic `AsChannel`, and a channel package cannot reach `MessageBuilder`. One message type has one registration for each channel (D135), so one composer serves one content type. So `PayloadBuilder.AsChannel` got the overload with a composer factory of `MessageBuilder.AsChannel`, and `AsEmail` gives the composer the named sender options of its content type. | `ChannelRegistration`, `MessageBuilder`, `MessageRegistration` |
| The routing verification (D85) and the preview need no change: the verifier runs the router and `INotificationService.PreviewAsync`, so an address route composes with the lists of its settings, and its row has the target `Addresses`. | `RoutingVerifier` and `VerificationRun` |
| The configuration binder appends the list of a second section to the list of the first section, for a `List<string>` and for a `string[]`, and a value of the second section replaces the value of the first. So `EmailSenderOptions.ReplyTo` is one address, and the section of one registration replaces it. | A probe with `Microsoft.Extensions.Configuration.Binder` 10.0.0 |
| A record compares a list member by reference. So `EmailChannelSettings` compares its lists by value, as `SubscriptionRecipients` does, and the email tests compare emails through the test type `EmailValue` until D388 of phase 65. | The first runs of the email tests after commit 3 |
| The four null lists of `EmailChannelSettings` changed the response JSON of 8 tests of the subscription endpoints. With `JsonIgnore` `WhenWritingNull` on the lists, the JSON of settings with no lists is the JSON of before. | The first run of `MsgHatch.Subscriptions.AspNetCore.Tests.Unit` after commit 4 |
| The analyzer rule CA1716 refuses `To` as a member of an interface, because it is a keyword of Visual Basic. `IAddressListSettings.To` suppresses it with the reason. | The first build of commit 2 |
| Each new test failed before its change or in a break run: the byte of the address target, the default traffic resolver, the redirect that keeps `ReplyTo`, the `replyTo` of the sample, the SES form of each address with an encoded name, a quoted name, and a Punycode domain, `reply_to` of Resend, each rule of D355 in the validator and the composer, the order of the sender sections, the sender action, the options name of the composer, the JSON of settings with no lists, R20 to R22, T9, the route of an address target, the profile of the owner company, the rules 2.3.14 and 2.3.15, the traffic resolver of the directory, the mapping of the three stores with unit tests, the recipient mapping of the contracts and the endpoints, M23 through the HTTP client, the two delivery filters, and the editor. | The runs before each change, and the break runs |
| In the parallel run of the 49 unit test projects, three tests outside this phase failed under load and passed alone: `FileSystemOutboxStoreUnitTests.SetChannelDownAsync_PauseAndErrorsInParallelOnAnUpChannel_KeepThePause` in 6 of 7 runs, with a round that kept no pause and gave one error, `SqliteOutboxStoreUnitTests.AddAsync_AnotherConnectionHoldsTheWriteLockFor30Ms_CompletesWithin140Ms` in 2 runs, with 152 ms, and `LiveTrafficPageUnitTests.Change_Interval_GroupsTheSecondsIntoBarsOfTheInterval` in 1 run, with an event handler of bUnit that went away between `Find` and `Change`. A probe that logged each error of the file store test caught the error: the pause call gave `Unavailable` with an `IOException` 0x80070020, a sharing violation, when it read the new state file `states\0000000111.json` of the parallel call. The text of the error names another process, but Windows gives this text for each sharing violation. | The 7 runs of the unit test projects, the runs of each project alone, and the probe with a log of each error |
| The sharing violation of the file store test comes from the same process, not from Windows Defender. Windows renames a file through a handle with delete access, and `File.ReadAllBytes` does not share delete. A loop that read the newest file next to a loop of renames got 196 sharing violations in 3 runs of 10 seconds with `FileShare.Read`, and none in 3 runs with `FileShare.Read \| FileShare.Delete`. So the outbox file store reads a state file with `FileShare.Read \| FileShare.Delete`, and a unit test holds the latest state file with delete access, as a rename holds it. The test failed with `Unavailable` before the change and in a break run. After the change, 3 parallel runs of the 49 unit test projects passed 7,400 tests each, failed none, and skipped 1. | A probe of the two share modes, the runs of `MsgHatch.Data.FileSystem.Tests.Unit`, and 3 parallel runs of the unit test projects |
| The build of the solution has no errors and no warnings, also with `--no-incremental`. In the run of `pwsh ./coverage.ps1`, which runs them one at a time, the 49 unit test projects pass 7,393 tests, fail none, and skip 1, the path limit test of the named pipe signal. The line coverage is 95.7 %. `pwsh ./pack.ps1` passes with 42 packages of version 0.13.0. | `dotnet build MsgHatch.slnx --no-incremental`, `dotnet test` of the 49 unit test projects, `pwsh ./coverage.ps1`, and `pwsh ./pack.ps1` in the worktree of the phase |

The implementation changed the plan in these points:
- `PayloadBuilder.AsChannel` has a new overload with a composer factory in `MsgHatch.Domain`, from the check of the content type of the composer.
- `EmailSenderOptions.ReplyTo` is one address, not a list, because the configuration binder joins the lists of two sections.
- `EmailChannelSettings` compares its lists by value, and its JSON has no member for a null list.
- A subscription with other recipients has no address in `To`, `Cc`, or `Bcc`, so an empty list is allowed. The new rules of a change are the rules 2.3.14 and 2.3.15 of `docs/subscription-domain.md`.
- The composer applies the duplicate rule of D355 to the whole email, so a route address that is also in the `To` list fails its route.
- After the build, the owner chose to refuse a display name with a comma or a semicolon and no double quotes, and the README of `MsgHatch.Channels.Email` shows the right syntax (D355).
- After the build, the owner asked for the plan of a typed email address after two probes. Phase 64 got item 18 and D389.
- After the build, the owner asked for the fix of the file store test here. `MsgHatch.Data.FileSystem` 0.13.0 reads a state file with a share of delete, so a read next to the rename of a parallel change succeeds.
- The SES client also writes the `From` of an email in the form of SES, because the sender options can have a display name with accents. An ASCII display name with a domain outside ASCII gets quotes.
- The examples M23 to M27 are in commit 6, not in commit 5, because the HTTP client runs the same contract base, and its contracts accept the kind `Addresses` only in commit 6. Commit 5 tests the new rules in `SubscriptionDraftRulesUnitTests`.
- The examples add the subscriptions #13 and #14 to the scenario, and the form `a:100` or `a:default` names an address target.
- The design has no table of `DeliveryTargetKind`. Commit 7 changed its enum, the route rules, and also the sections 4.7 and 4.19, which name the setup of `AsEmail` and the target filter.
- The integration tests of both clients send the other addresses to the recipient of the settings with a label after `+`, so they need no new setting. The Resend tests send 4 emails, and `AGENTS.md` says so.

Checks that the phase did not do:
- `pwsh ./coverage.ps1 -IncludeIntegration`, because it sends real emails. After the build, the owner asked for the SES and Resend integration tests, and each project passed its 5 tests. So both providers accept two `To` addresses, a display name with accents, `Cc`, `Bcc`, and `ReplyTo`.
- The PostgreSQL and MySQL parts of the EF Core integration projects. After the build, the owner asked for the SQL Server and MongoDB integration projects, with copies of the settings of the main checkout. The 7 projects passed 1,533 tests, failed none, and skipped none, with the new store tests of the address subscriptions on SQL Server and MongoDB.
- A run of `AdminUiExample` in a browser with the subscription editor. The page tests cover the editor.

### Phase 62: Partials of the Liquid engine

Goal: a Liquid template renders shared partials from the template store with `render`, for example one email layout for all message types. A tenant and a company can override a partial, and a partial has its own languages (D362 to D366, D390).

Starting point: the commits of phase 61. The owner asked for this phase after a review of the Transcend Messenger service, whose 8 emails share one layout of 152 lines. Without partials, each Liquid body repeats that layout.
- `MsgHatch.Templates.Liquid` references `Fluid.Core` `2.*`, and the restore takes 2.41.2. nuget.org lists the stable versions 3.0.0 and 3.0.1 (checked 2026-12-01 through the NuGet flat container API).
- The engine shares one `TemplateOptions` for each payload type, with no file provider. `LiquidTemplateCheck` gives an issue for each `render` and `include` tag, and a render of such a tag gives `Errors.TemplateInvalid` (D208).
- The Fluid documentation (through Context7) describes Fluid 3 in this way:
  - `include`, `render`, and `from` read a partial through the asynchronous `ITemplateFileProvider`, which gets the path, the `TemplateContext`, and a cancellation token.
  - The provider gives a `TemplateSourceInfo` with a last write time, a stream, and a cache key, or null for a missing partial. A missing partial gives a `FileNotFoundException`.
  - Fluid resolves a partial one time for each render, and appends `DefaultFileExtension` (`.liquid`) when a path misses.
  - `TemplateOptions` is immutable, and comes from `TemplateOptionsBuilder`, which also has `WithMaxRecursion` with the default 100.
  - The default comparer of model names is `OrdinalIgnoreCase`, but D209 needs names that are case-sensitive.
- Only the email F of `ExampleApp` uses the Liquid engine.

1. Fluid 3 (D362):
   - `Directory.Packages.props` gets `Fluid.Core` `3.*`.
   - `LiquidOptions` builds the options with `TemplateOptionsBuilder`. They have the member types of the payload (D209), the comparer `StringComparer.Ordinal` for names, the `Undefined` callback (D207), 100,000 steps (D210), strict filters (D211), the output limit of 1,000,000 characters (D361), the time zone UTC, and the file provider of item 2. `DefaultFileExtension` is empty, so Fluid appends nothing to the name of a partial.
   - `LiquidTemplateCheck`, `LiquidTemplateCache`, and `LiquidTemplate` change only where the API of Fluid 3 needs it.
   - The checked facts of D207, D210, D211, D226, and D361 run again on Fluid 3, as tests: the unknown name, the null property, the step limit, the unknown filter, the `{% liquid %}` tag, the line and the column of a parse error, and the output limit.
2. The partials (D363, D364):
   - `MsgHatch.Templates` gets the reserved message type `Partials`. A message registration with that name fails at startup.
   - The file provider of the engine reads the lookup of the render from the `TemplateContext`: the language, the scope, the kind, and the template selector of the tenant. It refuses a name that is not a valid part name. It finds the partial with `TemplateSelector`, and gives the template key of the partial as the cache key.
   - A missing partial, a partial with a parse error, and a chain of partials deeper than the limit of Fluid give `Errors.TemplateInvalid` at render.
   - `LiquidTemplateCheck` accepts `render` with a literal valid name, and gives an issue for each other name.
   - A text with an `include` tag gives an issue at the check, and `Errors.TemplateInvalid` at prepare and in the render of a draft, as a `{% liquid %}` tag does (D390).
   - The render of a draft (D255) also reads the partials, so the preview of a body shows its layout.
3. The management of the partials (D365):
   - `TemplateManager` and `TemplateLookupRules` accept the type `Partials` with each valid part name.
   - A save of a partial checks its text with the check of the Liquid engine. A host with no Liquid registration gets `Errors.NotFound` for a save of a partial.
   - The HTTP endpoints and the HTTP client of the templates need no new route.
4. The example app: the email F of `ExampleApp` gets its frame from the partials `Partials.en.layout.html` and `Partials.hu.layout.html`.
5. The documents:
   - The design gets D362 to D366 and D390 in section 4.10, and section 4.11 gets the allocation of a Liquid render on Fluid 3.
   - The README of `MsgHatch.Templates.Liquid` shows a layout partial, as a snippet that a test runs, and says that the engine has no `include` (D390).
   - The item "Partials of the Liquid engine" leaves the section "Later phases". A new later item adds pages for partials to the template admin UI.
6. `VersionPrefix` raises the minor of the version of phase 61, because partials are a new feature, and the reserved name `Partials` and the move to Fluid 3 are breaking changes before 1.0.0. The README of each changed package gets an entry for that version. The entry starts with "Breaking:" for the reserved name and for Fluid 3.
7. The texts of the version 0.13.0 of phase 61 in the release phase become the version of this phase (D366).

Not in this phase:
- Pages for partials in the template admin UI (D365).
- A layout tag (D364).
- The tag `include` (D390).
- Partials in the placeholder engine, which has no tags.

Checks before the code:
- The API changes of Fluid 3.0.1 against 2.41.2, for each Fluid type that the engine uses: `TemplateOptions`, `MemberAccessStrategy`, `AstVisitor`, `RenderStatement`, `IncludeStatement`, `FluidParser`, `FilterCollection`, and `NullEncoder`.
- Whether the payload is visible in a partial of `render` and of `include`, and whether a parameter of `render` passes a captured text.
- Whether Fluid caches a parsed partial by the cache key only, or also by the last write time. The version of a template key is the last write time in ticks in the file store, and 0 in the embedded store.
- Where the `TemplateContext` of Fluid 3 keeps a value for the file provider, for example `AmbientValues`.
- How the output limit of D361 works on Fluid 3, for example through `WithMaxOutputSize`, and whether it counts the text of a partial and a captured text.
- The license and the target frameworks of Fluid.Core 3 and of its dependencies.
- The allocation of a Liquid render on Fluid 3 (section 4.11).

Tests:
- The rows of the checked facts of item 1, on Fluid 3.
- A body with `{% render 'layout' %}` renders the layout of its language, of the company folder, and of the store of the tenant, with the fallback of D123.
- A partial in a text part reads the `.txt` partial.
- A missing partial, a partial with a parse error, a partial that renders itself, and a partial with an endless loop give `Errors.TemplateInvalid`.
- A partial that is saved with a new version renders its new text at the next render.
- The check: a literal valid name gives no issue. A name with `/` or `.`, and a name from a variable, give an issue.
- An `include` tag, also with `with` or `for`, gives an issue at the check and `Errors.TemplateInvalid` at prepare (D390).
- The layout with `capture` and `raw` encodes the text of the body one time.
- The manager: a save of a partial with a parse error gives `Errors.TemplateInvalid`, and a valid partial is saved. A message registration with the name `Partials` fails at startup.
- The preview of a draft body shows its layout.
- Each new test fails first.

Commits:
1. "Plan phase 62: partials of the Liquid engine"
2. "Move the Liquid engine to Fluid 3"
3. "Read Liquid partials from the template store"
4. "Save and check partials through the template API"
5. "Use a layout partial in the Liquid email of the example app"
6. "Describe the Liquid partials in the design and the README"
7. "Record the commits and the checked facts of phase 62 in the plan"
8. "Record phase 62 as done in README and AGENTS.md"

Commit 1 holds the plan of this phase and the decisions D362 to D366. Commit 2 holds the version of item 6. Commit 8 holds item 7.

After commit 2, the commit "Plan only render for the Liquid partials with D390" holds D390, the change of D364, and the change of the items and the tests of this phase. The checks of the plan showed that `include` cannot render under D207 on Fluid 3.0.1, and the owner chose `render` only.

Done when: the build has no errors and no warnings, all unit tests pass, `pwsh ./coverage.ps1` passes, and `pwsh ./pack.ps1` passes with 42 packages of the version of item 6.

The plan of this phase is in its own commit (`7071ab4`). Commit 2 holds item 1 and item 6 (`c69be2d`). The plan commit of D390 follows it (`8b7d6f0`). Commit 3 holds item 2 with D390 (`5006e82`), commit 4 item 3 (`ac63d54`), commit 5 item 4 (`4239ba4`), and commit 6 item 5 (`21516ae`). Commit 8 holds item 7.

Checked facts (2026-12-02), on Windows 11 build 26300 with the .NET SDK 10.0.404, with probes in a scratch folder outside the repository:

| Fact | Source |
|---|---|
| `Fluid.Core` 3.0.0 came out on 2026-11-16 and 3.0.1 on 2026-11-30, and 2.41.2 also on 2026-11-16. The restore of `3.*` takes 3.0.1. Fluid.Core 3.0.1 has the license MIT, and targets `net10.0`, `net11.0`, `net8.0`, and `netstandard2.0`. On `net10.0` it needs Parlot 2.5.1 (BSD-3-Clause) and `Microsoft.Extensions.FileProviders.Abstractions` 10.0.0 (MIT), and no longer TimeZoneConverter, which 2.41.2 needed. | The registration API of nuget.org, the `.nuspec` files in the NuGet cache, and `project.assets.json` |
| The API of 3.0.1 against 2.41.2, for each type that the engine uses: `TemplateOptions` is immutable and comes from `TemplateOptionsBuilder`. `MemberAccessStrategy` has no `Register(Type)`: its abstract members are `GetAccessor(Type, string, StringComparer)` and `Register(Type, string, MemberAccessor)`. `AstVisitor` keeps `VisitFilterExpression`, `VisitRenderStatement`, and `VisitIncludeStatement`. `RenderStatement.Path` is a string, and the parser refuses a variable as the name of `render`. `IncludeStatement.Path` is an expression. `IFluidTemplate.RenderAsync` writes to an `IFluidOutput`, and the form with a `TextWriter` and the form that gives a string are extensions. `FilterCollection.TryGetValue`, `FluidParser.TryParse`, and `NullEncoder.Default` do not change. | A reflection dump of `Fluid.dll` 3.0.1, and `Fluid.xml` |
| The defaults of `TemplateOptions` 3.0.1: the comparer of model names `OrdinalIgnoreCase`, `MaxRecursion` 100, `MaxOutputSize` 0, `MaxCollectionSize` 0, `DefaultFileExtension` `.liquid`, and a new `TemplateCache` for each `Build`. | The probe |
| The default member access of Fluid 3 reads each public member of each type: `{{ Zone.Id }}` of a `TimeZoneInfo` gives `UTC`. A strategy that gives no accessor for a type outside the member types of the payload gives the unknown name again, for `{{ Zone.Id }}` and for `{{ Culture.Name }}`. So the engine has its own strategy (D209). | The probe, and the rows of D209 in a break run |
| With the `Undefined` callback, the comparer `Ordinal`, and `StrictFilters`, the facts of D207, D210, and D211 hold on 3.0.1: an unknown name, a name in another case, and an unknown member in a loop give an error, a property with a null value is not unknown, an unknown filter and a filter name in another case give a `FluidException`, a filter in a branch that does not run gives no error, 99,990 steps pass, 200,000 steps give an `InvalidOperationException` of Fluid, `now` is in UTC, and an exception of the payload reaches the caller. | The probe, and the rows of `LiquidTemplateEngineUnitTests` on 3.0.1 |
| On 3.0.1, `a{% liquid %}b` renders `ab`, and `{% liquid echo Name %}` is a parse error at (1:1). Fluid 2.41.1 dropped the text after the tag. The engine keeps its refusal (D226, D362). | The probe |
| A parse error of 3.0.1 ends its first line with ` at (line:column)`, with the positions of the tests of D243: (3,13), (2,17), and (2,12). | The probe |
| `TemplateContext.AmbientValues` reaches `ITemplateFileProvider.GetFileInfoAsync`, also inside `render`. | The probe |
| A partial of `render` reads the payload. `render` has its own scope, so a captured text must pass as a parameter. A captured text that passes to a partial is written one time encoded, with `raw` and also with no `raw`. | The probe |
| `include` with no `with` and no `for` reads a variable with the name of the partial from the model (`IncludeStatement.FindVariableAsync`). The `Undefined` callback of D207 throws for that name, so `{% include 'layout' %}` gives the unknown name `layout`. `StrictVariables` fails in the same way, and also refuses a property with a null value. `include 'x' with y`, `include 'x' for y`, and an include whose name is an assigned variable work. A partial of `render` cannot use `include`. So the owner chose D390. | The probe, and the source of `IncludeStatement` of the tag `v3.0.1` |
| A missing partial gives a `FileNotFoundException` of Fluid, a partial with a parse error a `ParseException`, a partial that renders itself an `InvalidOperationException` at the level 100, and a partial with an endless loop the step limit. The steps of a body and of its partial share one limit: 60,000 and 60,000 steps fail. | The probe |
| With `DefaultFileExtension` empty, the provider gets only the name. With `.liquid`, it gets `nope` and then `nope.liquid`. A name with `.` or `/` reaches the provider as it is. | The probe |
| The template cache of Fluid keeps a parse by the cache key of `TemplateSourceInfo`, and parses again only for a later `LastModified`. A same key with an earlier time keeps the old parse. So the cache key of a partial holds the version of its template key. | The probe |
| `WithMaxOutputSize(1_000_000)`: 1,000,000 characters pass, and 1,001,000 give an `InvalidOperationException` of Fluid. The limit counts the text of a partial, 500,000 and 600,000 characters fail, and limits each captured text, also when the template does not write it. | The probe, and the rows of D361 and D364 |
| A date with no filter renders as Liquid does on 3.0.1: a `DateTimeOffset` as `2030-03-04 18:00:00 +0000`, before `2030-03-04 18:00:00Z`, and a `DateOnly` as `2030-03-04`, before `03/04/2030`. `%Z` of the filter `date` gives `UTC`, before `+00:00`. The filters `date` with no `%Z` and `format_date` give the same text. | The probe on 2.41.2 and on 3.0.1 |
| The allocation of a render on Fluid 3: see section 4.11 of the design. | The probes `alloc-probe` and `engine-alloc` |
| Each new test failed before its change or in a break run: 2 rows of the captured text of D361 on Fluid 2; the rows of D209 with the default member access, the rows of D361 with no output limit, and a name in another case with the comparer `OrdinalIgnoreCase`; 18 tests of the partials and the startup test of `Partials` on the code of commit 2; the name check of the provider, the version in the cache key, and the scope of the request in break runs; 5 Liquid tests of the manager on the old manager, the contract test with a check of each registration, and the test of two payload types with no `Take(1)`; the 9 tests of `include` with no refusal; 2 tests of the example on the old bodies of email F; and the README test with the wrong kind of a partial. Each file came back with a copy that gave it a new time, and equaled its backup. | The runs before each change, and the break runs |
| The build of the solution has no errors and no warnings, also with `--no-incremental`. The first run of `pwsh ./coverage.ps1` stopped after 20 of the 49 unit test projects, because `SqliteOutboxStoreUnitTests.AddAsync_AnotherConnectionHoldsTheWriteLockFor30Ms_CompletesWithin140Ms` took 352 ms, a test of phase 61 that fails under load. That project passed its 365 tests alone. In the second run, the 49 unit test projects pass 7,468 tests, fail none, and skip 1, the path limit test of the named pipe signal. The line coverage is 95.8 %. `MsgHatch.Templates.Liquid` has 99.4 %: its one line with no test is `Register` of the member access strategy, which Fluid calls only through `ConfigureMemberAccess`. `pwsh ./pack.ps1` passes with 42 packages of version 0.14.0, and the package `MsgHatch.Templates.Liquid` needs `Fluid.Core` 3.0.1 or later. | `dotnet build MsgHatch.slnx --no-incremental`, `pwsh ./coverage.ps1`, `pwsh ./pack.ps1`, and the `.nuspec` of the package in the worktree of the phase |

The implementation changed the plan in these points:
- `include` is not a tag of the engine (D390), after the checks of the plan. The plan commit `8b7d6f0` changed D364 and the items and tests of this phase.
- Fluid 3 reads each public member of each type by default, so `LiquidOptions` has its own member access strategy (D209).
- `WithMaxOutputSize` of Fluid replaces `LimitedOutput`, so a captured text longer than the limit also fails.
- A partial is looked up in the language and the template scope of the request, not of the found body, so a company can override only its layout.
- A failed read of a template store for a partial gives the error of the store, not `Errors.TemplateInvalid`, so a retry can read it again. The engine gives Fluid the token of the render, so the provider reads the store with it.
- The errors of the provider name the language and never the name of a partial.
- The check of a partial uses the first registration of the engine with the name `liquid`. A partial has no preview of its own: the preview of a partial gives `Errors.NotFound`. `TemplateLookupRules` needed no change, because it has no rule of the message type.
- The startup check of the reserved name `Partials` is in the template setup, so it covers each registration of a template engine, not a message type with no template.

Checks that the phase did not do:
- `pwsh ./coverage.ps1 -IncludeIntegration`, because it sends real emails. No integration project changed in this phase.
- A run of `ExampleApp` and `AdminUiExample` in a browser. The file store lists a partial as an entry of the message type `Partials`, so the template list of the admin UI shows it, but the admin UI has no pages for partials yet (D365).

After the build, the owner asked whether the new major 3 of Fluid is stable enough, and kept the version `3.*` of D317: "pin stays 3.*".

### Phase 63: Urgent fixes of the pre-publish review

Goal: the urgent findings of the pre-publish review of 2026-12-01 that phase 60 did not fix are fixed before the first publish. The text of an exception no longer goes to a caller of an HTTP API or into a stored try. A caller uses the data of a tenant through the query value `tenantId` only when the host allows it, and an unknown tenant makes no service. A message of the file inbox with no tenant no longer finds the file of a tenant (D367 to D370).

Starting point: the commits of phase 62, the partials of the Liquid engine with the decisions D362 to D366 and D390, at the version 0.14.0, on `main` with the tag `phase-62`. The plan of phase 62 was on `main` as `7071ab4`. So the decisions of this phase start at D367, and the release 1.0.0 moves to phase 64 (D371). Section 3 of the review report `artifacts/review/pre-publish-review.md`, which git ignores, lists these findings below the 7 blockers: C-7, H-2, A-13, and F-5 (the text of an error), C-8, H-3, and B-3 (the access to a tenant), and D-3 (a match across tenants). The facts below are from the commit `a5cf900` of phase 60, at the version 0.12.0:
- Three copies of `Problem(Error)` write `error.Message` as the `detail`: `ApiProblems.cs:17` of `MsgHatch.AspNetCore`, `SubscriptionRoutes.cs:193`, and `TemplateRoutes.cs:203`. The stores put `exception.Message` into the message of an error, for example `FileFailures.cs:39`, `SqliteFailures.cs:41`, `StoreContexts.cs:56` and `72`, `MongoDbStorage.cs:124`, and `FileSystemTemplateStore.cs:218`. So a detail can have a full file path with the company id, or a text of the database server with the value of a key.
- The traffic hub sends only the name of the error type (`TrafficHub.cs:83`). The SES, SNS, and Resend clients write only `{provider}: {name of the exception type}` as the message, and keep the exception in `Error.Exception`.
- `Boundary.cs:25`, `OutboxChannelWork.cs:207`, and `DispatchLoop.cs:147` copy `exception.Message` of host code into `Errors.Exception`. The inbox stores that text as `LastError` (`InboxWork.cs:96`), and logs no exception. The outbox stores it as `PublishTry.ErrorMessage`, and logs the event 1400 with the exception. An administrator with the role of the delivery reads both texts, also with no role for the content (D165).
- `BsonDocuments.cs:137` writes the JSON number of the payload into the text of a `FormatException`, and the store wrappers log that text.
- Four places resolve a keyed service with the tenant of the query value `tenantId`: `DeliveryRoutes.cs:161`, `Caller.cs:22` and `24` through `SubscriptionRoutes.cs:165`, `SubscriptionRoutes.cs:57`, and `TemplateRoutes.cs:143`. No hook asks the host. Microsoft DI keeps the `AnyKey` singletons of each key until the container ends, and a SQLite tenant store makes a database file for each new tenant.
- Only the setup of a storage for each tenant registers `ITenantSource` (`MsgHatchBuilder.cs:467` to `503`).
- `MessageFiles.Find` searches `*_{key}.json` (`MessageFiles.cs:114`). A file name is `{time of 17 characters}_{sequence of 10 digits}_{key}.json`, and the key of a message of a tenant is `{id}_{tenant}`. So the key `{id}` of a message with no tenant also matches each file of the tenant whose escaped id is that id. The keys of the outbox have no tenant.
- No file in `examples/` sends `tenantId`, because an admin page uses only `TenantKey.None` (D235).

1. The problem details of a server error (D367): `src/Shared/ErrorProblems.cs` holds the one `Problem(Error)` of the three `.AspNetCore` packages. `ApiProblems.cs` and the copies in `SubscriptionRoutes` and `TemplateRoutes` go away. The `detail` of `Unavailable`, `Exception`, and `SerializationFailed`, and of each error with an `Exception`, is one fixed text. Each other error keeps its message as the detail. Section 4.12 of the design gets the rule.
2. The text of an exception of host code (D368): `Boundary`, a thrown try of `OutboxChannelWork`, and a claim of `DispatchLoop` give `Errors.Exception` with the name of the exception type as the message, and keep the exception in `Error.Exception`. For such an error of the pipeline, `InboxWork` logs the event 1401 `ReceivedMessageFailed` with the exception, as the outbox logs the event 1400. So `LastError` and `PublishTry.ErrorMessage` keep only the name of the type.
3. A payload value in a BSON error (F-5): the `FormatException` of a JSON number with more digits than a BSON decimal has no number in its text.
4. The access to a tenant (D369):
   - Three options classes, each with the property `CanAccess` of the type `Func<ClaimsPrincipal, TenantId?, CancellationToken, ValueTask<bool>>?`: `SubscriptionEndpointOptions` for `MapMsgHatchSubscriptions`, `TemplateEndpointOptions` for `MapMsgHatchTemplates`, and `DeliveryEndpointOptions` for `MapMsgHatchDelivery` and `MapMsgHatchDeliveryContent`. Each map method gets the last parameter `Action<...>? configure = null`, and adds the options to the metadata of its group, as `MapMsgHatchTraffic` does (D346).
   - `src/Shared/TenantRequests.cs`, which the three packages compile, reads `tenantId`, asks `CanAccess`, and does the check of item 5 before each keyed resolve. With no `CanAccess`, a request with `tenantId` gives 403 `Rejected`, and a request with no `tenantId` runs as before. With `CanAccess`, each request asks it, also a request with no tenant, which gives null. A refusal gives 403 `Rejected`. A `tenantId` that is not valid gives 400 `ValidationFailed` before the function.
   - The delivery routes that act on all tenants take no `tenantId` (D291), so they ask no `CanAccess`, and the policy of the group decides. The `/me` routes take the tenant from `CurrentTenant` (D357), so they ask nothing.
   - The READMEs of the three packages show `CanAccess` in the setup, and have the options table of the new class. Sections 4.17, 4.19, and 4.22 of the design get the rule.
5. Known tenants (D370): when the host registers `ITenantSource`, a `tenantId` that is not in its list gives 404 `NotFound` before the keyed resolve. So it makes no service and no file. An error of the source gives its error with the detail of item 1. The summary of `ITenantSource` names the management routes as callers.
6. The key of a message file (D-3): `MessageFiles.Find` keeps its search pattern, and takes only a file whose name has exactly the key after the time and the sequence. So the inbox and the outbox of the file store find only the file of their key. `docs/stores.md` gets the rule.
7. `VersionPrefix` raises the minor of the version of phase 62, because item 4 is a new feature and a breaking change before 1.0.0. Phase 62 has the version 0.14.0, so the version is 0.15.0. The README of each changed package gets an entry for that version: `MsgHatch.Domain`, `MsgHatch.AspNetCore`, `MsgHatch.Subscriptions.AspNetCore`, `MsgHatch.Templates.AspNetCore`, `MsgHatch.Data.MongoDb`, and `MsgHatch.Data.FileSystem`. The entries of the three `.AspNetCore` packages start with "Breaking:" for a `tenantId` with no `CanAccess`.
8. The texts of the version of phase 62 in the release phase become the version of this phase (D371, D382).

Not in this phase:
- The text of a store error in `LastError` and in the records of the logging wrappers. Only an administrator of the delivery reads `LastError`, and the operator needs the cause in the log.
- A list of the tenants for one shared storage. There, `CanAccess` limits the tenant ids.
- `CanWatch` of the traffic hub as an asynchronous function with a token (G-10 in section 4 of the review).
- The other growth of services and cache entries from ids (B-2, B-5, A-14, F-8, G-2, C-13, and H-7).
- A change of `ExampleApp` and `AdminUiExample`, because they send no `tenantId`.

Probes before the code depends on them:
- `RouteGroupBuilder.WithMetadata(options)` puts the options into the metadata of each route of the group, also when the host adds a convention to the returned group, for example `.RequireAuthorization(...)`.
- `Directory.EnumerateFiles` with `*_{key}.json` finds the file of the tenant `{key}` on Windows and on Linux. The first run of the contract test of item 6 shows it.

Tests, each one failed first:
- `DeliveryEndpointsUnitTests.Errors`, `SubscriptionEndpointsUnitTests`, and `TemplateEndpointsUnitTests`: a theory with one row for each error of the doubled service: `Unavailable`, `Exception`, and `Conflict` with an exception, and `SerializationFailed` with no exception. The `detail` does not have the message of the error, and the member `errorType` has its code. A second test: `NotFound` with no exception keeps its message as the detail.
- `InboxProcessorUnitTests`: a router that throws gives the log event 1401 with the same exception, and a `LastError` with no text of the exception. A store whose claim throws gives `Errors.Exception` from `RunOnceAsync`, with the same exception in `Error.Exception` and no text of it in the message.
- `OutboxDispatcherUnitTests`: a transport that throws gives a try whose `ErrorMessage` has no text of the exception.
- `MongoDbInboxStoreUnitTests`: a number of 35 digits gives `SerializationFailed` with no digits of the number in its message.
- `SubscriptionEndpointsUnitTests.TenantAccess`, `TemplateEndpointsUnitTests.TenantAccess`, and `DeliveryEndpointsUnitTests.TenantAccess`, each with these cases:
  - No `CanAccess`: a `tenantId` gives 403 `Rejected`, and the doubled service of the tenant gets no call.
  - A `CanAccess` that refuses gives 403 `Rejected`, for a tenant and for no tenant. A `CanAccess` that allows gives 200. The function gets the caller, and the tenant or null.
  - A `tenantId` that is not valid gives 400, and the function gets no call.
  - With an `ITenantSource` that lists only `t2`: the tenant `t2` gives 200. The tenant `t3` gives 404 `NotFound`, and an `AnyKey` factory that counts its calls gets no call for `t3`. A source that fails with `Unavailable` gives 503.
- `SubscriptionEndpointsUnitTests.TenantAccess` also: the verification route with a `tenantId` and no `CanAccess` gives 403. `DeliveryEndpointsUnitTests.TenantAccess` also: with a `CanAccess` on the overview group only, a content request with a `tenantId` gives 403, and a pause of a channel with a `CanAccess` that refuses each caller gives 204.
- `InboxStoreTestsBase`: a get of the store with no tenant, with an id whose text is the name of a tenant, gives null. A complete of a message with no tenant and that id leaves the message of the tenant in the status `Pending`. Only the file store fails before the fix. The SQLite subclass runs in the unit tests, and the EF Core and MongoDB subclasses run in the integration projects.
- `ReadmeUnitTests` of the three `.AspNetCore` packages: the setup snippet with `CanAccess`, and the options table of the new class.

Commits, one for each concern, with its tests and its README entries:
1. "Plan phase 63 with D367 to D371 of the urgent review fixes"
2. "Give one fixed detail for a server error" (D367)
3. "Keep the text of a host exception out of the stored tries" (D368)
4. "Remove the payload value from the BSON number error"
5. "Ask the host before a management route uses a tenant" (D369)
6. "Reject an unknown tenant before a keyed resolve" (D370)
7. "Compare the whole key of a message file"
8. "Raise the version to 0.15.0"
9. "Record the commits and the checked facts of phase 63 in the plan"
10. "Record phase 63 as done in README and AGENTS.md"

Done when: the build has no errors and no warnings, all unit tests pass, `pwsh ./coverage.ps1` passes, and `pwsh ./pack.ps1` passes with 42 packages of the version of item 7. When the owner allows the run, the integration projects of the EF Core and MongoDB stores pass the new contract tests of the inbox on the local containers.

The plan of this phase is in its own commit (`91843c4`). Commit 2 holds item 1 (`6be0ee9`), commit 3 item 2 (`6325571`), commit 4 item 3 (`6cc0246`), commit 5 item 4 (`d2217fb`), commit 6 item 5 with `ContainsAsync` (`c45e025`), commit 7 item 6 (`5653b92`), and commit 8 items 7 and 8 (`83815b2`).

Checked facts (2026-12-02), on Windows 11 build 26300 with the .NET SDK 10.0.404:

| Fact | Source |
|---|---|
| `RouteGroupBuilder.WithMetadata(options)` puts the options into the metadata of each route of the group, also when the host adds `.RequireAuthorization(...)` to the returned group after the map call. | The `CanAccess` tests of the three `.AspNetCore` packages, whose hosts add a policy after the map call |
| On Windows, `Directory.EnumerateFiles` with `*_{key}.json` finds the file of the tenant whose name is the key: the two new contract tests of the file store failed before the fix, and the SQLite store passed them. The run on Linux is the GitHub workflow on `ubuntu-latest`. | The first run of the contract tests of item 6 |
| NSubstitute replaces a default member of an interface: a substitute of `ITenantSource` gives the configured result of `ContainsAsync`, and gets no call of `GetTenantsAsync`. | The route tests of D370 |
| Each new test failed before its change or in a break run: the 4 rows of the server detail in each of the three `.AspNetCore` packages; the 3 tests of a host exception and the test of a transport that throws (D368); the digits of the BSON error; the `CanAccess` tests of the three packages before the rule, and the test of a `tenantId` that is not valid in each package in a break run that asks the rule before the parse; the README checks of the snippet `tenants` and of the options table of each package in a break run of the README; the 2 route tests of D370 in each package; the 2 inbox contract tests on the file store; the 2 wrapper tests of `ContainsAsync` and their tenant id in the events 1503 and 1504; and 2 tests of the default `ContainsAsync` in a break run that ignores the case and the error of the list. | The test runs |
| The build of the solution has no errors and no warnings. `pwsh ./coverage.ps1` ran 49 unit test projects with 7542 tests, 0 failed, and a line coverage of 95.8 %. `pwsh ./pack.ps1` passed with 42 packages of the version 0.15.0. | The runs, each with the exit code 0 |
| The integration projects on the local containers: MongoDB 357, EF Core 896, EF Core SQL Server 705, EF Core PostgreSQL 726, and EF Core MySQL 412 tests, with 0 failed. | The runs, each with the exit code 0 |

The implementation changed the plan in these points:
- After the plan, the owner asked for `ITenantSource.ContainsAsync` ("Add ContainsAsync"). Its default reads the whole list, so each source of a host still compiles, and a source that reads a database overrides it with a lookup of one tenant. The routes ask it, and read no list. The logging wrapper forwards it, and logs the tenant id with the events 1503 and 1504 ("The new TenantLookedUp and TenantLookupFailed should log the tenantId so diagnosing issues gets easier by the logs"). D370 records the change.
- `ErrorProblems.cs` now needs ASP.NET Core, so `tests/MsgHatch.Api.Contracts.Tests.Unit`, which compiles it, gets the framework reference `Microsoft.AspNetCore.App`.
- The registry routes of `MsgHatch.AspNetCore` also use the one `Problem(Error)`, so their error test asserts the title and the error type, as the delivery test does. The contract tests of the delivery compare the error type of a store error, because the HTTP client now gets the fixed detail of D367.
- The test hosts of the three packages and the HTTP hosts of the three client test projects give an allowing `CanAccess`, because a `tenantId` with no rule gives 403.
- `TenantRequests` reads a repeated `tenantId` as one text with commas, as the subscription and the template routes did. Before, the delivery routes took the first value. `DeliveryRequestValues.TenantOf` went away.
- The owner then asked for a source of the tenants that no host implements, and approved the plan of phase 66 with D391 to D396.

### Phase 64: API freeze before 1.0.0

Goal: each finding of the pre-publish review that changes the public API, the HTTP contract, or the stored format after 1.0.0 is settled before the release, so that 1.0.0 freezes a shape that the owner chose (D372 to D381, D385 to D389). The phase adds only the features that a finding needs, for example `ChannelId.Create`, and the typed email address of D389, which the owner asked for after the build of phase 61.

Starting point: the commits of phase 63, the urgent fixes of the pre-publish review with the decisions D367 to D371. When phases 61 to 63 each raise the minor, the version is 0.15.0. The plan of phase 63 leaves the item G-10 of `CanWatch` to this phase. The release 1.0.0 moves from phase 64 to phase 67, after this phase and the fixes of phase 65 (item 19, D382). Section 4 of the review report `artifacts/review/pre-publish-review.md`, which git ignores, lists the items. Items 11 to 17 hold the other findings of its section 7 that change a public member or type, the HTTP contract, the stored format, or a contract between processes, or reject an input that the code accepts today (D385). Their locations are from the review of the commit `66a0ebd`. The facts below are from the commit `a5cf900` of phase 60, at the version 0.12.0. Phases 61 to 63 change some of these files, so the checks before the code read them again:
- Each subscription data package calls internal members of its base data package through `InternalsVisibleTo` (D148), but its NuGet dependency on the base package is `>= x.y.z`. A probe on SDK 10.0.404 and 11.0.100 showed that a target after the internal NuGet target `_GetProjectReferenceVersions`, which sets the metadata `ProjectVersion` of `_ProjectReferencesWithVersions` to `[%(ProjectVersion)]`, makes `dotnet pack` write the exact range `[1.2.3]`.
- `IInboxDispatchStore.CompleteAsync` and `FailAsync` take the claimed `ReceivedMessage`, and 5 stores implement them with no check of the claim: in memory, files, SQLite, EF Core, and MongoDB. The EF Core store has the column `ClaimToken`, and does not read it there.
- The 3 records of `TemplateBodies.cs` carry the version of a template as `long`, the write time in ticks, about 6.4 × 10^17, which is more than 2^53.
- SQLite, EF Core, and MongoDB store `MessageFlags` as its text, and find the test messages with the text `Test`. The file store keeps the test messages in their own folder.
- The SQLite stores write the rows of `MsgHatchSchema` and `MsgHatchSubscriptionSchema`, and never read them. The state rows and the registry files of the file store have no version.
- `SubscriptionQuery` has no limit and no cursor, so `GetSubscriptionsAsync`, the HTTP route, the client, the list page, and `SubscriptionCountColumn` read each subscription that matches. `RoutingVerificationRules` has no limit of test users or languages.
- `TrafficHubOptions.CanWatch` is `Func<ClaimsPrincipal, string?, string?, bool>`.
- The delivery requests use the names `CreatedFrom`, `CreatedTo`, `DueBefore`, and `FinishedBefore`, and the query names `createdFrom`, `createdTo`, and `dueBefore`, with no `Utc`. `TrafficBarData` has `StartUtc` and `EndUtc`.
- 24 options validators and 14 composers, transports, settings validators, dispatch signals, and tenant dispatch stores are public, but only the setup methods build them. 42 Razor components of the admin UIs are not sealed.
- The workflow `build.yml` runs each action by a tag, for example `actions/checkout@v7` and `NuGet/login@v1`, and the job `publish` has `id-token: write`.
- Item 18 has these checked facts of two probes of 2026-12-02 on SDK 10.0.404, at the code of phase 61, with `Microsoft.Extensions.Configuration.Binder` 10.0.0:
  - With `EnableConfigurationBindingGenerator`, a property of a record with a `TypeConverter` binds no string. `"Shop <shop@example.com>"`, a list of strings, and a text that is not an address each give null or an empty list, with no exception and no diagnostic. The generated code skips a section that has a value and no children, and binds the type only from `From:Address` and `From:Name`. `IParsable<T>` binds in neither binder. With no generator, the reflection binder uses the `TypeConverter`, and a text that is not an address throws `InvalidOperationException`.
  - The object form merges two sections field by field: the name `Shop` of the base section and the address `orders@example.com` of the named section give `Shop <orders@example.com>`.
  - A source-generated `JsonSerializerContext` uses a `[JsonConverter]` of the type, with no warning of the trim and AOT analyzers. It reads the address strings of `OutgoingEmailMessage.v1.json`, and writes them as strings again. A text that is not an address gives the `JsonException` of the converter. A null item of a list reaches the list as null, and the converter gets no call.
  - `MailAddress.ToString` puts each display name in double quotes, also a name with no special character. `MailAddress` reads `"Ann \"The\" Smith" <q@example.com>` with the name `Ann \"The\" Smith`, so it keeps the backslashes.
  - 13 files of `src/`, 5 files of `examples/`, and about 44 files of 15 test projects use `EmailMessage` or `EmailChannelSettings`.

1. Exact versions of coupled packages (D372):
   - A project reference with the metadata `ExactVersion="true"` packs as the exact range `[$(Version)]`, through one target in `Directory.Build.props`.
   - The metadata goes on the references of the 7 pairs whose base package gives internals to the subscription package: `Data.FileSystem`, `Data.Sqlite`, `Data.EFCore`, its 3 provider packages, and `Data.MongoDb`.
   - `pack.ps1` fails when one of these 7 dependencies is not an exact range, or when another dependency on a MsgHatch package is one.
2. The claim of an inbox message (D373):
   - `CompleteAsync` and `FailAsync` change a message only when its stored lease end equals the lease end of the claimed message. Otherwise they change nothing and give `Errors.Conflict`.
   - `InboxWork` reads `Conflict` as a lost lease: it logs one Information record with a new event id, and records nothing.
   - Each of the 5 stores gets the check, and `InboxStoreTestsBase` gets the use cases. `docs/stores.md` describes the rule for a store of another storage.
3. The version of a template on the wire (D374): the `Version` of the 3 records of `TemplateBodies.cs` is a JSON string, through `[JsonNumberHandling(WriteAsString | AllowReadingFromString)]`. The C# type stays `long`, so the client, the admin UI, and the stores do not change.
4. The flags in the stores (D375):
   - The stores keep the text of `MessageFlags`.
   - A test fails when `MessageFlags` gets a member other than `None` and `Test`, and its message names D375.
   - D375 says that a new flag needs a migration of each store before it ships.
5. The version of the stored format (D376):
   - The SQLite stores read the highest version of their schema table at the first use, and give `Errors.UnsupportedVersion` for a version that is newer than the code.
   - The state rows and the registry files of the file store get `schemaVersion`. A newer version gives `UnsupportedVersion`, and a file with no version is version 1.
6. Pages of the subscriptions (D377):
   - `SubscriptionQuery` gets `Limit`, by default 100 and at most 500, and the cursor `After`, the id of the last subscription of the page before. The order is the id.
   - `GetSubscriptionsAsync` gives a `SubscriptionPage` with the subscriptions and the cursor of the next page, as `MessagePage` of the delivery API does.
   - `ISubscriptionQueries` gets `CountSubscriptionsAsync(query)`, which `SubscriptionCountColumn` uses.
   - Each subscription store, the wrappers, the HTTP route with `limit` and `after`, the client, and the list page follow.
   - `RoutingVerificationRules` accepts at most 100 test users and 20 languages.
7. The traffic access rule (D378, G-10): `CanWatch` becomes `Func<ClaimsPrincipal, string?, string?, CancellationToken, ValueTask<bool>>`, and the hub awaits it, as the management routes await `CanAccess` (D369). `TrafficAccess` of `ExampleApp` follows.
8. The names of the API (D379):
   - The delivery requests and their query names end with `Utc`: `CreatedFromUtc`, `CreatedToUtc`, `DueBeforeUtc`, `FinishedBeforeUtc`, `createdFromUtc`, `createdToUtc`, and `dueBeforeUtc`.
   - `TrafficBarData` gets `FromUtc` and `ToUtc`, and each public type of `TrafficHistory.cs` gets its own file.
   - `ScriptMsgHatchMigrationsAsync` becomes the synchronous `ScriptMsgHatchMigrations`, and `MigrateMsgHatchAsync` returns `ValueTask`.
   - `ChannelState.ChangeAsync` gets `CancellationToken ct`.
9. The public surface (D380):
   - A type is public only when a host or another MsgHatch package uses it.
   - The options validators, the tenant dispatch stores, and the dispatch signals become internal. Each composer, transport, and settings validator becomes internal unless the inventory of the checks finds a user of it in another package.
   - The 42 Razor components get `sealed`, and the 4 required parameters `DeleteDialog.Confirmed`, `AdminDialog.Title`, `AdminListPage.Title`, and `AdminList.Row` get `[EditorRequired]`.
   - The tests of these types move to the public setup methods, with no `InternalsVisibleTo`.
10. The release pipeline (D381): each action of `build.yml` runs by its full commit SHA, with its version as a comment, for example `actions/checkout@<sha> # v7`.
11. The checks of the input (D385). Each check gives `Errors.ValidationFailed`, unless the text names another result:
    - A-4: the pipeline rejects an event with the message id `Guid.Empty`.
    - A-15: a second `RunAsync` of one dispatcher, while the first one runs, throws `InvalidOperationException`.
    - B-7: the ids reject a text that is not valid UTF-16, for example an unpaired surrogate.
    - B-9: the registry commands of a tenant reject a change of global state, as `CheckGlobalAction` of the delivery commands does.
    - B-10: in a host with no outbox store, for example with `Roles.None`, each call of the in-process delivery and registry managers gives `Errors.NotFound` with the name of the setup method of the API client. The setup check does not change, so the documented setup with only `UseSubscriptionApiClient` still starts. The owner chose this over a setup check that reports each management interface with no selection.
    - B-12: `DeliveryRules` rejects a time of the kind `DateTimeKind.Local`.
    - B-13: the entry points reject a default id, for example `default(UserId)`.
    - C-10: the subscription rules reject an empty language.
    - C-12: the constructor of `SubscriptionRecipients` rejects a null list, and copies each list.
    - F-6: the MongoDB message queries reject a limit below 1.
    - G-5: the SES and Resend options reject a control character in `SenderName`, and the clients quote a name with a special character.
12. The names of the channels and the message types (B-8): `ChannelId.Create` and `MessageType.Create` give `ErrorOr`, as `UserId.Create` does. A name has at most 127 characters.
13. The HTTP contract and the client addresses (D385):
    - C-3: the `/me` routes accept only the channels of the new option `MySubscriptionEndpointOptions.Channels`, which is empty by default. Another channel gives 403 `Rejected`, and `GET /me/channels` gives only these channels. The settings validator of each channel checks the settings, as before. A broker setting has at most 10 headers, the limit of SNS, a header name has at most 256 characters, and a header value has at most 1,024 characters. The owner chose the channel list and these limits.
    - G-9: `POST .../resume` requires the content type `application/json`, as the routes with a body do.
    - H-9: the template routes have a request size limit of 8 MB.
    - H-14: the contracts use one set of JSON options with `RespectNullableAnnotations`. An enum value as an integer gives 400, and `ToCount` checks `Enum.IsDefined`.
    - H-18: the options of each API client reject an `http://` base address, except a loopback address.
    - A repeated query value `tenantId` gives 400 `ValidationFailed` in `src/Shared/TenantRequests.cs`, before `CanAccess`. Phase 63 reads it as one text with commas, and before phase 63 the delivery routes took the first value. A test in each of the three `.AspNetCore` packages sends `?tenantId=t2&tenantId=t3`, and gets 400 with no call of `CanAccess`. The owner: "handle repeated tenantIds as bad request".
14. The stored formats (D385). Before the first publish, a stored format changes with no new version (D353, section 4.13):
    - D-4: a file store gives `ValidationFailed` for an id whose file name is longer than 255 characters.
    - D-13: the file stores escape the names of the channels and the message types with `FileNames.Escape`. `FindForDeliveryAsync` of the file subscription store filters by the message type.
    - D-16: the SQLite outbox gets a partial index for the order of the purge.
    - E-7 and E-8: the EF Core stores get indexes for the pending count of all tenants, for the order of the purge, and for `FindForDeliveryAsync`, with a migration of each provider. `FindForDeliveryAsync` reads its ids in batches of 1,000 ids of each list, with no `EF.Parameter`, because the MySQL provider refuses it. The owner chose the batches.
    - F-2: the MongoDB outbox gets the index `{delivery.status, lastTryAtUtc}`.
15. The contracts of the stores and the setup (D385):
    - C-5: each subscription store checks the rules 2.4.2 and 2.4.3 in its transaction, and gives `Conflict`. The resolution reads the rows in the order of their id. The MongoDB store writes in a transaction that first increments a guard document of the owner and the message type, so it needs a replica set, and a standalone server gives `Errors.Unavailable`. The owner chose the transaction with the guard document.
    - C-14: each record with a list or a dictionary member, 47 records in 10 packages, gets `[Equatable]` of the compile-time package `Equatable.Generator`, with the version `3.*` (D317, D388). A list member gets `[SequenceEquality]`. A read-only dictionary member gets `[EqualityComparer]` with one internal comparer in `src/Shared`, because `[DictionaryEquality]` needs `IDictionary<TKey, TValue>`. So two records with the same values are equal, and the packages get no new dependency. `SubscriptionRecipients` keeps its hand-written `Equals`, because the generator also compares its static properties, and the code does not compile.
    - E-6: `RequireCurrentSchema` is on by default, so a host whose schema is behind fails at startup.
    - E-12: the MySQL setup methods get the hook `Action<MySqlDbContextOptionsBuilder>` for the provider options, as the SQL Server and PostgreSQL setups have. It is the one type of the provider in the public API, and D325 records it. The owner chose the typed hook.
    - E-15: the PostgreSQL dispatch signal accepts an `NpgsqlDataSource`.
    - F-15: on Linux, the named pipe signal puts its sockets in `$XDG_RUNTIME_DIR`, which only the user can write, so another local user cannot take the name first. With no such variable, for example in a container, it keeps the temp folder, and the README names the risk. The path is a contract between two processes, so it changes before 1.0.0.
    - G-2: a watch of the traffic hub adds no scope, and a connection has at most 10 watches.
    - G-6: the HTTP client generator goes into its own analyzer assembly, and `MsgHatch.Templates` packs only the placeholder generator.
    - G-11: the traffic hub reads its options from DI, so it also works with Azure SignalR Service.
    - H-4: `UseTenantFileTemplates(rootPath)` gives each tenant a template folder under the root, with the escape of `FileNames`.
    - H-11: the Liquid engine registers only the members of the types of the assembly of the payload, and of the assemblies that the host adds. Fluid 3 has no registration of a type, so since phase 62 the member access strategy of the engine holds the member types (D209).
16. The cached subscriptions in a distributed cache (D387): the HybridCache and FusionCache backends write the lists as UTF-8 JSON bytes of a source-generated context, and each cache key carries the version of that format. `NoDefaultJsonOfTheEntry` and the skip of the distributed level of D360 go away.
17. The limits of a Liquid render (H-1, D386): a value of `assign` or `capture` that is longer than the output limit of D361 gives `Errors.TemplateInvalid`, and the engine passes the token of the render to Fluid. Phase 62 already limits each captured text through `WithMaxOutputSize` of Fluid 3, and sets `TemplateContext.CancellationToken` to the token of the render, so this item adds the limit of a value of `assign`.
18. A typed email address (D389):
    - `MsgHatch.Channels.Email` gets the public record `EmailAddress(string Address, string? Name)` with `Create(string)`, which gives `ErrorOr<EmailAddress>` with the rules of D355 and of D389. `ToString` gives the text of D389.
    - A JSON converter on the type writes and reads that text. The sample `OutgoingEmailMessage.v1.json` does not change, and the envelope keeps the version 1.
    - `EmailMessage.From`, `To`, `Cc`, `Bcc`, and `ReplyTo`, and `EmailChannelSettings.To`, `Cc`, `Bcc`, and `ReplyTo` hold `EmailAddress` values. `EmailChannelSettings` implements `IAddressListSettings` explicitly with the text of each address, so `MsgHatch.Domain` and `MsgHatch.Subscriptions` do not change.
    - The options stay strings. The composer reads `EmailSenderOptions.From` and `ReplyTo`, and the address of a route, with `Create`. So a sender text that is not an address still fails the startup validation, and a bad address from the directory still fails only its route.
    - The email transport reads `TestDeliveryOptions.RedirectTo` with `Create`. A text that is not an address gives `Errors.ValidationFailed` for the send.
    - The settings validator refuses a null item of a list, because the converter gets no call for it.
    - The SES client encodes the name and the address of each value with no new parse, and the Resend client sends the text of each value.
    - `EmailAddresses` keeps the rules of the lists: at most 50 addresses, and no address two times, with no regard to case.
    - The examples, the README of `MsgHatch.Channels.Email` with its table of the syntax, and the READMEs of the SES and Resend packages follow. D355 and section 4.10 of the design point to D389 for the type.
19. The release 1.0.0 becomes phase 67, after this phase and phase 65 (D382). The texts of the version of phase 63 in phase 67 become the version of this phase.
20. `VersionPrefix` raises the minor of the version of phase 63, because items 2, 3, 6 to 9, and 11 to 18 change the public API or its contract before 1.0.0. When phases 61 to 63 each raise the minor, the version is 0.16.0. The README of each changed package gets an entry for that version, which starts with "Breaking:".
21. The texts of the errors (D397): each error text, exception text, and options or setup failure of the packages states the rule or the cause, with its data: the subject, the limit, the actual length or count, the id or the name of the thing, and the fix when one fix is clear. For example "BaseAddress is an absolute URI." becomes "BaseAddress must be an absolute URI.". No text holds an address, a payload value, rendered text, a secret, a token, or a connection string. The tests that assert the start of a setup text follow. The owner asked for it during the phase.

Not in this phase:
- The performance items, the gaps of cancellation and disposal, and the Low items of the admin UIs. They change no public API, and phase 65 fixes them before the release (D382).
- A limit of the memory of a Liquid render, for example of a large range. A template author stays trusted as an operator (D361, D386). Fluid 3 has the option `WithMaxCollectionSize`, a limit of the items that a template operation makes, which phase 62 does not set.
- A typed email address in the options and in the profiles of the directory, and a startup check of `TestDeliveryOptions.RedirectTo` for email (D389).

Decisions for the owner before the plan starts:
- The lowest version of each dependency in a package (X-1 of the review). D317 makes `dotnet pack` write the resolved version, for example `Microsoft.Extensions.*` `10.0.15`, as the lowest version. The choice is to keep D317, or to pack the lowest version of each major.
- A preview on nuget.org before 1.0.0, for example the version of phase 65, so that a host can find a problem of the API while a fix is still a minor version.
- Item 6 is the largest item. It can be its own phase before the release. The phases after it then move by one number.

Checks before the code:
- Whether `_ProjectReferencesWithVersions` keeps the metadata of the `ProjectReference`, so that the target changes only the references with `ExactVersion="true"`.
- Whether `[JsonNumberHandling]` on a parameter of a positional record works with the source-generated contexts of the contracts and with the generated HTTP client.
- Which field of each inbox store keeps the lease end of a claim: the file name in `claimed`, a column of SQLite and EF Core, and a field of MongoDB.
- Which public types of item 9 another MsgHatch package, an example, or a README uses.
- Whether `[OptionsValidator]` works on an internal partial class with `ValidateOnStart`.
- Whether the names of the domain types of the delivery queries already end with `Utc`, so that item 8 changes only the contracts.
- Whether `CanAccess` of phase 63 has the order caller, tenant, token, so that `CanWatch` of item 7 has the same order.
- Whether Fluid 3 limits a value of `assign`, for example through `WithAssigned`. Phase 62 checked that `WithMaxOutputSize` limits each captured text, also when the template does not write it, and the engine of phase 62 sets `TemplateContext.CancellationToken`.
- Whether HybridCache and FusionCache pass a `byte[]` through with no serializer of the host.
- Whether the HTTP client generator can move to its own analyzer assembly with no change of a generated public type (G-6).
- Whether .NET uses a rooted pipe name on Linux as the path of its socket (F-15).
- Whether the code of `Equatable.Generator` passes the analyzers and the AOT rules of the repo, and counts as generated code for the coverage (D70). Whether `[Equatable]` on a record with a base record, for example `BrokerChannelSettings`, calls the `Equals` of the base.
- For each finding of items 11 to 17, the location of section 7 of the review at the code of phase 63, because the review read the commit `66a0ebd`.

Tests:
- `pack.ps1` fails for a coupled dependency with no exact range, and for an exact range on a package that is not coupled.
- The inbox store contract: a complete or a fail after a second claim gives `Conflict`, and leaves the message of the second claim unchanged. `InboxWork` logs a lost lease, and records no try.
- The JSON of a template entry has the version as a string, and a save request with a string or a number reads the same version.
- The guard test of the members of `MessageFlags`.
- A SQLite schema row and a file state row with a newer version give `UnsupportedVersion`.
- The subscription pages: the limit below, at, and above its range, the cursor, the order by id, the count, and the HTTP query names. The verification rules at 100 and 101 test users and at 20 and 21 languages.
- A `CanWatch` that awaits gives the same access as before.
- The README checks of each renamed member.
- Each type of item 9 is internal or sealed, through one reflection test in each package.
- Item 11: one test for each check, with the rows below, at, and above a limit, and the error code.
- Item 12: `Create` with a valid name, a name that is not valid, and names of 127 and 128 characters.
- Item 13: a `/me` request with a channel that the host does not allow, and with 10 and 11 headers. A resume with no JSON content type gives 415, a body above 8 MB gives 413, and an enum as an integer gives 400. A client with an `http://` address fails the startup validation, and a loopback address passes.
- Item 14: a long id gives `ValidationFailed`, and `Email` and `email` give two folders. The indexes exist after the migration of each store.
- Item 15:
  - The subscription store contract gives `Conflict` for two parallel rows of the rule 2.4.2.
  - A schema that is behind fails the startup.
  - The hook and the data source reach the provider.
  - A watch adds no scope, and the eleventh watch gives `Rejected`.
  - `pack.ps1` checks the analyzers of `MsgHatch.Templates`.
  - The hub reads its options from DI.
  - Two records of C-14 with lists of the same items are equal, and have the same hash code. A test in each package checks that each public record with a collection member has `[Equatable]`. `pack.ps1` fails when a package depends on `Equatable.Generator`.
  - On Linux, the socket of the named pipe signal is in `$XDG_RUNTIME_DIR` when the variable is set.
  - `UseTenantFileTemplates` keeps the tenant `..` under the root.
  - A template cannot read a member of a type outside the allowed assemblies.
- Item 16: a user opt-out makes a round trip through `SharedDistributedCache` in both backends, and a key of another format version is a miss.
- Item 17: an `assign` longer than the limit gives `TemplateInvalid`, and a cancelled token stops a render.
- Item 18:
  - `EmailAddress.Create`: one row for each rule of D355, and a name with `"` and with `\`, each with its error code.
  - `ToString`: an address only, a plain name, a name with accents, and a name with each character of D389 that needs quotes. `Create` of each text gives the same value.
  - The JSON type information of the email reads `OutgoingEmailMessage.v1.json`, and writes the same strings. A text that is not an address throws `JsonException`.
  - The settings validator refuses a null item of each list.
  - The redirect of a test message with a `RedirectTo` that is not an address gives `ValidationFailed`.
  - The SES client writes an encoded name from a value with accents.
- Each new test fails first.

Commits:
1. "Plan phases 64 and 65, and move the release 1.0.0 to phase 67"
2. "Pack exact versions of the coupled data packages"
3. "Check the claim in the complete and the fail of an inbox message"
4. "Send the version of a template as a JSON string"
5. "Guard the members of MessageFlags in the stores"
6. "Read the version of the stored format of the SQLite and file stores"
7. "Give the subscriptions in pages"
8. "Await the traffic access rule"
9. "Name the UTC times of the API with Utc"
10. "Make the types internal that only the setup methods build, and seal the admin components"
11. "Pin the actions of the workflow to commit SHAs"
12. "Check the input that the review found unchecked"
13. "Add Create to ChannelId and MessageType"
14. "Tighten the HTTP contract and the client addresses"
15. "Add the indexes and the escaped names of the stored formats"
16. "Settle the contracts of the stores and the setup"
17. "Keep the cached subscriptions in a distributed cache"
18. "Limit the values of a Liquid render"
19. "Give the email addresses a type"
20. "State the rule and the data in each error text"
21. "Raise the version to 0.16.0"
22. "Record the commits and the checked facts of phase 64 in the plan"
23. "Record phase 64 as done in README and AGENTS.md"

Commit 1 holds the plans of this phase and of phase 65, the decisions D372 to D384, and item 19 with the texts of phases 61 to 63, `AGENTS.md`, and `README.md` that name the release phase. The plan of items 11 to 17 and D385 to D388 is in its own commit after commit 1. The plan of item 18 and D389 came after the build of phase 61, in its own commit. Each code commit has its tests and its README entries for the version of item 20.

Done when: the build has no errors and no warnings, all unit tests pass, `pwsh ./coverage.ps1` passes, and `pwsh ./pack.ps1` passes with 42 packages of the version of item 20.

Commit 1 holds the plans of phases 64 and 65. Commit 2 holds item 1, commit 3 item 2, commit 4 item 3, commit 5 item 4, commit 6 item 5, commit 7 item 6, commit 8 item 7, commit 9 item 8, commit 10 item 9, commit 11 item 10, commit 12 item 11 with B-10, commit 13 item 12, commit 14 item 13 with C-3, commit 15 item 14 with E-8, commit 16 item 15 with C-14, E-12, C-5 on MongoDB, and F-15, commit 17 item 16, commit 18 item 17, commit 19 item 18, commit 20 item 21, commit 21 items 19 and 20, commit 22 the texts of `FileFailures`, commit 23 the new form of item 4 (D375), commit 24 the text of a content type that is not registered, and commit 25 the give-back in the later phases. A plan commit of phase 65 (D383) is between commits 6 and 7.

Checked facts (2026-12-03), on Windows 11 build 26300 with the .NET SDK 10.0.404:

| Fact | Source |
|---|---|
| `_ProjectReferencesWithVersions` keeps no metadata of the `ProjectReference`: its items come from the assets file and the outputs of the target `_GetProjectVersion`. So the target of D372 joins the references with `ExactVersion="true"` by their full path. | A pack of `MsgHatch.Subscriptions.Data.EFCore.SqlServer`, which gave `[0.15.0]` only for `MsgHatch.Data.EFCore.SqlServer` before the join |
| Each inbox store gives back the stored lease end from its claim: the file store writes the claimed JSON, SQLite uses `RETURNING`, EF Core reads the rows again, and MongoDB reads the document. PostgreSQL keeps microseconds, so `.1234567` becomes `.1234560`, and the check of D373 still matches, because the claimed message carries the stored value. | The contract tests of item 2 on each store |
| `[property: JsonNumberHandling(WriteAsString \| AllowReadingFromString)]` on a parameter of a positional record works with the source-generated context `TemplateEndpointJson` and with the generated HTTP client: the client sends `"version":"3"`, and the endpoints read a string or a number. | The tests of item 3 |
| `ExecuteScalar` of `Microsoft.Data.Sqlite` with `CREATE TABLE IF NOT EXISTS`, `INSERT ... WHERE NOT EXISTS`, and `SELECT MAX(Version)` in one command gives the value of the `SELECT`. A newer stored format gives `InvalidDataException` in the store, which is not an `IOException`, and which neither SQLite nor System.Text.Json throws, so `SqliteFailures` and `FileFailures` map it to `UnsupportedVersion`. | The tests of item 5 |
| The `char(36)` id with the binary collation and the `_id` text in the format D give the ordinal order of the id text on SQL Server, PostgreSQL, MySQL, and MongoDB, so S16 passes on each server. | The integration runs of item 6 |
| `new CancellationTokenSource(TimeSpan, TimeProvider)` creates its timer through `TimeProvider.CreateTimer`, so a `FakeTimeProvider` cancels it. | A probe test |
| A subclass of `JsonStringEnumConverter<T>` with `allowIntegerValues: false` in `Converters` wins over `UseStringEnumConverter`, and refuses `1` and `"1"`. `RespectNullableAnnotations` does not check the items of a list. | The tests of item 13 |
| EF Core 10 gives each value of a list its own SQL parameter. 40,002 ids give "too many SQL variables" on SQLite, and SQL Server allows 2,100 parameters. The MySQL provider refuses `EF.Parameter` unless `EnablePrimitiveCollectionsSupport`, which its documentation calls a risk for the server. So `FindForDeliveryAsync` reads batches of 1,000 ids (E-8). MySQL accepts an index key of exactly 3,072 bytes. | The rows of 998 to 40,000 ids on each store, and 6 MySQL tests that failed before the batches |
| Fluid 3.0.1 limits `append`, `prepend`, `replace`, `join`, and `capture` to the output limit, but not `assign`: an escape gave a value of 1,048,576 characters. | The tests of item 17 |
| An internal JSON converter on a public type gives SYSLIB1220 and SYSLIB1030 in the source-generated context of a host, so `EmailAddressJsonConverter` is public. `MailAddress` keeps `,;<>()[]:` in a quoted name and the outer spaces of a quoted name, so `Create` trims the name. `a@-példa.hu` parses, but `IdnMapping` refuses it. | The tests of item 18 |
| `Equatable.Generator` also compares a static property, which gives CS0176 on `SubscriptionRecipients`, so that record keeps its own `Equals`. A shared public test class in `tests/Shared` gave CS0436 and CA1716, so each package unit project has its own `PublicRecordsUnitTests` over the internal `PublicRecordsCheck`. | The build of C-14 |
| On Linux, .NET uses a rooted pipe name as the path of the socket. The run of F-15 used a throwaway container of the image of the .NET SDK 10.0.401 with no network, and restored 47 packages from the package cache of the host, mounted read-only, with no download. With `XDG_RUNTIME_DIR` set, 36 tests passed and none were skipped. A break run that asks for Windows in place of Linux failed the Linux test. | The run of F-15 |
| The guard document of C-5 makes the parallel test of the rule 2.4.2 on MongoDB pass 15 of 15 runs. With no guard, the test failed only 1 of 10 runs, so 3 unit tests on doubles check the order guard, count, insert, the server types of the check, and one `hello` command. | The MongoDB integration runs on dev-mongo |
| A watch of the traffic hub adds no tenant (item 15), so the empty second before the first traffic is not kept. The D397 run found a second copy of the hub test in `MsgHatch.Api.Client.Tests.Unit` that still expected 3 kept seconds, and that waited for a fourth. It expects 2 kept seconds now, as its copy in `MsgHatch.AspNetCore.Tests.Unit` does. | The unit runs of commit 20, and a run of each tree |
| EF Core 10 translates the bit test of a `long` property on each provider: `[Flags] & CAST(1 AS bigint) <> CAST(0 AS bigint)` on SQL Server, `"Flags" & 1 <> 0` on PostgreSQL and SQLite, and ``CAST(`Flags` & 1 AS signed) <> 0`` on MySQL. An enum with the underlying type `long` gives no analyzer warning. | A probe program on each provider, and the build |
| The migration `FlagsAsNumber` that the EF Core tools generate has no `USING` on PostgreSQL, which refuses the type change with 42804, so the PostgreSQL migration changes the type with `ALTER ... USING`. SQL Server and MySQL refuse the text `None` as a `bigint`, so their `Up` turns the text into a number first. SQL Server drops and creates again `IX_Outbox_Pending` around the type change, and a `CreateIndex` after the type change of `Down` stops the drop of an index that does not exist yet. PostgreSQL and MySQL rebuild their indexes by themselves. | The scripts of the migrations, a run of the PostgreSQL integration project with 737 failed tests before the fix, and two break runs of the new migration test |
| With 5,000 outgoing messages and 1 % test messages, no store seeks in the index on the flags for a bit test. For the delete of the test messages, SQL Server scans `IX_Outbox_Flags`, MySQL, SQLite, and PostgreSQL scan the table, and MongoDB 8.3 scans the collection. A count with the bit test scans the index on SQL Server, MySQL, and SQLite. A test of the flags with `=` seeks in the index on each server. So the migration `FlagsAsNumber` drops the indexes on the flags, and the SQLite and MongoDB stores create none. | A temporary probe test on the local containers, and the `sqlite3` module of Python with SQLite 3.50.4 |
| Each new test failed before its change or in a break run. The break runs of commit 20 restore the old text of a selection of two setup methods, which fails the 11 tests that assert the start of the text. | The test runs |
| The build of the solution has no errors and no warnings. `pwsh ./coverage.ps1` ran 50 unit test projects with 8188 passed tests, 0 failed, 2 skipped (the Linux tests of the named pipe signal on Windows), and a line coverage of 96.2 %. `pwsh ./pack.ps1` passed with 42 packages of the version 0.16.0. In one run of the coverage, a telemetry test of `ExampleApp.Tests.Unit` failed with `Collection was modified` in its read of the list of spans, and the next run passed. Phase 64 did not change this test. | The runs, each with the exit code 0 |
| The integration projects on the local containers: EF Core 929, EF Core SQL Server 736, EF Core PostgreSQL 757, EF Core MySQL 432, subscription EF Core 174, subscription SQL Server 115, subscription PostgreSQL 116, subscription MySQL 62, MongoDB 373, subscription MongoDB 72, schema migrator 6, RabbitMQ dispatch signal 10, and Wolverine 3 tests, with 0 failed and 0 skipped. The SES, Resend, and SNS projects use real cloud accounts, so they did not run. In one run of the PostgreSQL project, a test of the dispatch signal failed with `53300: sorry, too many clients already`, and the next run passed. | The runs, each with the exit code 0 |
| The tree of each code commit from 2 to 24 builds in its own folder, from the local package cache, with no errors and no warnings. In each tree, the unit test projects of the folders that its commit changes pass with 0 failed. The trees of commits 21 and 27 are the trees of the coverage and pack runs. | The runs, each with the exit code 0 |

The implementation changed the plan in these points:
- The owner answered the 7 open questions of item 15 and of the items before it: B-10 gives `NotFound` at each call ("B: NotFound at call"); C-14 brings `Equatable.Generator` 3.* back as a dependency of the build only ("Yes, restore it"); C-3 gives `MySubscriptionEndpointOptions.Channels` and the limits of the broker headers ("A: channel list", "Yes, these limits"); E-8 reads batches of ids ("B: batches of ids"); E-12 gives a typed MySQL hook ("A: typed MySQL hook"); F-15 runs in a Linux container ("Create a linux docker container and use that for the red run"); and C-5 on MongoDB uses a transaction and a guard document ("B: transaction + guard document").
- The owner asked for item 21 and D397 during the phase, so the version moved to commit 21. During the sweep, the owner asked that the text of a name that the file store cannot read names the id type ("It should mention whether it was ChannelId or a MessageType"), and that the texts with a generic subject get the same fix. So `JsonNames.Read` takes the id type from its converter and checks the name with `ChannelId.Create` or `MessageType.Create`. The constructor text of a name says which name it is (a channel, a message type, a content type, or a trace type). Each query value of the delivery routes names its parameter, for example "includeTest must be true or false.". A null body names its type, the generated HTTP client names the response type, the SQLite subscription store names the column and the subscription of a NULL value, and two texts of an outgoing message in a response name the message.
- Item 4 changed after the owner's answers: `MessageFlags` is a `long`, the stores keep a signed 64-bit integer, and a query tests the bit of `Test` (D375). The owner: "Make it a long, so there are 64 bits for flags", "Leave it to the database to decide and optimize for its best.", and "We're free to introduce db schema breaking changes now, before the 1.0 release". After the query plans, the owner chose to drop the indexes on the flags ("Yes, drop them"). Commit 23 holds the change, and the guard of the names of commit 5 becomes a guard of the bits.
- The owner asked that `FileFailures` gives more helpful texts ("extend FileFailures so it provides more helpful error messages"). So each error of a file that a file store cannot read names the path of the file, a file with invalid JSON also gets the fix, and an access failure states the access that the store needs. Commit 22 holds the change.
- The owner asked that the text of a content type that `MsgHatchJson` does not find names the fix ("Fix the following finding here"). So the text names `AddMessage` for an event, `AsChannel` for an envelope, and `AddTraceType` for a route trace. For an old version that is not registered, it names `WithUpgrade`, or `AddTraceType` for a route trace. Commit 24 holds the change.
- The owner asked for the give-back of the claimed messages that did not start, at a stop of the host, in a later phase if it needs no breaking change. It needs none, so commit 25 adds it to the section "Later phases".
- On Amazon SNS, the library headers `msghatch-*` count against the limit of 10 message attributes too.
- M26 of `docs/subscription-domain.md` is now a duplicate with other letter case, because the text `a@x, b@y` cannot reach the commands after item 18.

### Phase 65: Quality fixes of the pre-publish review

Goal: the performance items, the gaps of cancellation and disposal, the Low items of the admin UIs, and each other finding of the pre-publish review whose fix keeps the public API are fixed before the release 1.0.0 (D382 to D385). The phase keeps the public API that phase 64 freezes: it removes and changes no public member, and it adds no public type.

Starting point: the commits of phase 64, the API freeze. When phases 61 to 64 each raise the minor, the version is 0.16.0. After phase 64, the dispatch signals are internal, and the Razor components of the admin UIs are sealed (D380). `ChannelId` and `MessageType` have `Create` (B-8). Section 6 of the review report `artifacts/review/pre-publish-review.md`, which git ignores, lists the gaps of performance, cancellation, and disposal. Its section 7 lists the items of the admin UIs, and the other findings of items 11 to 20 (D385). The locations of items 11 to 20 are from the review of the commit `66a0ebd`. The facts below are from the commit `91843c4`, which has the code of phase 60 at the version 0.12.0. Phases 61 to 64 change some of these files, so the checks before the code read them again:
- C-6: `ResolutionRun.cs:247-282` loops over each subscription of the run for each user and channel, and the company check of `ResolutionRun.cs:157` searches a list. The review counted about 3 × 10^8 calls of the predicate for each event with 10,000 users in a scope. The cache reads of the users go one after another through the public `ISubscriptionCacheBackend.TryGetAsync` (`SubscriptionStoreCachingWrapper.cs:98` and `128-132`).
- E-2: `EntityFrameworkOutboxStore.cs:281-293` saves each row of a batch add alone, and clears the change tracker only after the commit. So each save detects the changes of each row before it.
- A-17: `InMemoryOutboxStore.cs:279-306` scans each message for a claim and for the next due time, also the finished messages.
- I-4: `Latest`, `Bars`, `AxisTicks`, and `TimeTicks` of `TrafficHistory` each call `Groups()`, so one render of `LiveTrafficPage` calls it 7 + R times, with R the rows of `LiveTrafficPage.razor:129`. Each received second renders the page (`LiveTrafficPage.razor:210` and `232`), also each kept second of the backfill, at most 3,600 (`HistorySeconds`).
- I-5: `LiquidSegments.cs:58-69` loops over each html span for each text span, and `LiquidTemplateEditor.razor:6-9` finds the issues 3 times in each render. The package has its own tokenizer, `LiquidTokenizer`, and no reference to Fluid, so the move to Fluid 3 of phase 62 does not change it.
- D-15: `SqliteInboxStore`, `SqliteOutboxStore`, `SqliteRegistrySettingsStore`, and `SqliteSubscriptionStore` take `ct` and never use it. A busy database makes a call wait up to the busy timeout (`SqliteSchema.cs:76-81`).
- The admin pages pass `CancellationToken.None` 60 times: 38 times in `MsgHatch.AdminUI`, 12 times in `MsgHatch.Subscriptions.AdminUI`, and 10 times in `MsgHatch.Templates.AdminUI`. Of the routed pages, only `LiveTrafficPage` is disposable, and the pages share no base class. `LiveTrafficPage.razor:168-193` starts a watch after `GetScopesAsync`, also when the page closed during that call (I-2). No page reads `RendererInfo`, so a prerender runs each load a second time (I-9).
- A-5 and A-6: `OutboxChannelWork.cs:182` reads each `Errors.OperationCancelled` of a send as a stop of the host, with no check of `ct`. `RecordAsync` (`OutboxChannelWork.cs:238-242`) records the try of a finished send with the stop token of `IOutboxDispatcher.RunAsync`. No option holds a grace time, and `DispatchOptions` is public. `RecordAsync` of the inbox (`InboxWork.cs:87-98`) also completes or fails a received message after a finished pipeline with the stop token, so a stop after the pipeline runs the pipeline again after the lease (the owner, 2 December 2026).
- F-13: the MongoDB, PostgreSQL, and RabbitMQ signals cancel their loops in `Dispose`, and do not wait for them (`MongoDbDispatchSignal.cs:97`, `PostgreSqlDispatchSignal.cs:90`, and `RabbitMqDispatchSignal.cs:62`). `UseDispatchSignal` registers each signal as a singleton of `IDispatchSignal` (`MsgHatchBuilder.cs:553-558`), so the container disposes it.
- F-12: `PipeWriter.Dispose` sets `_client` to null while the write loop reads it (`PipeWriter.cs:45-50` and `73-80`).
- The Low items of the admin UIs:
  - I-10: the README of `MsgHatch.AdminUI` says that the host selects the render mode, but not that the mode applies to the whole app. The other 3 admin READMEs say nothing.
  - I-11: `LiveTrafficPage` reads the scopes only at its first render, so a tenant that comes later never shows.
  - I-12: `TrafficHistory.Interval` accepts 0, and a render divides by it (`TrafficHistory.cs:33` and `179`).
  - I-13: Purge, Cancel, and Retry of `TrafficPage`, `OutgoingMessagePage`, and `ReceivedMessagePage` have no busy state.
  - I-14: `HighlightedTextArea.razor:74-78` imports its module with no catch, so a failed import ends the circuit.
  - I-15: `LiquidTemplateEditor.razor.css:2` and `12` use `--bs-purple` and `--bs-teal`, with a contrast of about 2.1:1 to 2.4:1 (D266).
  - I-18: `RoutingVerificationPage.razor` uses no `AdminEditPage` and no `AdminActions` (D261, D264).
  - I-19: `SubscriptionTexts.cs:27-49`, `DeliveryFilters.cs:120-130`, and `TemplateRouteValues.cs:26-36` check a name with a catch of `ArgumentException`, because `IdentityNames.IsValid` of `MsgHatch.Domain` is internal.
  - I-20: `SubscriptionEditor.razor:319-324` has two summaries above one method.
  - I-21: `ChannelEditPage`, `MessageTypeEditPage`, `SubscriptionEditPage`, and `TemplateEditPage` have no `NavigationLock`.

1. The resolution of the subscriptions (C-6): a run indexes its subscriptions by owner one time, so each user and channel reads only the rows of its owners. The company check uses a `HashSet`. The cache reads stay one after another, because a batch read needs a new member of the public `ISubscriptionCacheBackend`.
2. The batch add of the EF Core outbox (E-2): the store detaches each row after its save, so each save detects the changes of one row.
3. The in-memory outbox (A-17): the store keeps the pending messages of each channel in an index in the claim order of D144. A claim reads only the index, and a finished try and a purge remove the message from it.
4. The live traffic page (I-4): `TrafficHistory` computes its groups one time for each change of its seconds or its interval, and each member reads that snapshot. The page renders at most one time each second, and one time after the backfill. The public members of `TrafficHistory` do not change.
5. The Liquid editor (I-5): `LiquidSegments` merges the text spans and the html spans in one pass, and tokenizes a text one time. The editor finds the issues of a text one time, and keeps them until the text changes.
6. The SQLite stores (D-15): each method of the 4 stores checks the token before it opens a connection, and passes the token to each asynchronous call of `Microsoft.Data.Sqlite`.
7. The record of a finished send or pipeline (A-5, A-6, D383):
   - An `Errors.OperationCancelled` of a send counts as a stop of the host only when the stop token is cancelled. Otherwise the send gives a transient try.
   - The try of a finished send records with its own token, which cancels 5 seconds after the stop token. When the record fails, the message goes again after its lease, as before.
   - The inbox completes or fails a received message after a finished pipeline with the same kind of token. A stop during the pipeline still records nothing, as before (D11).
   - Each loop run has one source of this token, and starts its time limit when the stop token cancels. So a record allocates no timer, and the tests of the loop that read each wait of the fake clock see no extra wait before the stop.
   - Each call that gets this token in place of `ct` has a comment that says that this is on purpose (D383), so that a later review does not report it as a missing `ct`. The owner asked for this comment.
8. The disposal of the dispatch signals (F-13, F-12):
   - The MongoDB, PostgreSQL, and RabbitMQ signals implement `IAsyncDisposable`. `DisposeAsync` cancels the loops, and waits until they end.
   - `Dispose` stays for a container that disposes synchronously, and only cancels.
   - The write loop of `PipeWriter` owns its client, and disposes it in a `finally` block.
   - The text of D190 in the design gets the rule for a signal of another technology.
9. The life of an admin page (D384):
   - Each page and dialog that calls an API owns one `CancellationTokenSource`. It passes the token to each call in place of `CancellationToken.None`, and cancels it in `Dispose`.
   - A call that the close of the page cancels changes no state of the page, and shows no error. `LiveTrafficPage` starts no watch after its close (I-2).
   - A page loads its data only when `RendererInfo.IsInteractive` is true, so a prerender makes no API call (I-9).
10. The Low items of the admin UIs:
    - I-10: the READMEs of the 4 admin UI packages say that the host sets the interactive render mode for the whole app, for example on `Routes`. A page sets no render mode (D239), so with a render mode for each page only, the buttons of a page do nothing.
    - I-11: while the list of the scopes is empty, `LiveTrafficPage` reads it again each 5 seconds through `TimeProvider`.
    - I-12: `TrafficHistory.Interval` keeps a value below 1 as 1, with the `field` keyword of C# 14.
    - I-13: Purge, Cancel, and Retry of the 3 delivery pages are disabled while their call runs.
    - I-14: `HighlightedTextArea` catches a failed import of its module, and works with no sync of the scroll.
    - I-15: the Liquid editor uses the variables `*-text-emphasis` of Bootstrap, which have enough contrast in the light and the dark mode (D266).
    - I-18: `RoutingVerificationPage` uses `AdminEditPage` and `AdminActions`.
    - I-19: the 3 admin packages check a name with `ChannelId.Create` and `MessageType.Create` of phase 64 (B-8), with no catch of an exception.
    - I-20: the first summary moves to `CreateConflictText`.
    - I-21: the 4 edit pages have a `NavigationLock`, which asks before a navigation that loses a changed draft.
11. The dispatch and the pipeline (D385):
    - A-2: a send ends at the end of its lease minus the margin, and gives a transient try. So a slow SignalR client holds a worker only until then (G-7).
    - A-7: a transient error of a route, for example `Unavailable` of a template store, makes the event fail with that error, so the inbox tries it again. A failed route logs at Warning.
    - A-8: an unknown content type or enum value of a stored message gives `UnsupportedVersion`, so an older instance leaves the message to a newer one.
    - A-9: a signal from another process ends the cached state "no pending" of its tenant.
    - A-10: a tenant store that throws stops only the claim of that tenant.
    - A-11: the work methods use `PoolingAsyncValueTaskMethodBuilder`, and a benchmark with a transport that yields measures them.
    - A-12: a try that the guard of the in-memory outbox rejects gives the result that the other stores give.
    - A-14: a remote signal wakes only a registered topic.
    - A-18: an exception of `signal.NotifyAsync` after the store of an event writes a log record and gives no error (D102). A health check that throws in `RegistryManager` gives an error, as in the claim loop (A-1).
12. The setup, the identity, and the traffic (D385):
    - B-2: the traffic monitor drops the history of a scope with no traffic and no watcher.
    - B-4: `TenantServiceProvider` gives itself for `IServiceProvider` and `IKeyedServiceProvider`.
    - B-5: `TrafficCounter` stops its counts when no take ran for `BucketCount` seconds, and logs that one time.
    - B-6: the first tick of the monitor starts from the oldest bucket.
    - B-11: the stored registry copies the list `DisabledChannels` of the caller.
    - B-14 and G-15: the startup error of `DefaultLanguage` names `InvariantGlobalization`, and the READMEs say that MsgHatch needs ICU.
13. The subscription caches (D385):
    - C-4: the caching wrapper keeps a generation for each owner, so a read that started before a write does not store the old list.
    - C-11: the FusionCache backend makes its entry options from the default options of the named cache.
    - C-13: the user-to-company cache of `DirectoryTrafficScopeResolver` keeps only hits, with a limit and an expiry.
14. The file and SQLite stores (D385):
    - D-5: the state rows and the registry files go through a temporary file and a rename.
    - D-6: each file goes to the disk with `Flush(flushToDisk: true)` before its rename.
    - D-9 and D-10: a query skips a file that a claim renames or holds open.
    - D-11: `Replace`, `Update`, and `Purge` run in `WhileNoClaimRuns`.
    - D-12: one `Interlocked` counter gives the sequence, so the claim order of D144 holds also after a change of the due time.
    - D-14: the SQLite stores map an error by `SqliteErrorCode`, so `CORRUPT` and `READONLY` are permanent. The null guards run before `Run`.
    - D-17: the status folders list `Pending` by name, and an unknown status throws.
15. The EF Core stores (D385):
    - E-1: `IsTakenAsync` ignores the row that an update changes.
    - E-4: a cancel of SQL Server during a stop is a cancel, not a store failure.
    - E-5: a timeout of the connection pool gives `Unavailable`.
    - E-10: the summaries of `MsgHatchDbContext` and of the SQL Server setup follow D320.
    - E-13: `IsJson` checks the text with a `Utf8JsonReader`, with no `JsonDocument`.
    - E-14: the PostgreSQL signal opens no connection for an empty list of topics.
    - E-16: the staged add of the host context runs in the error boundary, with no `DetectChanges` of the host.
    - E-17: `docs/stores.md` says that one step runs the migrations, for example a job of the CI/CD pipeline, and no longer says that two parallel migrations are safe.
16. The MongoDB stores and the signals (D385):
    - F-1: the collections use the read preference `Primary` and the write concern `WMajority`.
    - F-4: `ConnectionString` is required only when the library makes the client.
    - F-8: the MongoDB signal checks each topic with the check of the RabbitMQ signal.
    - F-9: the store makes its indexes again after `NamespaceNotFound`.
    - F-10: the permanent error codes of MongoDB give a permanent error, and the README names MongoDB 5.0 as the minimum.
    - F-11: the claim reads no `tries`.
17. The channels and the source generators (D385):
    - G-1: the email subject has no line break.
    - G-3: a 403 of SES gives the error of the account, and the README names the IAM actions.
    - G-4: the generated HTTP client gives `Unavailable` for an `IOException` during the read of a body.
    - G-8: a payload that SNS cannot serialize gives `Rejected`.
    - G-12: the SES client sets `MaxErrorRetry` to 0.
    - G-13: the placeholder generator reports a containing type that is not `partial`, and its code compiles with an `[Obsolete]` property.
    - G-14: the models of the generators are equatable records, and the generator checks the length of `ConstructorArguments`.
    - G-17: the SES client builds the sender address one time.
18. The templates and the clients (D385):
    - H-6: an exception of the BCL in a Fluid filter is a permanent template error.
    - H-7: the embedded resource store keeps a `FrozenSet` of its resource names, and caches only hits.
    - H-8: the template selector compares the default language as the stores do.
    - H-10: a request with an unknown charset gives 415.
    - H-12: the Liquid engine registers the value type of a dictionary.
    - H-15: the 3 client packages share one setup source in `src/Shared`, and the queries and the commands get their own options.
    - H-16: `FileNames.Escape` makes one string with `string.Create`.
    - H-17: a null result of the traffic hub gives `SerializationFailed`.
19. The Medium items of the admin UIs (D385):
    - I-3: the README of the traffic client says that the admin host has one identity, so a `TenantAdmin` sees each tenant that the token of the host can see.
    - I-6: the highlight layer of `HighlightedTextArea` has `scrollbar-gutter: stable`, and syncs after each render.
    - I-8: `AdminDialog` is a `<dialog>` with `showModal`, so it has the focus, closes with Escape, and makes the background inert.
20. The packages (D385): CA2007 is on for the client packages, because they can run in a desktop app (X-3). The copyright is `2025-2026` (X-4).
21. The texts of the version of phase 64 in the release phase become the version of this phase.
22. `VersionPrefix` raises the patch of the version of phase 64, because the phase has only fixes. When phases 61 to 64 each raise the minor, the version is 0.16.1. The README of each changed package gets an entry for that version.

Not in this phase:
- A batch read of the subscription cache (C-6). It needs a new member of the public `ISubscriptionCacheBackend`, which a later minor version can add with a default implementation.
- A setting of the grace time of D383. It adds a member to the public `DispatchOptions`, which a later minor version can do.
- The findings that change a public member or type, the HTTP contract, the stored format, or a contract between processes, or reject an input that the code accepts today. Phase 64 has them (D385).

Decisions for the owner before the plan starts:
- The phase has about 100 findings. It can split into two phases before the release, and the release then moves by one number.
- The grace time of D383 is 5 seconds. The default shutdown time of a .NET host is 30 seconds.

Checks before the code:
- Whether the batch add of the EF Core outbox runs on the context of the host (D331). If it does, the store detaches only its own rows.
- What the HTTP clients and the in-process queries give for a cancelled token: an `OperationCanceledException`, or `Errors.OperationCancelled`.
- Whether `Microsoft.Data.Sqlite` stops a busy wait when the token is cancelled. If it does not, the README of the SQLite stores says that a stop can wait up to the busy timeout.
- Whether bUnit sets `RendererInfo` for a static render, and whether its navigation manager runs a `NavigationLock`.
- Whether the queries and the commands of a client package can get their own options with no change of a public member (H-15).
- For each finding of items 11 to 20, the location of section 7 of the review at the code of phase 64.

Tests:
- C-6, E-2, and A-17: the existing tests pass with no change. A benchmark or a probe measures each item before and after, and section 4.11 of the design records the results. The router benchmark gets a scope with 10,000 users.
- I-4: a bUnit test gives the page a backfill of 600 seconds, and the page renders at most 2 times. I-5: the existing tests of the editor pass, and a probe with a text of 2,000 lines measures one keystroke before and after.
- D-15: each of the 4 SQLite stores with a cancelled token gives the cancelled result, and writes nothing.
- `OutboxDispatcherUnitTests`: a stop after a finished send still records the try. A store that does not answer for more than 5 seconds of the fake clock gets a cancelled record. A transport that gives `OperationCancelled` with no stop gives a transient try.
- `InboxProcessorUnitTests`: a stop right after a pipeline that succeeds still completes the message, with a token that the stop does not cancel. A complete that does not answer for more than 5 seconds of the fake clock gets a cancelled token.
- The RabbitMQ and PostgreSQL signals: the TCP listener of the test process sees the closed connection when `DisposeAsync` returns. The MongoDB signal gets the same test in its integration project. A dispose of `PipeWriter` during a write gives no exception.
- bUnit tests of the admin pages:
  - A page that closes during a load gives a cancelled token to its doubled query, and shows no error.
  - A static render makes no API call.
  - `LiveTrafficPage` that closes during `GetScopesAsync` starts no watch.
  - An empty list of scopes is read again after 5 seconds of the fake clock.
  - An `Interval` of 0 renders the bars.
  - A second click during a running purge makes no second call.
  - A failed import keeps the text area working.
  - `RoutingVerificationPage` has its buttons in `AdminActions`.
  - A navigation with a changed draft stops at the `NavigationLock`.
- Item 11: a send that does not end gives a transient try at the end of its lease, a transient error of a route fails the event, and an unknown enum value gives `UnsupportedVersion`. Each other finding gets a unit test of its branch.
- Items 12 to 18: a unit test of each changed branch. D-5, D-11, D-12, E-1, and F-1 also get a use case in the contract base of their store, where one exists. D-6 and the items that change only a text have no test.
- Item 19: bUnit tests of the dialog: the focus, and the close with Escape.
- Item 20: the build of the client packages has no warning of CA2007, and `pack.ps1` checks the copyright.
- The README checks of the changed packages.
- Each new test fails first.

Commits:
1. "Index the subscriptions of a resolution run by owner"
2. "Detach each row of a batch add of the EF Core outbox"
3. "Keep an index of the pending messages of the in-memory outbox"
4. "Render the live traffic from one snapshot at most once a second"
5. "Merge the segments of the Liquid editor in one pass"
6. "Pass the token to the SQLite stores"
7. "Record a finished send or pipeline after a stop"
8. "Wait for the loops of a disposed dispatch signal"
9. "Cancel the calls of an admin page when it closes"
10. "Load the admin pages only in an interactive render"
11. "Keep the live traffic page working with no scopes and a zero interval"
12. "Run one action of a delivery page at a time"
13. "Keep the text area of the editors working when its script fails"
14. "Use colors with enough contrast in the Liquid editor"
15. "Use the layout components on the routing verification page"
16. "Check the names of the admin pages with the rule of the domain"
17. "Ask before a navigation loses a changed draft"
18. "Describe the render mode of the admin pages, and fix a doc comment"
19. "Fix the dispatch and pipeline findings of the review"
20. "Fix the setup, identity, and traffic findings of the review"
21. "Fix the findings of the subscription caches"
22. "Fix the findings of the file and SQLite stores"
23. "Fix the findings of the EF Core stores"
24. "Fix the findings of the MongoDB stores and the signals"
25. "Fix the findings of the channels and the source generators"
26. "Fix the findings of the templates and the clients"
27. "Fix the dialog, the text area, and the traffic README of the admin UIs"
28. "Turn on CA2007 for the client packages, and update the copyright"
29. "Raise the version to 0.16.1"
30. "Record the commits and the checked facts of phase 65 in the plan"
31. "Record phase 65 as done in README and AGENTS.md"

Commit 1 of phase 64 holds the plan of items 1 to 10 and D382 to D384. The plan of items 11 to 20 and D385 is in its own commit after it. A commit of items 11 to 18 can split into one commit for each finding. Each code commit has its tests and its README entries for the version of item 22.

Done when: the build has no errors and no warnings, all unit tests pass, `pwsh ./coverage.ps1` passes, and `pwsh ./pack.ps1` passes with 42 packages of the version of item 22. When the owner allows the run, the MongoDB and PostgreSQL integration projects pass the tests of the disposal of the signals.

Commits 1 to 9 hold items 1 to 9, and commit 9 also holds I-2. Commits 10 to 18 hold item 10: commit 10 I-9, commit 11 I-11 and I-12, commit 12 I-13, commit 13 I-14, commit 14 I-15, commit 15 I-18, commit 16 I-19, commit 17 I-21, and commit 18 I-10 and I-20. Commits 19 to 28 hold items 11 to 20. Commit 29 holds items 21 and 22. Commits 4 and 23 also hold the fixes of the two failures of the final checks (the last two points of the changes of the plan). Commit 32 holds the fixes of three open points after the record: a wait of a disposed PostgreSQL or MongoDB signal, a dialog that the browser closes, and the texts of F-10 and H-15.

Checked facts (2026-12-03), on Windows 11 build 26300 with the .NET SDK 10.0.404:

| Fact | Source |
|---|---|
| The resolution of 10,000 users takes 15.4 ms in place of 2,048 ms (C-6). A batch add of 3,000 messages on SQLite takes about 0.8 s in place of about 5 s (E-2). A claim next to 10,000 finished messages takes 180 ns in place of 93.3 µs (A-17). A keystroke in a text of 2,000 lines takes about 165 ms in place of 20,706 ms (I-5). | Benchmarks and probes in Release |
| `Microsoft.Data.Sqlite` 10 does not stop a busy wait when the token is cancelled: with `PRAGMA busy_timeout = 6000` and a second connection that holds `BEGIN EXCLUSIVE`, a command with a token that cancels after 500 ms waited 8.4 s, and threw `SqliteException` with the code 5. So the README of the SQLite stores says that a stop can wait for the busy timeout (D-15). | A probe program |
| bUnit 2.15.2 throws `MissingRendererInfoException` when a component reads `RendererInfo` and the test set none, and `SetRendererInfo` builds the services of the context, so a later registration throws. So the 3 page contexts set the info in their override of `Render<TComponent>`. bUnit 2 dispatches a click to a disabled button, so each handler of I-13 has a guard. `RenderCount` of a page also counts the changes of its child components, so one render of `LiveTrafficPage` counts 2. | The tests of items 4, 10, and I-13 |
| The RabbitMQ client 7.2.2 keeps the socket of a handshake that a cancel ends open (still open 16 s later), and its abort waits 5 s. So the RabbitMQ test of F-13 is in the integration project, and counts the bytes through `TcpForwarder`. The MongoDB signal uses the pooled connections of the shared client, and `$currentOp` shows no operation of the watch at the return, so its test is a unit test on a doubled database. | Probes on dev-rabbit and dev-mongo |
| A-2 with a lock in each rent gives 340 ns for `OneBatch`. With the newest lease end rented with no lock, `OneBatch` takes 184.5 ns and 115 B (phase 34: 165 ns and 108 B). So the budget of `DispatchPendingAsync` (at most 110 B) does not hold, and section 4.11 says so. A-11 makes a send of the yielding transport 300.0 ns and 309 B in place of 359.7 ns and 950 B. | The benchmarks of `MsgHatch.Domain.Tests.Performance` |
| A FusionCache on a `MemoryCache` with `SizeLimit` and an entry with no `Size` throws `InvalidOperationException` at each set, so the old backend gave `Unavailable` (C-11). | The test of C-11 |
| System.Text.Json writes a lone surrogate as U+FFFD, and does not throw. So no input makes the write of a registry entry fail, and D-5 has no test of a crash in a write. With the short temporary name `{guid}.tmp`, the longest inbox name is the message file, so the limit of an escaped tenant of the inbox is 184 characters, not 147. | Probe tests, and the rows of D385 |
| A read loop of `Utf8JsonReader` gives the same result as `JsonDocument.Parse` on 9 texts. With `IsJson` always true, the tests of the texts that are not JSON still pass, so E-13 changes no behavior that a public test can see. An `InvalidOperationException` that a connection interceptor throws leaves EF Core with no wrap, so the old store let it out of a claim (E-5). | Probe tests and break runs of item 15 |
| On MongoDB 8.3.7, after a drop of a collection, find, findOneAndUpdate, updateOne, updateMany, deleteMany, aggregate, count, listIndexes, and insert give no error and no `NamespaceNotFound`. So the branch of F-9 can never run. With `WriteConcern.Unacknowledged`, the driver 3.14.1 throws `NotSupportedException` at a read of `MatchedCount` and `DeletedCount`. | Probes on dev-mongo |
| A generator model with a `Location` or an `ImmutableArray<Diagnostic>` gives the output reason `Modified` after an edit after the type, and `EquatableDiagnostic` gives `Cached`. netstandard2.0 has no `System.Index`, so the generators use no list pattern. An `[HttpApi]` or `[HttpCall]` with no arguments made the old generator throw (CS8785), and now gives MSGHATCH003 or MSGHATCH004. | The tests of item 17 |
| An SES client that reads `options.Value` in its constructor turns the startup failure of a missing `SenderEmail` into an `AggregateException`, so G-17 builds the address at the first email. | A probe test |
| Fluid.Core 3.0.1 throws its own `LiquidException` for `divided_by: 0`, `modulo: 0`, `base64_decode` of a text that is not Base64, and an unknown `date` format. `format_number: 'X'` on a decimal and `format_string` with the format `{0` throw a `FormatException` of System.Private.CoreLib, and the first frame outside System.* is in Fluid. These are the real cases of H-6. | A probe program |
| 200,000 random ids with the seed 42 give 0 differences between the old and the new `FileNames.Escape` (H-16). | A probe program |
| `Microsoft.AspNetCore.Components.Web` 10.0.8 has the event names `oncancel` and `onclose`, and `blazor.web.js` 10.0.9 registers `cancel`, `close`, and `toggle` as events that do not bubble. bUnit renders the attribute `blazor:elementReference` of an element with `@ref`. | The package sources, and the tests of I-8 |
| CA2007 as an error gives 50 errors in the code of the 3 client packages, and none in the generated code, because the rule does not check generated code. The code fix of `dotnet format` puts `ConfigureAwait(false)` on an `await using` declaration, which changes the type of the variable (CS1061), so the fix keeps the variable and disposes a second variable. With a synchronization context that counts its posts, the old generated client posts 1 continuation for each call, and the new one posts none. | The build, and the tests of X-3 |
| Npgsql marks the serialization failure 40001 as transient, so its execution strategy with no retry puts the `DbUpdateException` into an `InvalidOperationException`. The retry of D385 in the EF Core subscription store took only `DbException` and `DbUpdateException`, so a parallel write on PostgreSQL could leave the store with the exception. | A failure of the parallel test of the rule 2.4.2 in the final checks |
| A wait of the PostgreSQL or the MongoDB signal that was open at the dispose ended only when its own token cancelled, because the token of the wait linked only the token of the caller and the token of a working connection. So both new tests of commit 32 timed out after `TestHost.HangGuard` before the fix. | The tests of commit 32 |
| In the browser pane of the Claude app (Chromium 156), a second Escape with no user activation between gives a `cancel` event that is not cancelable, closes a modal `<dialog>`, and fires `close`. A dialog with `display: block` then stays on the screen, and is not modal. A `showModal` in a later task makes it modal again, also after a third Escape. | A probe page |
| With a user that does not exist and the default settings of the MongoDB driver 3.14.1, 5 failed logins in a row each gave `MongoAuthenticationException`, the first after 165 ms and each later one after about 10 s, the heartbeat interval. With `serverSelectionTimeoutMS=5000`, each second call gave a `TimeoutException` with no inner exception, and the cluster description had no heartbeat exception. So no code can tell this timeout from a server that does not answer (F-10). | A probe program on dev-mongo |
| With a batch of 1,000 messages, `DispatchPendingAsync_OneBatch` allocates 94 B for each message, on the code of phase 65 and on the code of commit 18, before A-2. With a batch of 100 messages, the code of commit 18 allocates 109 B, and the code of phase 65 115 B. So a send costs about 92 B before and after A-2, and A-2 adds about 670 B to each claim, the lease end of the claim. The budget line of at most 110 B counts a batch of 100 messages, so it shows this cost of a claim as 6 B of each message. | The benchmark in Release with the in-process toolchain, on copies of the two commits |
| Each new test failed before its change or in a break run, except the tests that the open points below name. | The break runs |
| The build of the solution has no errors and no warnings. `pwsh ./coverage.ps1` ran 50 unit test projects with 8,383 passed tests, 0 failed, 2 skipped (the Linux tests of the named pipe signal on Windows), and a line coverage of 96.7 %. `pwsh ./pack.ps1` passed with 42 packages of the version 0.16.1. In the first run of the coverage, a test of the live traffic page failed, and the run after its fix passed. 5 more runs of the tests of the live traffic page passed. | The runs, each with the exit code 0 |
| The integration projects on the local containers: EF Core 935, EF Core SQL Server 741, EF Core PostgreSQL 762, EF Core MySQL 435, subscription EF Core 174 in each of 3 runs, subscription SQL Server 115, subscription PostgreSQL 116, and subscription MySQL 62 tests, with 0 failed and 0 skipped. The MongoDB 380, subscription MongoDB 72, schema migrator 6, and RabbitMQ dispatch signal 11 tests ran before the two fixes of the final checks, which change none of their code, with 0 failed and 0 skipped. In the first run, the subscription EF Core project failed 1 of 174 tests on PostgreSQL. The SES, Resend, and SNS projects use real cloud accounts, and the phase does not change the Wolverine package, so they did not run. | The runs, each with the exit code 0 |
| In a throwaway container of the image of the .NET SDK 10.0 with no network, the tests of the build output pass on Linux: file stores 388, subscription file store 81, SQLite stores 394, subscription SQLite store 82, templates 420, and named pipe signal 32, with 0 failed. The 6 tests that need Windows are skipped. The README tests that read the source files of the repository fail in the container, because the container does not have these files, and they pass on Windows. With `XDG_RUNTIME_DIR` set, the named pipe signal has no skipped test. | The runs of the container, and the runs on Windows of the README tests |

The implementation changed the plan in these points:
- F-9 is documented in `docs/stores.md` and in the README of the MongoDB stores, and not coded, because its branch can never run (the facts above). This is a question for the owner.
- H-6 gives `TemplateInvalid` when the first frame outside System.* of the exception is in Fluid, in place of the check of the payload assembly, because a check of the payload assembly also makes an exception of a template store permanent. The example of the review, a division by 0, already gave `TemplateInvalid`.
- H-15 keeps the default options name for `UseXApiClient`, and gives the split setup methods their own named options. A host that configures the default `IOptions<TemplateApiClientOptions>` with `services.Configure` no longer reaches the clients of `UseTemplateQueriesApiClient` or `UseTemplateCommandsApiClient`. Commit 32 says this in the README of the template and the subscription clients, and a test of each package shows the startup error.
- I-8 needs no public member: `AdminDialog` imports its module at each open and each Escape, and disposes it. Escape clicks the first enabled button in `[data-actions-start]`, so the page that owns the dialog closes it. The test contexts set the module of the dialog to the loose mode of bUnit.
- The RabbitMQ test of F-13 is an integration test, and the MongoDB test of F-13 is a unit test (the facts above).
- The limit of an escaped tenant of the inbox of the file store is 184 characters, not 147.
- The budget of `DispatchPendingAsync` does not hold after A-2: 115 B in place of at most 110 B. The 6 B are the share of the lease end of each claim in a batch of 100 messages, and a send costs the same as before A-2 (the facts above). The owner raised the target to at most 120 B.
- G-13 uses MSGHATCH001 with a general message for a containing type, and no new rule id. G-3 logs the AWS error code as the reason of the event 2100. G-17 changes the SES client only, and the Resend options keep the same pattern.
- The fix of E-1 is in the commit af5d577 of phase 64, so commit 23 adds only its test.
- The copyright of X-4 changes the metadata of the 42 packages, but only the packages that the phase changes get a README entry. The 4 packages with an exact dependency on a changed package get an entry for that dependency.
- The final checks found two failures. In the coverage run, a test of the live traffic page failed, because its helper waited for a render to see the read of the items, and the page keeps an item with no render for 1 second. Commit 4 makes the helper wait for the watch to ask for the next item. On PostgreSQL, the parallel test of the rule 2.4.2 failed with the serialization failure in an `InvalidOperationException`, a defect of phase 64. Commit 23 also catches this exception in the retry of the EF Core subscription store, and `StoreContexts` gives `Errors.Unavailable` for it.

Open points for the owner:
- These changes have no test that fails first: F-12, because the public API gives no point to hold a dispose between two awaits of the write loop; D-11 and E-14, because their races need a window of a few instructions; the helper of the live traffic test; and I-15, I-20, H-16, and G-17, which change no behavior. E-1 and F-1 have no use case of the generic contracts, because only a database error in the transaction or a write concern shows the defect, and they have unit tests.
- A mixed run of 0.16.0 and 0.16.1 on one folder of the file store can start two channel checks, and can lose a registry change.
- A failed login of MongoDB gives `Unavailable` only with a `serverSelectionTimeoutMS` below the heartbeat interval of the driver, because that timeout holds no login error (F-10, the facts above). The README of the MongoDB stores says so.
- I-6 and I-8 are not checked in the admin UI example. A probe page checked the behavior of the browser that the dialog depends on (the facts above).
- The inbox has no benchmark of A-11.
- The SES, Resend, and SNS integration projects use real cloud accounts, so they did not run.

### Phase 66: Tenant registry

Goal: a host with tenants needs no tenant source of its own. MsgHatch keeps the tenants as data in each store package, which an administrator changes through an HTTP API and an admin page, or reads a fixed list of tenants from the configuration. The checks of the management routes (D370) and the storage for each tenant use that list (D391 to D396).

Starting point: the commits of phase 65, at the version 0.16.1. After the plan of phase 63 had `ITenantSource.ContainsAsync` (D370), the owner wrote: "We shouldn't rely on each host to implement it", and then "A and B, plan the new phase before the 1.0 release". A is a tenant registry in the stores, and B is a configured list. This phase comes after phase 65 and before the release phase (D396). The facts below are from the working tree of phase 63, at the version 0.15.0:
- `ITenantSource` has `GetTenantsAsync`, whose order is the order of the turns of the dispatch composites (`TenantDispatch.cs`), and `ContainsAsync`, whose default reads the whole list (D370). The host implements it. Only `UseStorageForEachTenant<TTenantSource>` and its factory overload select it (`MsgHatchBuilder.cs:461` to `514`), and a second selection of one service type fails at startup (D62).
- Only `UseSqliteTenantStores<TTenantSource>` of `MsgHatch.Data.Sqlite` keeps a storage for each tenant. The file, EF Core, and MongoDB stores keep all tenants in one storage with a tenant field, so they select no source. `src/Shared/TenantRequests.cs` checks a `tenantId` against the source only when the host registers one.
- The registry settings are the model of this phase. `IRegistrySettingsStore` is a singleton of the whole system (D114), with one implementation in each store package, a save with the revision rule of D79, and the contract base `RegistrySettingsStoreTestsBase<T>`. `IRegistryQueries` and `IRegistryCommands` have the routes of `MapMsgHatchRegistry`, the client of `UseRegistryApiClient`, and the pages Channels and Message types of `MsgHatch.AdminUI`. The events of the registry administration have the ids 2900 to 2918.
- The stored messages give no list of the tenants: a purge deletes the finished messages (D128), and a new tenant has no message yet. So this phase reads no tenant from the messages, the subscriptions, or the SQLite files.
- The EF Core tables come from one migration for each provider, which the EF Core tools make with the generator of the integration project (`docs/stores.md` section 4.9). The tool `dotnet-ef` is a download.

1. The selection of the tenant source (D393): `MsgHatchBuilder.UseTenantSource<TTenantSource>()` and its factory overload select a source of the host. `UseConfiguredTenants()` and `UseStoredTenants()` select a source of the library. Each method selects `ITenantSource` (D62), so a second selection fails at startup with the names of both methods. `UseStorageForEachTenant` gets an overload with no tenant source, which takes the selected source, and the startup validation names the three methods when no source is selected. `UseSqliteTenantStores()` gets the same overload. The overloads with a type parameter stay, and select the source of the host as before. Each selected source gets the logging wrapper of D370.
2. The configured list (D392): `UseConfiguredTenants()` binds `ConfiguredTenantOptions` from the section `Tenants` under the root of `AddMsgHatch`, by default `MsgHatch:Tenants`, with the list `Ids` (D328, D329). The source-generated validator refuses an id that `TenantId.Create` refuses, and an id that is in the list two times with the ordinal comparison. An empty list is valid. `GetTenantsAsync` gives the ids in the order of the configuration. `ContainsAsync` reads a set that the source makes again when the options change, so a reload of the configuration needs no restart.
3. The tenant registry store (D391): `ITenantRegistryStore` in `MsgHatch.Domain.Persistence`, a singleton of the whole system, as `IRegistrySettingsStore` is (D114):
   - `GetTenantsAsync` gives each `TenantEntry` in the ordinal order of the id.
   - `GetTenantAsync(TenantId)` gives one entry, or null, with a lookup by the key in the storage.
   - `SaveTenantAsync(TenantEntry)` writes with the revision rule of D79, and `DeleteTenantAsync(TenantId)` deletes, also an unknown tenant.
   - `TenantEntry(TenantId Tenant, string? DisplayName, string? Description, int Revision, DateTime LastModifiedAtUtc)`, and the public static `TenantEntryRules` with the lengths of D171.
   - A logging wrapper with the events from 2919 on, in the range of the registry administration.
   - Each `Use{Technology}Stores` registers its store, and `UseSqliteTenantStores` registers it on the system file.
4. The stored tenant source (D391): `UseStoredTenants()` selects an internal source on `ITenantRegistryStore`. `GetTenantsAsync` reads the ids of the store, so the turns keep the ordinal order of the ids. `ContainsAsync` calls `GetTenantAsync`, so the store runs one lookup by the key in its storage for each request, and no cache delays a new tenant. A host with `UseStoredTenants` and no tenant registry store fails at startup.
5. The stores of the tenants, with the patterns of phases 64 and 65 (D376, D-5, D-13):
   - In memory: a dictionary under a lock.
   - File: `{RootPath}/registry/tenants/{escaped id}.json` with `schemaVersion`, written through a temporary file and a rename, and named with `FileNames.Escape` (D359).
   - SQLite: the table `MsgHatchTenantEntry` of the core schema, made with `CREATE TABLE IF NOT EXISTS`. The new table changes no schema version, because an older instance reads no tenant table (D391).
   - EF Core: the entity `TenantEntryRow` and the table `TenantEntry`, `MsgHatchTenantEntry` on MySQL (D326), with the key `Tenant` of at most 256 characters and the collation of the options, and the migration `AddTenantEntry` of each provider from the EF Core tools.
   - MongoDB: the collection `MsgHatchTenantEntry`, with the tenant id as `_id`, so a lookup uses the index of `_id`.
   - `docs/stores.md` gets section 1.12 with the rules of the store, and sections 2 to 5 get the file, the table, and the collection.
6. The management API of the tenants (D394):
   - `ITenantQueries`: `GetTenantsAsync(TenantQuery)` gives a `TenantPage` with `Limit`, by default 100 and at most 500, and the cursor `After`, the id of the last tenant of the page before, as D377 does for the subscriptions. `GetTenantAsync(TenantId)` gives one entry or `NotFound`.
   - `ITenantCommands`: `SaveTenantAsync(TenantEntry)` and `DeleteTenantAsync(TenantId)`.
   - The in-process implementation runs `TenantEntryRules` first. With no tenant registry store, each call gives `NotFound`, as the registry commands with no writer do.
   - The list belongs to the whole system, so the commands of a tenant key give `Rejected`, as the registry commands do after B-9 of phase 64.
7. The HTTP routes (D394): `MapMsgHatchTenants(prefix = "/tenants")` in `MsgHatch.AspNetCore` maps `GET /tenants` with `limit` and `after`, and `GET`, `PUT`, and `DELETE` of `/tenants/{tenant}`. The routes act on the list of all tenants, so they take no `tenantId` and ask no `CanAccess` (D369), and the policy of the group decides. The bodies and their JSON context are in `MsgHatch.Api.Contracts`, and the route paths are the internal source `src/Shared/TenantApiRoutes.cs`.
8. The client (D394): `UseTenantApiClient` in `MsgHatch.Api.Client`, with `TenantApiClientOptions` (`BaseAddress`, `Prefix` `/tenants`, and `Timeout`), the shared setup source of H-15 of phase 65, an internal interface with `[HttpApi]`, and adapters that run `TenantEntryRules` first.
9. The admin UI (D394): the list page Tenants with `AdminListPage` and the pages of the cursor, and the edit page of a tenant with `AdminEditPage`, in `MsgHatch.AdminUI` at `/msghatch/tenants`, with a delete in `DeleteDialog`. The pages follow the rules of phases 64 and 65: sealed components, `[EditorRequired]`, the life of a page of D384, and `NavigationLock` of I-21.
10. The delete of a tenant (D395): a delete removes the entry only. The messages, the subscriptions, and the templates of the tenant stay in their storage. With a storage for each tenant, the claims no longer ask the storage of a deleted tenant, so its pending messages wait until the tenant is added again. The delete dialog tells this.
11. The examples: `ExampleApp` calls `UseStoredTenants()`, adds the tenants `north` and `south` of the traffic simulator at startup when they are missing, and maps `MapMsgHatchTenants` with the policy `TenantRegistryAdmin`. `AdminUiExample` calls `UseTenantApiClient`, and its token needs the role `TenantRegistryAdmin` for the page Tenants. `examples/ExampleApp/README.md` and `start-admin-ui.ps1` name the role.
12. The design gets section 4.26 "Tenant registry", and sections 4.15, 4.16, and 4.24 get the wrapper, the events, and the pages. Each package README gets the setup and the options table of its change.
13. `VersionPrefix` raises the minor of the version of phase 65, because this phase adds a feature. When phases 64 and 65 have the versions of their plans, the version is 0.17.0. The README of each changed package gets an entry: `MsgHatch.Domain`, `MsgHatch.AspNetCore`, `MsgHatch.Api.Contracts`, `MsgHatch.Api.Client`, `MsgHatch.AdminUI`, `MsgHatch.Data.FileSystem`, `MsgHatch.Data.Sqlite`, `MsgHatch.Data.EFCore`, `MsgHatch.Data.EFCore.SqlServer`, `MsgHatch.Data.EFCore.PostgreSql`, `MsgHatch.Data.EFCore.MySql`, and `MsgHatch.Data.MongoDb`.
14. The texts of the version in the release phase become the version of this phase (D396).

Not in this phase:
- A list of the tenants from the stored messages, the subscriptions, or the SQLite files, because a purge removes a tenant and a new tenant has no data.
- A cache of the stored tenants. Each lookup reads the store, as the owner asked. A host that needs a cache implements its own source.
- A disabled state of a tenant, or a delete that waits for the pending messages of the tenant.
- An import of the configured list into the registry.
- A storage for each tenant in the file, EF Core, and MongoDB packages.

Probes before the code depends on them:
- The EF Core tools make the migration `AddTenantEntry` of each provider with `StoreMigrationsCodeGenerator`, and the test of no pending model change of each provider package passes. When `dotnet-ef` is missing, its download needs the owner's yes.
- An instance of version 0.16.1 opens a SQLite file that has the table `MsgHatchTenantEntry`, with the version check of D376.
- `IOptionsMonitor<ConfiguredTenantOptions>` gives the new list after a change of a JSON configuration file that reloads.
- A MongoDB `Find` with a filter on `_id` uses the index `_id_` (explain).

Tests, each one failed first:
- `TenantRegistryStoreTestsBase<TStore>`: a new entry gets the revision 1, an update needs the revision before, a wrong revision and a new entry that exists give `Conflict`, a delete of an unknown tenant succeeds, a new entry after a delete starts at the revision 1 again, the list has the ordinal order of the ids, an id with an accented letter and an id with the characters that a file name escapes round-trip, two ids that differ only in case are two entries, and the lookup of an unknown id gives null. The subclasses of the memory, file, and SQLite stores and of EF Core on SQLite run in the unit tests. The subclasses of EF Core on SQL Server, PostgreSQL, and MySQL, also with the JSON column type, and of MongoDB run in the integration projects.
- `ConfiguredTenantSourceUnitTests`: the order of the configuration, `ContainsAsync` for an id that differs only in case, and the new list after a reload. `ConfiguredTenantOptionsValidatorUnitTests`: an id that is not valid, a duplicate id, and an empty list.
- `StoredTenantSourceUnitTests`: `ContainsAsync` calls `GetTenantAsync` and never `GetTenantsAsync`, the ordinal order of the list, and an error of the store.
- `MsgHatchBuilderUnitTests`: two selections of a tenant source fail at startup with both names, `UseStorageForEachTenant` with no source fails, `UseStoredTenants` with no store fails, and each selected source has the logging wrapper.
- `TenantQueriesTestsBase<T>` and `TenantCommandsTestsBase<T>`, with the in-process and the HTTP subclasses: the pages with `Limit` and `After`, the limit 500, `Rejected` for a tenant key, `NotFound` with no store, and the rules before the store and before an HTTP call.
- `TenantEndpointsUnitTests`, the tests of the contracts, the client setup, the bUnit tests of the two pages with a conflict and a delete, and the README tests of each changed package.
- The D370 routes with `UseStoredTenants` on the SQLite tenant stores: a tenant of the registry gives 200, and an unknown tenant gives 404 and makes no file.
- `ExampleApp.Tests.Unit`: the tenants `north` and `south` exist after startup. `AdminUiExample.Tests.Unit`: the page Tenants.

Commits, one for each concern, with its tests and its README entries:
1. "Plan phase 66 with D391 to D396 of the tenant registry"
2. "Select the tenant source apart from the storage" (D393)
3. "Read the tenants from the configuration" (D392)
4. "Add the tenant registry store and the stored tenant source" (D391, the store in memory)
5. "Store the tenants in the file store"
6. "Store the tenants in SQLite"
7. "Store the tenants in the EF Core stores with a migration for each provider"
8. "Store the tenants in MongoDB"
9. "Add the tenant queries and commands" (D394)
10. "Map the tenant routes and add their client"
11. "Add the tenant pages of the admin UI" (D395)
12. "Keep the tenants of the example app in the registry"
13. "Raise the version to 0.17.0"
14. "Record the commits and the checked facts of phase 66 in the plan"
15. "Record phase 66 as done in README and AGENTS.md"

Done when: the build has no errors and no warnings, all unit tests pass, `pwsh ./coverage.ps1` passes, and `pwsh ./pack.ps1` passes with 42 packages of the version of item 13. When the owner allows the run, the integration projects of the EF Core and MongoDB stores pass the new contract tests on the local containers, and the owner sees the page Tenants in `AdminUiExample`.

Commits 1 to 15 hold items 1 to 14 in the order of the plan. Commit 1 is `2b4985e`, with the old title "Plan phase 67 with D391 to D396 of the tenant registry", from before the swap of the numbers of phases 66 and 67. One more commit, "Cache the stored tenants", comes after commit 12 and before the version raise, with the decision that is now D412. After commit 15, the review of the owner added the commits of the table counts of the integration tests, the number D412 in place of D403 (phase 67 on `main` uses D403 to D411), the caching wrapper of the store, the cache diagrams and the caching rule, the two backend packages (D413), the invalidation of one tenant, and the tenant id and the Debug events of the cache log.

Checked facts (2026-12-04), on Windows 11 build 26300 with the .NET SDK 10.0.404:

| Fact | Source |
|---|---|
| The tool `dotnet-ef` 10.0.2 is installed as a global tool, so the migrations needed no download. The EF Core tools made the migration `AddTenantEntry` of the SQL Server, PostgreSQL, and MySQL packages and of the SQLite migrations of the unit tests with `StoreMigrationsCodeGenerator`, and the test of no pending model change of each package passes. | The tools, and the tests of each provider package |
| `ConfiguredTenantSource` finds a new id after a change of a JSON configuration file that reloads. After a reload with ids that are not valid, `IOptionsMonitor` throws the validation failure out of `IConfigurationRoot.Reload()`, and out of each `CurrentValue` until a valid reload, so the source gives `ValidationFailed`. | A probe test, and the test of the reload |
| An instance of version 0.16.1, a worktree of `94de4e0`, opened a SQLite file with the table `MsgHatchTenantEntry`, passed the version check of D376, and wrote a registry entry. | A probe test |
| Kestrel and the test server keep an escaped `/` of a route value as `%2F`, but unescape `%25`, so the route value `a%2Fb` can be the tenant `a/b` or the tenant `a%2Fb`. Kestrel sets the raw request target, and the test server sets none. So the tenant routes read the last segment of the raw target, and their tests run on Kestrel at the loopback address. | A probe test, and the endpoint tests |
| Each new test failed before its change or in a break run, except the tests that the open points below name. | The break runs |
| The build of the solution has no errors and no warnings. `pwsh ./coverage.ps1` ran 50 unit test projects with 8,698 passed tests, 0 failed, 2 skipped (the Linux tests of the named pipe signal on Windows), and a line coverage of 96.5 %. `pwsh ./pack.ps1` passed with 42 packages of the version 0.17.0. | The runs of 2026-12-04 |

The implementation changed the plan in these points:
- D412 and D413, on the owner's yes during the phase: `UseStoredTenants` puts the tenant registry store behind a read-through caching wrapper with the backend contract `ITenantCacheBackend`, a default backend in the process, and the backend packages `MsgHatch.Caching.Hybrid` and `MsgHatch.Caching.FusionCache`. Writes remove the list after each result, the Debug events 2932 to 2934 log the hits, the misses, and the lookups, and `ITenantCache` invalidates the list, also for one tenant. So the item "A cache of the stored tenants" of "Not in this phase" no longer holds. The owner asked for the wrapper of the store, the compatibility with FusionCache, HybridCache, and Redis, the new core packages, and the logs of the hits and misses.
- A command of a tenant key gives `Rejected`, as D394 says, through the public rule `TenantEntryRules.CheckChange`. The registry commands give `ValidationFailed` in that case, so the words "as the registry commands do" of item 6 hold for the refusal and not for the error type.
- The page of a new tenant is `TenantEditPage` at `/msghatch/tenants/new`, and `CursorPager` has the texts of its buttons, so the tenant list shows Previous and Next.
- The tenant routes read the tenant id from the raw request target (the facts above).
- The test of D370 with `UseStoredTenants` on the SQLite tenant stores is in `MsgHatch.AspNetCore.Tests.Unit`, which references the test types of the SQLite stores.

Open points for the owner:
- These tests had no break run of their own: the 400 and 415 tests of the tenant routes, the JSON and mapping tests of the tenant bodies, the rows of `TenantEntryRules` other than the length of the display name, the validator rows of the options, and the tests of the README examples. The break runs covered the code of each commit, and each break failed at least one test.
- The integration projects of the EF Core and MongoDB stores did not run, because they need the owner's yes: the new subclasses of `TenantRegistryStoreTestsBase` on SQL Server, PostgreSQL, and MySQL, also with the JSON column type, and on MongoDB, the new table lists, and the explain test of the MongoDB lookup. So the probe "A MongoDB `Find` with a filter on `_id` uses the index `_id_`" is a test that waits for that run.
- The owner checks the page Tenants in `AdminUiExample`, with a token that has the role `TenantRegistryAdmin`.
- A delete of a tenant in another process counts in the cache after the refresh interval. A change signal between the processes is a later step.
- The owner asked whether tenant ids in lower case only make the code simpler. The answer: it changes the rule of `TenantId` (D73, D114) after the freeze of phase 64, so it needs its own decision and phase.
- `MapMsgHatchTenants` maps the read and the write routes in one group with one policy. A host with a read-only role for the tenants needs a second group, which is not in this phase.

### Phase 67: SMTP email client

Goal: one email client sends through each provider that speaks SMTP, for example Office 365, the SMTP endpoint of Amazon SES, a relay of the host, and other email services. It follows the pattern of the SES and Resend clients (D398, D403 to D411).

Starting point: the commits of phase 66. The owner wrote: "Add the Smtp email client as phase 67 and make the release to an undefined phase, because there are so much to include before the release" (D398). The owner approved the plan of phase 67 with D403 to D411: "Approve the plan". The facts of the code below are from `94de4e0`, at the version 0.16.1:
- `IEmailClient` has `SendAsync(Guid messageId, EmailMessage message, CancellationToken ct)`, which gives `ErrorOr<PublishReceipt>`, and `CheckHealthAsync`, which gives `Error?`. A client returns an `Error` for each failure, and does not throw (section 4.12).
- `UseEmailClient` wraps the client in `EmailClientLoggingWrapper`, and registers `EmailTransport`. With the logging on, DI holds the wrapper, so DI does not dispose the client.
- `UseAmazonSes` and `UseResend` bind their options under the root of `AddMsgHatch` (D329), add the source-generated validator (D64), and call `ValidateOnStart`. The sender of the options applies when `EmailMessage.From` is null. A `SenderName` has at most 100 characters and no control character (D385).
- `Errors.Rejected` is permanent. `Unavailable`, `RateLimited`, and `Exception` are transient, and each transient error of a send counts toward `ErrorThreshold` of the channel (D86).
- `PublishReceipt` has only `ProviderMessageId`. `PublishTry` has `ProviderMessageId`, `ErrorCode`, `ErrorName`, and `ErrorMessage`, and no text for a success. Each store keeps the tries of an outgoing message as a JSON array with these names, and writes each try in its own code: `OutboxFile` of the file store, the SQL texts of `SqliteOutboxStore` and `SqliteManagement`, `PublishTries` of the EF Core stores into the JSON column `Tries`, and `TryDocument` of the MongoDB outbox store. `MsgHatchJson.DeserializeTries` reads the array for each store. `OutgoingMessageDetailResponse` of `MsgHatch.Api.Contracts` has the list of `PublishTry`, and `OutgoingMessagePage` of `MsgHatch.AdminUI` shows `ProviderMessageId`.
- `EmailClientTestsBase<TClient>` of `MsgHatch.Channels.Email.Tests.Unit` has the use cases of each client, with an `IEmailClientTestDriver` for each provider. The Resend unit tests drive a fake HTTP handler, so they need no network.
- The log events of SES have the ids 2100 to 2199, and the log events of Resend 3000 to 3099. No event has an id from 3500 to 3599.
- `pack.ps1` expects a package for each packable project under `src/`, so the new project needs no change of the script.

Checked facts (2026-12-04, from the API of nuget.org, the local NuGet cache, the docs of MailKit and Mailpit through Context7, GitHub, Docker Hub, and a web search):

| Fact | Source |
|---|---|
| MailKit 5.0.0 and MimeKit.Core 5.0.0 came out on 2026-11-10 with the MIT license. On net10.0, MailKit 5.0.0 depends only on `MimeKit.Core` 5.0.0 and on `System.Formats.Asn1` 10.0.0 or later. `MimeKit.Core` 5.0.0 has no dependency. | The registration API of nuget.org |
| MailKit 5 removed its last use of BouncyCastle. Its package test publishes and runs a native AOT probe, and fails when the core dependency graph has BouncyCastle. A host that needs S/MIME, DKIM, or ARC adds `MimeKit.Cryptography`. | The README and the release notes 5.0.0 of MailKit |
| MailKit 4.18.2 of 2026-10-23 depends on MimeKit 4.18.2, which depends on `BouncyCastle.Cryptography` 2.7.0. The local NuGet cache has MailKit 4.13.0 to 4.15.1 and no MailKit 5, so a build with MailKit 5 needs a download. | nuget.org, the local cache |
| The net10.0 assemblies of MailKit 4.15.1 and MimeKit 4.15.1 have the metadata `IsTrimmable` and `IsAotCompatible`. The assembly of `BouncyCastle.Cryptography` 2.6.2 has neither. | The bytes of the cached assemblies |
| `SecureSocketOptions` has `None`, `Auto`, `SslOnConnect`, `StartTls`, and `StartTlsWhenAvailable`. `Auto` and `StartTlsWhenAvailable` continue with no encryption when the server has no TLS. `StartTls` throws `NotSupportedException` when the server has no STARTTLS. | `SecureSocketOptions.cs` of MailKit |
| After an `SmtpCommandException` or a `ServiceNotAuthenticatedException` of a send, `SmtpClient` sends RSET and keeps the connection. After each other exception of a send, it disconnects. | `AsyncSmtpClient.cs` of MailKit |
| `SmtpClient.Timeout` sets the read timeout and the write timeout of the stream of the connection. | `SmtpClient.cs` of MailKit |
| `SmtpClient` throws `SmtpCommandException` when the server refuses a recipient, unless a send request of the caller changes this. In MailKit 5, a send returns `SendResult`, with the text of the last reply in `ResponseText`. | The README and the porting guide of MailKit 5 |
| When the server has no SMTPUTF8, MailKit 5 writes each domain in its IDN form (Punycode). | The release notes 5.0.0 of MailKit |
| `SaslMechanismOAuth2` logs in with a user name and an access token. The guide of MailKit for Exchange Online connects to `smtp.office365.com` on the port 587 with `StartTls`. | The README and `ExchangeOAuth2.md` of MailKit |
| Microsoft does not recommend `System.Net.Mail.SmtpClient` for new development, because it does not support many modern protocols, and names MailKit. | The page of the class on learn.microsoft.com |
| Mailpit v1.34.1 of 2026-11-30 has the MIT license. The image `axllent/mailpit` takes SMTP on the port 1025, and the web UI and the REST API on the port 8025. Mailpit has STARTTLS and implicit TLS with a certificate file, a login that accepts each user, and Chaos: an error code from 400 to 599 at the sender, the recipients, or the login, with a probability, from the start options or through the API. A message summary of the API has the list `Bcc`. | The docs of Mailpit, GitHub, Docker Hub |
| The local machine has no Mailpit image, so the first run pulls it. `Testcontainers` 4.17.0 is in the local cache. `Testcontainers.Mailpit` 4.17.0 (MIT) exists, depends only on `Testcontainers`, and is not in the local cache. | `docker images`, the local cache, nuget.org |
| Secondary sources say that Exchange Online turns off Basic authentication of SMTP AUTH by default from December 2026, and holds the final removal until 2027. A refused Basic login gives the reply `550 5.7.30`. Microsoft's own page was not confirmed. | A web search, summaries of the message center notice MC786329 |

1. The package `MsgHatch.Channels.Email.Smtp` (D403, D411):
   - The project references `MsgHatch.Channels.Email` and `MailKit`. `Directory.Packages.props` gets `MailKit` with the version `5.*` in its own item group (D317).
   - The project sets `IsAotCompatible`, the `Description` "The SMTP client of the MsgHatch email channel, on MailKit.", and the `PackageTags` `messaging;email;smtp`. It links `src/Shared/DisplayNames.cs`, as the Resend package does.
   - `MsgHatch.slnx` gets the project and its two test projects.
2. The options `SmtpOptions`, with the section key `Smtp`, so the default section is `MsgHatch:Smtp` (D329), and the internal source-generated validator `SmtpOptionsValidator` (D64). The rules across properties are in `IValidatableObject.Validate`, and each failure text follows D397:

   | Option | Type | Default | Rule |
   |---|---|---|---|
   | `Host` | `string` | none | `[Required]`. The name or the address of the SMTP server, for example `smtp.office365.com`. |
   | `Port` | `int?` | none: 587 for `StartTls`, 465 for `Implicit`, and 25 for `None` | `[Range(1, 65535)]` when it has a value. |
   | `Tls` | `SmtpTls` | `StartTls` | `StartTls`, `Implicit`, or `None` (D404). |
   | `UserName` | `string?` | none | Required with `Password`, and with a token source (D408). Not allowed with `Tls` `None` (D404). |
   | `Password` | `string?` | none | Needs `UserName`. Not allowed with a token source. The README tells the host to keep it in a secret store. |
   | `ServerCertificateThumbprint` | `string?` | none | 64 hexadecimal characters: the SHA-256 thumbprint of one certificate (D405). |
   | `SenderEmail` | `string` | none | `[Required]`, `[EmailAddress]`. |
   | `SenderName` | `string?` | none | `[MaxLength(100)]`, and no control character (D385). |
   | `Timeout` | `TimeSpan` | 30 seconds | From 1 second to 5 minutes. The read timeout and the write timeout of each command. |
   | `MaxConnections` | `int` | 2 | From 1 to 100 (D406). |
   | `IdleTimeout` | `TimeSpan` | 30 seconds | From 1 second to 10 minutes (D406). |

   The sender address follows `ResendOptions`: `"{SenderName} <{SenderEmail}>"`, with the name in double quotes when it has a special character. MimeKit writes a name with letters outside 7-bit ASCII in the encoded-word syntax of RFC 2047. The README tells the host to keep `Timeout` much shorter than `Lease` of the dispatch (section 6).
3. The connection (D404, D405): the client gives MailKit `StartTls`, `SslOnConnect`, or `None` for the three values of `SmtpTls`, and sets `SmtpClient.Timeout` from `Timeout`. .NET checks the certificate of the server against the trust store of the operating system. With `ServerCertificateThumbprint`, the client also accepts the one certificate with that thumbprint.
4. The login (D408): with no `UserName`, the client sends no AUTH. With `UserName` and `Password`, MailKit selects a SASL mechanism that the server offers. With a token source, the client asks `ISmtpAccessTokenSource.GetAccessTokenAsync` for a token for each new connection, and logs in with XOAUTH2.
5. The email (D409): the client builds a `MimeMessage` from the `EmailMessage`:
   - `From` is the address of the email, or else the sender of the options. The email gets the addresses of `To`, `Cc`, and `ReplyTo` in their headers, and the subject.
   - MailKit sends each address of `Bcc` in a RCPT TO command, and writes no Bcc header.
   - An email with a text body and an HTML body is `multipart/alternative`. An email with one body has only that part.
   - The header Message-ID is `<{outgoing message id}@{domain of the sender}>`, with the domain in Punycode.
   - `PublishReceipt.ProviderResponse` holds the text of the reply to the end of the email, with no status code. `ProviderMessageId` holds the id of a known form of that text, or null. The known forms are only the forms that the checks before the code confirm.
6. The response of the provider (D409), in the core and the stores:
   - `PublishReceipt` and `PublishTry` of `MsgHatch.Domain` get the init property `string? ProviderResponse`, so their constructors and their deconstruction do not change. `OutboxChannelWork` copies it from the receipt to the try of a success. The in-memory outbox keeps it.
   - The file store, the SQLite stores, the EF Core stores, and the MongoDB stores write `providerResponse` into the JSON of each try. `MsgHatchJson.DeserializeTries` reads a try with no `providerResponse` as null. The stored format keeps its version (section 4.13), and the EF Core packages need no migration, because the tries are in a JSON column.
   - The HTTP body `OutgoingMessageDetailResponse` has the new member through the type `PublishTry`. `OutgoingMessagePage` of `MsgHatch.AdminUI` shows the response under the id of the provider.
   - The SES, Resend, SNS, Wolverine, and SignalR clients give no response.
7. The pool of the connections (D406): the internal pool lives in the client. The client implements `IAsyncDisposable`, closes each idle connection with QUIT at its dispose, and accepts a second dispose with no effect.
8. The errors and the health check (D407):
   - The mapping of D407, with the classifiers of the host first (D141), and the error texts of D397.
   - `CheckHealthAsync` takes or opens a connection, and sends NOOP. A reply 250 gives null. Each failure gives `Unavailable`, and a cancelled token gives `OperationCancelled`.
   - The log events in the new range 3500 to 3599: 3500 `AuthenticationFailed` and 3501 `TlsFailed`, both Critical, with the status code or the name of the exception type as the reason. They never log an address, the user name, the password, or a token.
9. The setup (D60, D61): `UseSmtp(Action<SmtpOptions>? configure = null)`, and `UseSmtp<TTokenSource>(Action<SmtpOptions>? configure = null)` of D408, which registers the token source of the host as a singleton. Each one binds the options with `BindConfiguration`, adds the validator, calls `ValidateOnStart`, and registers `SmtpEmailClient` as a singleton of its own, so that DI disposes it. Then it selects the client with the factory overload of `UseEmailClient`. A host classifies more exceptions with `AddExceptionClassifier<SmtpEmailClient, TClassifier>()` (D141).
10. The integration test project `tests/MsgHatch.Channels.Email.Smtp.Tests.Integration` (D410):
    - `appsettings.json` describes the keys `MailpitIntegration:SmtpPort` and `MailpitIntegration:ApiAddress`. `Directory.Packages.props` gets `Testcontainers` with the version `4.*` in the item group of the integration tests.
    - The fixture of the plain tests uses the Mailpit of the settings, or else starts `axllent/mailpit:v1.34.1`. The fixtures of TLS, the login, and Chaos always start their own container, with a test certificate that the fixture makes and copies into the container.
    - A machine with no image of the Ryuk container of Testcontainers sets `TESTCONTAINERS_RYUK_DISABLED=true` for its run (D177).
11. The design and the docs:
    - Section 3 keeps D403 to D411. Section 4.2 gets the project, section 4.4 gets the options table and `ProviderResponse` of `PublishReceipt` and `PublishTry`, section 4.5 gets `providerResponse` in the JSON example of an outgoing message, and section 4.7 gets the setup methods.
    - `docs/stores.md` gets `providerResponse` in the tries of an outgoing message, with the rule that a try with no `providerResponse` reads as null.
    - Section 4.12 adds the SMTP client to the clients that ask the classifiers. Section 4.15 adds the SMTP client to the wrapper of `IEmailClient`. Section 4.16 gets the range 3500 to 3599.
    - Section 5.1 gets the folders, section 5.3 gets the package in the list of the AOT packages (D411), and section 5.5 gets the two test projects.
    - Section 5.6 has 45 packages. Section 6 adds SMTP to the risk "Duplicate emails": SMTP has no idempotency key, and the Message-ID of D409 lets a receiver find a duplicate.
    - The package README has the setup, the options table, the TLS modes, the login with a password and with a token source, the receipt, and the error mapping. Its examples show Office 365 with a token source, the SMTP endpoint of Amazon SES, and a relay with no TLS on the same machine. The token source of the example calls a method of the host, and names `Azure.Identity` only in its text, so the tests need no identity package.
    - The root `README.md` gets the package. The README of `MsgHatch.Channels.Email` names the SMTP client in its list of client packages. That change is only in the README, so that package gets no entry of a version.
    - `AGENTS.md` gets the project in the table of the projects, the command of the integration tests with its settings, and 45 packages in the text of the pack check.
12. `VersionPrefix` raises the minor of the version of phase 66, because this phase adds a feature. When phase 66 has the version of its plan, the version is 0.18.0. The README of the new package starts its version history with 0.18.0. The README of each package that item 6 changes gets an entry: `MsgHatch.Domain`, `MsgHatch.Data.FileSystem`, `MsgHatch.Data.Sqlite`, `MsgHatch.Data.EFCore`, `MsgHatch.Data.MongoDb`, `MsgHatch.Api.Contracts`, and `MsgHatch.AdminUI`. The texts of the version in the release phase become this version, and the texts of the release phase name 45 packages. The plan of phase 68 gets the SMTP package in its counts (D411).

Not in this phase:
- Attachments, DKIM, S/MIME, and `MimeKit.Cryptography`. The provider signs the email.
- A direct send to the mail server of each recipient. The client gives each email to one SMTP server.
- A send to the recipients that the server accepts when it refuses one recipient (D407).
- A limit of the life of a connection, or of the number of emails on one connection.
- The name of the client in EHLO, a proxy, and a client certificate.
- An idempotency key. SMTP has none, so a lost reply after the end of an email can give a duplicate (section 6).
- An SMTP client in `ExampleApp`, which keeps its log client and needs no server.
- A test against a real provider in the integration project.
- A response of the provider from the SES, Resend, SNS, Wolverine, and SignalR clients.

Checks before the code:
- With the owner's yes for the download of MailKit 5.0.0 and MimeKit.Core 5.0.0: their net10.0 assemblies have `IsAotCompatible`, and a build of the package with `IsAotCompatible` gives no warning (D411). When a warning comes from MimeKit, D411 goes back to the owner.
- The members of MailKit 5 that the code uses: the send of a `MimeMessage` and its `SendResult`, whether `ResponseText` has the status code, the properties `StatusCode` and `ErrorCode` of `SmtpCommandException`, and the exceptions of a refused login, of a server with no STARTTLS, and of a certificate that fails the check.
- The default send of MailKit 5 writes no Bcc header.
- What MailKit does with a local part with letters outside 7-bit ASCII when the server has no SMTPUTF8, and which error of D407 it gives.
- With the owner's yes for the image pull: Mailpit v1.34.1 takes a certificate file that Testcontainers copies into the container, the Chaos API changes the triggers between two tests, and a message summary lists a recipient of the envelope that no header has in `Bcc`.
- Whether the refused Basic login of Exchange Online (`550 5.7.30`) comes as a failure of the login step. With no Office 365 account, a unit test covers a reply 550 to AUTH, and the README states the expected error.
- The forms of the reply to the end of an email that hold the id of the provider (D409): Postfix and Mailpit from their docs or a test, and Amazon SES and Exchange Online from their docs, or from a real send with an account of the owner when the owner allows it. A form that no source confirms stays out of the reader, and gives a null `ProviderMessageId`.
- The source-generated JSON contexts of `MsgHatch.Domain` and `MsgHatch.Api.Contracts` write and read the init property `ProviderResponse`, which is not a parameter of the constructor of `PublishTry`.

Tests, each one failed first:
- `SmtpEmailClientUnitTests : EmailClientTestsBase<SmtpEmailClient>` with `SmtpTestDriver` on `FakeSmtpServer`: a scripted SMTP server on a TCP listener of the loopback address in the test process (D330). It has STARTTLS and implicit TLS through `SslStream`, with a self-signed certificate that the test makes with `CertificateRequest`. The class also covers:
  - The email: the data of the fake server has the sender of the options when `EmailMessage.From` is null, the To, Cc, and Reply-To headers, no Bcc header, each Bcc address in a RCPT TO command, a display name with accented letters in RFC 2047, the two bodies in `multipart/alternative`, and the Message-ID of D409.
  - The receipt (D409): `ProviderResponse` is the text of the reply to the end of the email. `ProviderMessageId` is the id of each confirmed form of the reply, and null for an unknown form.
  - The errors of D407: a reply 550 to RCPT TO gives `Rejected` and sends no data, a reply 451 to MAIL FROM gives `Unavailable`, a reply 535 or 550 to AUTH gives `Unavailable` and the event 3500, and a reply 530 to MAIL FROM gives `Unavailable` and the event 3500.
  - TLS (D404, D405): a server with no STARTTLS gives `Unavailable` and the event 3501, a certificate that is not in the trust store gives `Unavailable` and the event 3501, and the same certificate with its thumbprint in `ServerCertificateThumbprint` sends the email.
  - More errors: a closed connection gives `Unavailable`, a server that does not answer gives `Unavailable` after `Timeout`, a classifier of the host wins over the built-in mapping, and no error message has a text of a reply.
  - The pool (D406): two sends one after the other use one connection. `MaxConnections` 1 and two sends at the same time use one connection one after the other. A connection with no send for `IdleTimeout` on the `FakeTimeProvider` closes with QUIT, and the next send opens a new one. A reply 550 to RCPT TO keeps the connection, and a lost connection is not taken again. The dispose sends QUIT on each idle connection, and a second dispose does nothing.
  - The token (D408): the client asks the token source for each new connection and not for a connection from the pool. The fake server gets XOAUTH2 with the user name and the token. A source that gives an error and a source that throws give `Unavailable` and the event 3500.
  - `CheckHealthAsync`: a reply 250 to NOOP gives null, and a reply 535 to AUTH gives `Unavailable`.
- `SmtpOptionsValidatorUnitTests`: each rule of the table of item 2, and the rules across the properties.
- `SmtpExtensionsUnitTests`: the bind of `{root}:Smtp`, a value from code that wins, the default port of each TLS value, the token source of D408 with a `Password` or with no `UserName` that fails at startup, and the dispose of the client by DI.
- `PublicSurfaceUnitTests`, `PublicRecordsUnitTests`, and `ReadmeUnitTests` of the new package.
- The response of the provider (D409):
  - `OutboxStoreTestsBase.RecordTryAsync`: a try with a `ProviderResponse` reads back with it, in each subclass of the memory, file, SQLite, and EF Core stores on SQLite in the unit tests, and of the EF Core stores on SQL Server, PostgreSQL, and MySQL and of the MongoDB stores in the integration projects.
  - `MsgHatchJsonUnitTests`: a try with no `providerResponse` reads as null. The sample `OutgoingMessage.v1.json` stays as it is, so its golden test covers the data of earlier versions.
  - `OutboxDispatcherUnitTests`: the `ProviderResponse` of a receipt reaches the recorded try.
  - The tests of the contracts: the JSON of `OutgoingMessageDetailResponse` has `providerResponse`. The bUnit test of `OutgoingMessagePage` shows it.
  - The README tests of each package of item 12.
- `SmtpEmailClientIntegTests` on Mailpit:
  - An email with accented letters in the subject, the bodies, and the display names arrives with the same values. The receipt has the reply of Mailpit in `ProviderResponse`, and the id that Mailpit gives the email in `ProviderMessageId` when the checks confirm the form of its reply.
  - The To and Cc addresses arrive in their headers, and the Bcc address arrives only as a recipient of the envelope. The Message-ID of D409 arrives.
  - STARTTLS with a login arrives on a Mailpit with a test certificate and its thumbprint. Implicit TLS arrives on a Mailpit that requires TLS.
  - Chaos: `Recipient:550:100` gives `Rejected`, `Sender:451:100` gives `Unavailable`, and `Authentication:535:100` gives `Unavailable` for a send and for `CheckHealthAsync`.
  - `CheckHealthAsync` gives null on each Mailpit with no Chaos trigger.

Commits, one for each concern, with its tests and its README entries:
1. "Plan phase 67 with D403 to D411 of the SMTP email client"
2. "Keep the response of the provider with each publish try" (D409, item 6)
3. "Add the SMTP email client package with its options and setup" (D403, D404, D405, D409, D411)
4. "Map the SMTP replies and exceptions to errors" (D407)
5. "Keep a pool of the SMTP connections" (D406)
6. "Log in to SMTP with an OAuth2 access token of the host" (D408)
7. "Test the SMTP client against Mailpit" (D410)
8. "Describe the SMTP client in the design, the READMEs, and AGENTS.md"
9. "Raise the version to 0.18.0"
10. "Record the commits and the checked facts of phase 67 in the plan"
11. "Record phase 67 as done in README and AGENTS.md"

Done when: the build has no errors and no warnings, all unit tests pass, `pwsh ./coverage.ps1` passes, and `pwsh ./pack.ps1` passes with 45 packages of the version of item 12. When the owner allows the image pull, `SmtpEmailClientIntegTests` passes on Mailpit. When the owner allows the run, the integration projects of the EF Core and MongoDB stores pass the new case of `RecordTryAsync` on the local containers. When the owner wants it, the owner sends one email through a real provider, for example Office 365 with a token source or the SMTP endpoint of Amazon SES.

Commits 1 to 11 hold items 1 to 12 in the order of the plan:
1. `429834f` "Plan phase 67 with D403 to D411 of the SMTP email client"
2. `ce1b30c` "Keep the response of the provider with each publish try"
3. `778fb08` "Add the SMTP email client package with its options and setup"
4. `40395b3` "Map the SMTP replies and exceptions to errors"
5. `4d1400c` "Keep a pool of the SMTP connections"
6. `b52140e` "Log in to SMTP with an OAuth2 access token of the host"
7. `3fdf90b` "Test the SMTP client against Mailpit"
8. `460925a` "Describe the SMTP client in the design, the READMEs, and AGENTS.md"
9. `2ff5c67` "Raise the version to 0.18.0"
10. `bcb620b` "Record the commits and the checked facts of phase 67 in the plan"
11. `56275d8` "Record phase 67 as done in README and AGENTS.md"

Commits 12 to 20 come from the review of the owner (2026-12-04):
12. `e531a27` "Expect providerResponse in the stored try of the MongoDB store"
13. `289ce17` "Send again on a new connection when the server closed the idle connection"
14. `ff9ee59` "Log a failed token source with its own event 3502"
15. `d07b585` "Record the review of phase 67 in the plan"
16. `bdb7369` "Add the error types Unauthenticated and CredentialsUnavailable"
17. `f01a5fe` "Give a refused SMTP login and a failed token source their own error types"
18. `bef2424` "Send QUIT at the sync dispose of the SMTP client"
19. `93b5936` "Add the 0.18.0 entries of the subscription stores with an exact dependency"
20. "Record the answers of the owner in the plan"

Checked facts (2026-12-04), on Windows 11 build 26300 with the .NET SDK 10.0.404:

| Fact | Source |
|---|---|
| The owner allowed the downloads of MailKit 5.0.0, MimeKit.Core 5.0.0, and the image `axllent/mailpit:v1.34.1`. The restore pruned `System.Formats.Asn1`, so it needed no download. `Testcontainers` 4.17.0 came from the local cache: the cache had 1,172 package folders before and after its restore. | The restores, and the yes of the owner |
| `MailKit.dll` 5.0.0 and `MimeKit.Core.dll` 5.0.0 have the metadata `IsAotCompatible` and `IsTrimmable`. The package builds with `IsAotCompatible` and no warning. `MaxLength` and `Range(Type, ...)` of the options need the suppression of IL2026, as in the other AOT packages. | The metadata of the assemblies, and the build |
| `SendResult.ResponseText` holds the text of the reply with no status code, for example `2.0.0 Ok: queued as 4FQX2`. MailKit 5 writes no Bcc header. When the server offers `AUTH PLAIN LOGIN XOAUTH2`, a login with a password uses PLAIN. | The unit tests on `FakeSmtpServer` |
| A refused login (535, 550, or 454) gives `AuthenticationException` after MailKit tries PLAIN and then LOGIN, so a test scripts the reply to AUTH two times. A reply 530 to MAIL FROM gives `SmtpServiceNotAuthenticatedException`. A server with no STARTTLS gives `NotSupportedException`, and a certificate that fails the check gives `SslHandshakeException`. A closed connection gives `SmtpProtocolException`, and a server that does not answer gives `TimeoutException`. Both disconnect. A reply 550 to RCPT TO gives `SmtpCommandException` with `RecipientNotAccepted`, keeps the connection, and sends no DATA. A local part with letters outside 7-bit ASCII goes to a server with no SMTPUTF8 with no error. | Probe tests on `FakeSmtpServer` |
| A client that reads `IOptions<SmtpOptions>.Value` in its constructor makes the startup validation fail two times, because the setup validation of MsgHatch resolves the client. So the client reads the options at each call, as the Resend client does. | The startup test |
| A server that closes an idle connection of the pool with no reply gives `IOException` at the next send, and a reply 421 to MAIL FROM gives `SmtpCommandException` 421 `SenderNotAccepted`. MailKit disconnects in both cases. A closed connection with no reset gives `SmtpProtocolException`. MailKit 5 has no `OnSenderAccepted`, so the client cannot see how far a send went. | Probe tests on `FakeSmtpServer`, and the metadata of `MailKit.dll` 5.0.0 |
| The reply to the end of an email: Postfix and Mailpit give `250 2.0.0 Ok: queued as {id}`, with the id of the Mailpit database. The SMTP interface of Amazon SES gives `250 Ok {message id}`. No Microsoft page confirms the form of Exchange Online, so it gives a null id. Microsoft confirms the reply `550 5.7.30 Basic authentication is not supported for Client Submission`. | The source of Mailpit, the docs of Amazon SES, and a blog post of Microsoft |
| Mailpit v1.34.1 gives STARTTLS and implicit TLS with the PEM certificate and the PKCS #8 EC key that Testcontainers copies into the container. `/readyz` answers when Mailpit is ready. `MP_SMTP_AUTH_ACCEPT_ANY` keeps the user name of the login in `Username`. `PUT /api/v1/chaos` changes the triggers between two tests. `MessageID` has no angle brackets. The text and the HTML arrive with no change. | `SmtpEmailClientIntegTests` |
| Mailpit writes each recipient of the envelope that no To or Cc header has into a Bcc header of its stored copy. So the integration test cannot see a Bcc header of the client, and the unit test on `FakeSmtpServer` checks the data. | A probe test |
| The source-generated `DeliveryEndpointJson` writes and reads the init property `PublishTry.ProviderResponse`. | The test of the contracts, which fails with `[JsonIgnore]` |
| Each new test failed before its change or in a break run. The break runs failed only the targeted tests: 16 in commit 3, 15 in commit 4, 23 in commit 5, 20 in commit 6, 8 on Mailpit in commit 7, and the README check in commit 8. In the review, a store with no `providerResponse` failed the shape test and the contract case on MongoDB. The 4 break runs of the retry in commit 13 failed 4, 1, 1, and 5 tests, and the 2 break runs of the event 3502 in commit 14 failed 2 and 4 tests. With only the fields of commit 16, the tests of `Errors.Find`, of the HTTP status, and of `ErrorTypeBody` failed in 3 projects. Before commit 17, 8 unit tests and 2 Mailpit tests of the new types failed. A sync dispose with no QUIT failed the 3 tests of commit 18. | The break runs |
| The build of the solution has no errors and no warnings. `pwsh ./coverage.ps1` ran 53 unit test projects with 9,007 passed tests, 0 failed, 2 skipped, and a line coverage of 96.5 %. `pwsh ./pack.ps1` passed with 45 packages of the version 0.18.0. Its only warnings are the 4 warnings of the example projects with no packaging, as before phase 67. No run downloaded a package: the cache had 1,172 package folders before and after each run. `SmtpEmailClientIntegTests` passed with 12 tests on Mailpit v1.34.1. | The runs of 2026-12-04 |
| The integration projects of the stores ran on the local containers: the EF Core base project passed 1,008 tests, SQL Server 789, PostgreSQL 810, and MySQL 459. MongoDB failed 1 of 407 tests, because the test of the stored shape of a try did not expect `providerResponse`. With commit 12, MongoDB passed 407 tests. Each image was local, so Testcontainers needed no download. | The runs of 2026-12-04, in the review |
| MailKit 5 catches a failed QUIT in `Disconnect(true)` itself, on a closed connection and after a timeout. So the filter of a failed QUIT in the pool is a guard of the dispose (CA1065), and a break run of it fails no test. | Break runs on `FakeSmtpServer` |
| After the answers of the owner, a build of the solution with no incremental step has no errors and no warnings. `pwsh ./coverage.ps1` ran 53 unit test projects with 9,024 passed tests, 0 failed, 2 skipped, and a line coverage of 96.5 %. The SMTP unit project has 141 tests. `pwsh ./pack.ps1` passed with 45 packages of the version 0.18.0, with only the 4 warnings of the example projects. `SmtpEmailClientIntegTests` passed with 12 tests. No run downloaded a package: the cache had 1,172 package folders before and after. | The runs of 2026-12-04, in the review |

The implementation changed the plan in these points:
- 45 packages in place of 43, because phase 66 added the cache packages `MsgHatch.Caching.Hybrid` and `MsgHatch.Caching.FusionCache` after the plan (D412, D413). The version 0.18.0 follows 0.17.1 of phase 69.
- `EmailClientTestsBase` asserts only `ProviderMessageId` of the receipt, because the SMTP receipt also has a response.
- A `UserName` with no `Password` and no token source fails at startup, because the table of item 2 has no rule for a user name alone.
- `UseSmtp` sets the default port of `Tls` with `PostConfigure`, so `IOptions<SmtpOptions>` gives the port.
- The client also implements `IDisposable`, as the dispatch signals do, so a sync dispose of the service provider does not throw.
- The client gets the token before the connect, so a failed token source opens no connection. An exception of the source goes to the classifiers of the host first (D407).
- The owner changed these decisions in the review:
  - A send or a health check uses a new connection one time when the server closed an idle connection (D406).
  - A failed token source gives the Critical event 3502 with its own message, in place of the event 3500 of a refused login (D407, D408).
  - `Errors` gets the transient types `Unauthenticated` (401) and `CredentialsUnavailable` (424), with the HTTP status 503 (D440). A refused login gives the first, and a failed token source gives the second.
  - The sync dispose sends QUIT with the sync `Disconnect` of MailKit (D406).
  - The 4 subscription store packages with an exact dependency on a changed data package get an entry 0.18.0, and `AGENTS.md` gets the rule (D372).
- The open step of the pool gives `ErrorOr<SmtpClient>`, so an error of the token source reaches the send with no exception type of its own.
- The README examples of Office 365, of the SMTP interface of Amazon SES, and of a relay came with commits 6 and 8.
- The four subscription store packages with an exact dependency on a changed data package get no README entry, as in phase 66, because item 12 does not list them.

Open points for the owner:
- The integration tests have no test of XOAUTH2, because the Mailpit tests log in with a password. The unit tests on `FakeSmtpServer` cover the token source.
- `pwsh ./coverage.ps1 -IncludeIntegration` did not run, and no email went through a real provider.
- D440 has the number after the plan of phase 72 (D430 to D439), because phase 70 took D414 on `main`. The merge renumbers it when another plan takes D440.
- Phase 66 changed the data packages for the tenant registry, but the subscription store packages with an exact dependency have no entry 0.17.0.

### Phase 68: AOT for the other packages

Goal: each package outside the API boundary whose code and dependencies allow it is AOT-compatible, and a check in the workflow keeps it so. The design records why each other package is not (D237, D399 to D402).

Starting point: the commits of phase 67. The owner asked: "Investigate and report which packages would be ready for AOT and which ones would need only small changes to make them AOT ready", then "Yes, plan phase 68", and then "does AOT ready packages have a unit or other test ensuring they stay AOT ready, so protecting from a regression?". The owner approved the plan of phase 68 with D399 to D402: "Approve, record it". Today the build is the only guard: `IsAotCompatible` turns on the analyzers, and `TreatWarningsAsErrors` makes each warning an error. No check reads the dependencies, and no check finds a removed flag.

Checked facts (2026-12-04, on a copy of `9efa408` in a temporary folder, with the local NuGet cache as the only source):

| Fact | Source |
|---|---|
| A build of the 27 packages outside the API boundary with `IsAotCompatible=true` gives warnings in 10 packages: `MsgHatch.AspNetCore` 46, `MsgHatch.Data.EFCore` 21, `MsgHatch.Templates.Liquid` 4, `MsgHatch.Subscriptions.Data.EFCore` 2, and 1 each in `MsgHatch.Channels.Email`, `MsgHatch.Channels.Broker`, `MsgHatch.Channels.Email.AmazonSes`, `MsgHatch.Channels.Email.Resend`, `MsgHatch.Data.MongoDb`, and `MsgHatch.Data.Sqlite`. | The probe build |
| A trimmed, self-contained publish of a probe app that roots the 27 packages gives IL2104 for Fluid, Parlot, MongoDB.Driver, MongoDB.Bson, Microsoft.EntityFrameworkCore, Microsoft.EntityFrameworkCore.Relational, Microsoft.EntityFrameworkCore.SqlServer, Microsoft.Data.SqlClient, System.Configuration.ConfigurationManager, Npgsql.EntityFrameworkCore.PostgreSQL, Microting.EntityFrameworkCore.MySql, and Microsoft.Extensions.Caching.Hybrid. The AWS SDK, RabbitMQ.Client, FusionCache, Microsoft.Data.Sqlite, and the Wolverine code that the broker client reaches give none. | The probe publish |
| The IL2104 of HybridCache comes from its default JSON serializer. `UseHybridSubscriptionCache` adds its own serializer for its entries. | The probe publish, `HybridSubscriptionCacheExtensions.cs` |
| With the fixes of items 2 to 4, the 6 packages build with 0 warnings. With the attribute of item 2 removed again, the build gives IL2091. | The probe build |
| A build with a global `IsAotCompatible=true` runs the analyzer with no rule on, unless the restore of the project had the same property. So a probe restores and builds with the same properties. | The probe build |
| The native AOT compile needs the C++ linker of Visual Studio on Windows. The trimmed publish needs no linker. | The probe publish |
| The core routes read and write each body with a `JsonTypeInfo`, so the request delegate generator is enough for them. The host calls `AddSignalR` for the traffic hub, so the JSON context of the hub belongs to the setup of the host. | `DeliveryRoutes.cs`, `RegistryRoutes.cs`, `TrafficEndpoints.cs` |

1. The packages that are ready set `IsAotCompatible` `true` in their own project files (D399): `MsgHatch.Channels.SignalR`, `MsgHatch.Channels.Broker.AmazonSns`, `MsgHatch.Data.FileSystem`, `MsgHatch.Subscriptions.Data.FileSystem`, `MsgHatch.Subscriptions.Data.Sqlite`, `MsgHatch.Dispatch.NamedPipes`, `MsgHatch.Dispatch.RabbitMq`, `MsgHatch.Subscriptions.Caching.FusionCache`, and `MsgHatch.Subscriptions.Caching.Hybrid`.
2. `UseEmailClient<TClient>`, `UseBrokerClient<TClient>`, and `UseSqliteTenantStores<TTenantSource>` give their type parameter `[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)]`, as the rule of `AGENTS.md` asks for a type parameter that reaches `ActivatorUtilities`. `MsgHatch.Channels.Email`, `MsgHatch.Channels.Broker`, and `MsgHatch.Data.Sqlite` then set the flag.
3. `SenderName` of `AmazonSesOptions` and of `ResendOptions` gets the suppression of IL2026 with the justification of `TestDeliveryOptions.RedirectTo`: the source-generated validator checks `MaxLength` with no reflection. `MsgHatch.Channels.Email.AmazonSes` and `MsgHatch.Channels.Email.Resend` then set the flag.
4. `MsgHatch.AspNetCore` sets `EnableRequestDelegateGenerator` `true`, as the other two `.AspNetCore` packages do, and then sets the flag. Its README shows the setup of the traffic hub for an AOT host: `AddSignalR().AddJsonProtocol(...)` with `TrafficHubJson.Default` first in the resolver chain.
5. The other packages keep no flag, and section 5.3 lists each one with its cause (D400, D401): the 8 EF Core packages, the 2 MongoDB packages, `MsgHatch.Templates.Liquid`, and `MsgHatch.Channels.Broker.Wolverine`.
   - Each public setup method of the 8 EF Core packages, the 2 MongoDB packages, and `MsgHatch.Templates.Liquid` gets `[RequiresUnreferencedCode]` and `[RequiresDynamicCode]` (D400). The message names the dependency and the cause, for example "The MongoDB driver is not trim-safe, so the MongoDB stores of MsgHatch do not support trimming or native AOT."
   - `MsgHatch.Channels.Broker.Wolverine` gets no attribute, because its own code and the Wolverine code that it reaches give no trim warning (D401).
6. The check (D402): the script `aot-check.ps1` and the probe app `tests/AotProbe`:
   - The script has the list of the AOT packages: the 15 packages of the API boundary, the 15 packages of items 1 to 4, and `MsgHatch.Channels.Email.Smtp` of phase 67 (D411), 31 packages in all.
   - It fails when a package of the list has no `IsAotCompatible` `true`, or when a package outside the list sets it. It reads the property with `dotnet msbuild -getProperty`.
   - It fails when the references of the probe app differ from the list. The probe app references each package of the list, and roots it with `TrimmerRootAssembly`.
   - It publishes the probe app trimmed and self-contained for the runtime identifier of the machine, and fails on each IL warning that its list of allowed warnings does not have. That list has one entry: IL2104 of `Microsoft.Extensions.Caching.Hybrid`, with the reason of the checked facts.
   - The workflow runs the script after `pack.ps1`. The first local run downloads the runtime packs of the SDK, so it needs the owner's yes.
   - `tests/AotProbe` is in `MsgHatch.slnx`, is not packable, and has no test.
7. The design: D237 and the list of section 5.3 get the 15 packages, and section 5.6 gets the script and its step of the workflow. `AGENTS.md` gets the list of the AOT packages in the rule of the API boundary, and the command of the script.
8. `VersionPrefix` raises the minor of the version of phase 67, because 15 packages become AOT-compatible, and 11 packages get the attributes of item 5. When phases 66 and 67 have the versions of their plans, the version is 0.19.0. The README of each of the 15 packages of items 1 to 4 and of the 11 packages with the attributes of item 5 gets an entry.
9. The texts of the version in the release phase become the version of this phase.

Not in this phase:
- AOT for the packages of item 5. A later phase can replace a dependency, for example the Liquid engine, or follow a version of EF Core with full AOT support.
- A native AOT publish in the workflow (D402).

Checks before the code:
- Whether WolverineFx makes its handler code at run time, and whether its documentation names native AOT (D401).
- Whether the request delegate generator changes a status code or a body of an endpoint of `MsgHatch.AspNetCore`. The endpoint tests of the package show it.
- Whether the traffic hub sends each of its messages when the resolver chain has only `TrafficHubJson.Default` and the reflection of System.Text.Json is off.

Tests, each one failed first:
- The build is the test of items 1 to 4. With the attribute of item 2, the suppression of item 3, or the switch of item 4 removed, the build of the package fails with IL2091, IL2026, or IL2026 and IL3050.
- `aot-check.ps1`: a package of the list with its flag removed fails the script, and `MsgHatch.Templates.Liquid` added to the list fails the publish with IL2104 of Fluid. These changes are not committed.
- The endpoint tests of `MsgHatch.AspNetCore` pass with the request delegate generator.
- The options validator of the SES client and of the Resend client gives `ValidationFailed` for a `SenderName` of 101 characters, with the suppression in place.
- A unit test of each package with the attributes of item 5 checks that each public method of its setup classes has both attributes.
- The README tests of the 26 changed packages.

Commits, one for each concern, with its tests and its README entries:
1. "Plan phase 68 with D399 to D402 of AOT for the other packages"
2. "Make the packages with clean dependencies AOT-compatible"
3. "Annotate the type parameters of the client and tenant source setups for AOT"
4. "Suppress the MaxLength warning of the email sender names"
5. "Generate the request delegates of the delivery and registry routes"
6. "Check the AOT packages and their dependencies in the workflow"
7. "Mark the setup methods of the packages that a dependency blocks from AOT" (D400)
8. "Record why the other packages are not AOT-compatible"
9. "Raise the version to 0.19.0"
10. "Record the commits and the checked facts of phase 68 in the plan"
11. "Record phase 68 as done in README and AGENTS.md"

Done when: the build has no errors and no warnings, all unit tests pass, `pwsh ./coverage.ps1` passes, `pwsh ./pack.ps1` passes with 45 packages of the version of item 8, `pwsh ./aot-check.ps1` passes, and the CI run of the last commit passes with the new step.

### Phase 69: Context ids of the log events

Goal: each log event of the library projects holds the meaningless ids of its fact, so a log query finds the events of one tenant, company, user, subscription, message, message type, or channel (D37). Each log call stays free of allocations.

Starting point: the commits of phase 66, at the version 0.17.0. During phase 66 the owner changed D37: "Logs should contain the tenantId where it is available", and "Change that D37 to allow meaningless Ids in logs to help diagnosing execution and investigating issues." Then the owner asked: "Review all logging related codes in all MsgHatch library projects and align to this updated rule to include necessary contextual info, like IDs of tenant, company, channel, subscription, msg, and user if it's not a PII like an email address.", and "Keep logging code as efficient as we can, try to keep it allocation-free". An inventory of the 205 events of the 30 log files of `src` came first. This phase comes after phase 66 and before phases 67 and 68, and takes the next free number. Phases 67 and 68 raise the minor of 0.17.1, so their versions stay 0.18.0 and 0.19.0.

Done (status: done, version 0.17.1):

1. The rule (D37, section 4.16): an event holds each id of its fact that the code has. A delivery target gives its id as `UserId` or as `CompanyId` by its kind. A filter of a query counts only when it names one thing, and a list of ids gives its id only when it has one id. No event holds an address, a payload value, rendered text, a template text, channel settings, a note, or a domain event. No metric tag and no span attribute changed.
2. The property names: `CompanyId`, `UserId`, `SubscriptionId`, `MessageId` for a received message, `OutgoingMessageId`, `MessageType`, and `Channel`. A new tenant property is `Tenant`, as in each event of the same flow. The traffic event 3402 has `Company`, as the watch events 3403 and 3404 have.
3. `MsgHatch.Domain`:
   - The send of the transport (1350, 1351), the record of a try (1306, 1307), and the dispatch exception (1400) hold `MessageId` of the received message, `MessageType`, `UserId`, and `CompanyId`. The internal `TargetLogIds` gives the user id and the company id of a target.
   - The add of the outbox (1300, 1301) holds the received message and the type of the first message.
   - The management events of the inbox (1214, 1215), the outbox (1318, 1319), and the delivery (1800, 1801, 1803) hold the id of the call and the ids of the filters, through the internal `MessageLogIds`. A failed pause or resume (1801) holds the channel.
   - The failed notify of the dispatch signal (1010) holds the received message, its type, its tenant, and its flags. The skipped route (1012) and the failed route (1013) hold `UserId` and `CompanyId` of the target. The failed traffic call (3402) holds the company of the watch.
4. `MsgHatch.Subscriptions`: the store events of a query and a count (1102, 1103, 1140, 1141) and the manager events of the lists (1122 to 1125, 1142, 1143) hold `MessageType`, `CompanyId`, and `UserId` of the filters. The read (1104, 1126), the add and the create (1106, 1107, 1128, 1129), and the update (1108, 1109, 1130, 1131) hold the type, the channel, and the company and the user of the owner. The company events of the recipient directory (1114 to 1117) hold `CompanyId`. The opt-out (1118) holds the user or the company of the target. The cache backend failure (1135) holds the type and the owner. The traffic lookup failure (1138) holds `UserId`. The verifier (1136, 1137) holds the message type of the request.
5. `MsgHatch.Templates`: each of its 29 events got an id. The events of a template (2000 to 2003, 2008 to 2013, 2016, 2019, 2020, 2023 to 2032) hold `CompanyId` of the template scope. The lists of the templates (2014, 2015, 2017, 2018) hold `MessageType` and `CompanyId` of their filter, and the list of the declared parts (2021, 2022) holds `MessageType` of its filter.
6. The channels: the broker publish (2300, 2301) holds the tenant. The Resend event 3000 holds the HTTP `Status` as a number and the error name as `Reason`.
7. The calls that did work when the level was off:
   - The event 1803 makes the text of its filters only when the logger writes the level Information.
   - The router reads its opt-outs for the event 1118 with an index, so the loop allocates no enumerator.
   - The event 3000 makes no text of the status.
   - The pipeline resolves its logger one time for each scope, at its first record, and no longer with each record.
8. The comments that cited D37 as a ban of the user id and the company id now state the new rule.
9. The tests: each event that got an id has an assertion of the property with `GetStructuredStateValue`. The test of the filters of 1803 now expects the user id of the target. The tests of the subscription client and of the template client now expect the ids in the events of the logging wrapper, and no id in the HTTP log of the client.
10. `VersionPrefix` 0.17.1, with an entry in the READMEs of `MsgHatch.Domain`, `MsgHatch.Subscriptions`, `MsgHatch.Templates`, `MsgHatch.Channels.Broker`, and `MsgHatch.Channels.Email.Resend`. The public API did not change, because each log class is internal.
11. The design: sections 4.15, 4.16, 4.19, and the section of the HTTP clients get the rule and the property names.

Events with no change, and why:
- 1802 and 1804: a pause, a resume, a delete of the test data, and a purge act on all tenants through `TenantKey.None` only (D106), so the tenant of the key is always null.
- 1402: the down state belongs to the whole channel.
- 2100, 2310, and 3000: the fact is the account, the topic, or the API key, so the message id that found it is not an id of the fact.
- 2004 to 2007: `IEmailClient.SendAsync` has no tenant, and the channel is the event itself.
- 1004 to 1009: the wrapper of `INotificationService` has only the CLR name of the event type, and not its message type.
- 1105 and 1127: a failed read has no subscription to read the owner from. The events hold the subscription id.
- 1112 and 1113: the users are a list, so the events hold the count.
- The events of the data packages and of the dispatch signals: no id is in scope.

Checked facts (2026-12-04):

| Fact | Source |
|---|---|
| The analyzer rule CA1873 flagged a method call as an argument of the log calls of the level Debug and of a level parameter, and not of the levels Warning and Error. The build makes it an error. A property, a conditional access, and a local pass. So `TargetLogIds.Of` runs before the log call. | The build of `MsgHatch.Domain` |
| `MsgHatch.Domain.Tests.Unit` passed with 2,204 tests, `MsgHatch.Subscriptions.Tests.Unit` with 576, `MsgHatch.Subscriptions.Api.Client.Tests.Unit` with 169, `MsgHatch.Templates.Tests.Unit` with 440, `MsgHatch.Templates.Api.Client.Tests.Unit` with 159, `MsgHatch.Channels.Broker.Tests.Unit` with 72, `MsgHatch.Channels.Broker.AmazonSns.Tests.Unit` with 129, and `MsgHatch.Channels.Email.Resend.Tests.Unit` with 94, each with 0 failed. | The runs of each project |
| `dotnet build MsgHatch.slnx` gave 0 errors and 0 warnings. | The build of 2026-12-04 |
| The break runs passed a null, an empty Guid, or another value in place of each new id. They failed 31 tests of `MsgHatch.Domain.Tests.Unit`, 32 of `MsgHatch.Subscriptions.Tests.Unit`, 1 of the subscription client, 35 of `MsgHatch.Templates.Tests.Unit`, 1 of the template client, 2 of the broker, and 3 of Resend, each with `Assert.Equal`, and only the new or changed tests. | The break runs |

Commits:
1. `e10918d` "Log the context ids of the delivery events"
2. `a4b3dc4` "Log the context ids of the subscription events"
3. `0f06730` "Log the tenant of a broker publish and the status of a Resend key error"
4. `dbc5606` "Log the company of the template scope in the template events"
5. `2aede42` "Raise the version to 0.17.1"
6. `007385f` "Name the template events with the company id exactly in the README"
7. "Record phase 69 of the context ids of the log events"

Open points for the owner:
- No benchmark ran for the allocation fixes. A unit test in the Debug build cannot count the allocations of an async wrapper (the lessons of `AGENTS.md`), so the fixes have no test of their own.
- `pwsh ./coverage.ps1`, `pwsh ./pack.ps1`, the unit test projects that this phase did not change, and the integration projects did not run.
- The tenant property of the new events is `Tenant`, as in the other events of the same flow, and not `TenantId`.

### Release 1.0.0

The release has no phase number yet. It comes after each phase that the owner adds before the publish, and it gets the next free number when it starts (D398). In this section, "this phase", "phase N", and `phase-N` mean the release phase with that number.

Goal: the 45 packages get the first stable version 1.0.0, and go to nuget.org after the owner approves the publish. From 1.0.0 on, a breaking change raises the major version, and each pack compares the public API with the published 1.0.0 (D335).

Starting point: the commits of phases 65 to 68, and of each phase that the owner adds before the publish (D356, D366, D371, D382, D396, D398, D399). The plan of this phase had the number 57. The owner moved it after the fix phase 60, phase 61, phase 62, the fix phase 63, the API freeze of phase 64, and the fix phase 65, so no phase has the number 57. The texts of phases 58 and 59 still call this phase "phase 57". The facts below are from phase 59, at version 0.11.0, when 1.0.0 got the traffic monitoring:
- `pack.ps1` passes with 42 packages. A test pack at 1.0.0 of the commit `04295e3` passed with 0 warnings and no prerelease dependency.
- The job `publish` of the workflow publishes a tag `v<version>` through trusted publishing, in the environment `nuget` with the owner as the required reviewer (D309).
- nuget.org has the trusted publishing policy of `build.yml` and the environment `nuget`, with the scope "Push new packages and package versions" and the glob `MsgHatch.*`. nuget.org reserved the id prefix `MsgHatch` for the owner.

1. `VersionPrefix` becomes 1.0.0 (D335). No library code changes. The README of each of the 45 packages gets the entry 1.0.0: "First stable version. The public API, the configuration keys, and the stored data of 0.18.0 do not change. From this version on, a breaking change raises the major version."
2. The compatibility promise of D335 goes into the design (D307 and section 5.6) and into the version rules of `AGENTS.md`:
   - A breaking change of the public API raises the major. The rule "Before 1.0.0, a breaking change raises the minor" goes away.
   - A new member of a public interface that a host or a package can implement, for example a store, a transport, a dispatch signal, or a template engine, gets a default implementation when a correct default exists. With no correct default, the member waits for the next major version.
   - Each 1.x version reads the data that an earlier 1.x version wrote (`docs/stores.md`). A schema change comes with a migration in the provider packages.
   - A removed or renamed configuration key, HTTP route, or member of an HTTP body is a breaking change.
3. Section 5.6 of the design gets the release steps:
   - Before the tag: the CI run of the commit passes, and each integration project of `AGENTS.md` passes on the local servers and accounts of the owner.
   - The owner pushes the tag `v1.0.0`, and approves the job `publish`.
   - Fallback: when nuget.org refuses a new package id with 403, the owner creates a scoped API key with the scope "Push new packages and package versions", the glob `MsgHatch.*`, and an expiry of 1 day, and pushes the packages of the artifact `packages` of the run. `--skip-duplicate` makes a push after a partial push safe.
   - After the publish, the owner checks the page of each package on nuget.org: the README, the icon, the dependencies, and the symbols.
   - The step of the prefix reservation goes away, because nuget.org reserved the prefix.
4. After the publish, `PackageValidationBaselineVersion` becomes 1.0.0 in `Directory.Build.props`, and the example of section 5.6 becomes 1.0.0. A new library project sets an empty baseline in its project file until its first publish, and `AGENTS.md` gets this rule.
5. Describe the phase: the root `README.md` with the install from nuget.org, and `AGENTS.md`.

Checks before the code:
- Whether the package validation with a baseline reports a new interface member that has a default implementation. If it does, the rule of item 2 does not work.
- What `dotnet pack` does with a baseline version for a package that is not on nuget.org yet, so that item 4 has the right rule for a new package.
- Whether a pack with a baseline reads nuget.org at each run, and what it does with no network.
- Whether the Microsoft documentation now says if trusted publishing can push a new package id.

Tests: the phase changes no library code, so it adds no test. The README tests and `pack.ps1` cover the version entries and the packages. For item 4, a public member removed in a local copy makes `pack.ps1` fail with a compatibility error. That change is not committed.

Commits:
1. "Set the first stable version 1.0.0"
2. "Describe the compatibility promise and the release steps of 1.0.0"
3. "Record the commits and the checked facts of phase N in the plan"
4. "Record phase N as done in README and AGENTS.md"
5. "Compare each pack with the published 1.0.0"

The plan of this phase and D335 are in their own commit before commit 1. After commit 4, the owner runs the integration tests, pushes the tag `v1.0.0` on commit 4, and approves the publish. Commit 5 follows the publish, and the tag `phase-N` goes on commit 5.

Done when: the build has no errors and no warnings, all unit tests pass, `pwsh ./coverage.ps1` passes, `pwsh ./pack.ps1` passes with 45 packages of 1.0.0, the integration tests pass on the machine of the owner, nuget.org lists the 45 packages of 1.0.0 with their symbols, and after commit 5 `pack.ps1` passes against the baseline and fails for the local copy with a removed public member.

### Later phases

These items are on the roadmap with no detailed plan yet. Each one becomes its own phase with the same rules:
- The SES, Resend, and SNS clients give `Errors.Unauthenticated` for refused credentials, for example a refused API key, in place of `Unavailable` (D440).
- A template store in a database, for example SQLite, EF Core, or MongoDB, with `ITemplateWriter` (D218), so that a written template survives a deployment that replaces the template folder.
- Pages for the partials of the Liquid engine in the template admin UI (D365): a list of the partials of a store, and the editor for a new or a saved partial, with a field for its name.
- A general block builder for HTML email templates, as an editor package that knows no engine (D240), for example `MsgHatch.Templates.Builder.AdminUI`:
  - Layout blocks (section, columns, text, button, image, and spacer) and data blocks (variable, repeat, and condition). The builder writes email HTML with tables and inline styles.
  - Each engine package gives a syntax adapter that writes and reads its data blocks: Liquid with `{{ Name }}`, `{% for %}`, and `{% if %}`, and the placeholder engine with `{{Name}}` only. The placeholder engine has no repeat and no condition, so the builder hides those blocks for it.
  - The builder stores no block model. It reads the model again from the template text: each block has a marker, for example a `data-msghatch-block` attribute, and the adapter reads the data blocks. A region with no valid marker becomes a raw HTML block, so a hand edit of the text does not break the other blocks.
  - The variable names come from the server, for example from the sample payload of D254, with no reflection that breaks AOT (D237).
  - The edit page offers the builder and the raw editor for one part, so the extension point of D240 changes from one editor for each engine to a choice of editors.
  - The markers are needed only in the text of the template store. An email client can remove them from a sent email, because the builder never reads a sent email.
  - The phase checks the license of each JavaScript library that it uses.
- SMS and push channels.
- Batched try records: one store call records the tries of several sent messages, for more throughput on one channel.
- More direct broker clients, one for each SDK, with the same pattern as SNS: `Azure.Messaging.ServiceBus`, `Confluent.Kafka`, and `RabbitMQ.Client`.
- More framework clients: Rebus, SlimMessageBus, and `MsgHatch.Channels.Broker.MassTransit` on MassTransit 8 (section 6). SlimMessageBus is a light publish abstraction with transport plugins. Its phase first checks that the client uses no outbox of SlimMessageBus.
- A Redis dispatch signal, for example `MsgHatch.Dispatch.Redis`, with the pattern of the MongoDB, RabbitMQ, and PostgreSQL signals (D190, D303, D305, D334):
  - The signal sends its wakes through Redis pub/sub. Pub/sub keeps no message, so a process that is not connected loses the wake. The poll stays required (D190), so a lost wake only delays a dispatch until the next poll.
  - The item adds no Redis store. A store in Redis cannot share the transaction of the host (D331), and by default Redis writes its data to disk only in periodic snapshots.
  - The client is `StackExchange.Redis`. The phase checks the license of each server that it supports: Redis 7.4 and later is RSALv2 or SSPLv1, Redis 8 also offers AGPLv3, and the fork Valkey is BSD.
- An opt-in tenant tag on the metrics, as D133 allows, for the dashboards of a host with few tenants:
  - An option of the telemetry, off by default, adds the tag `msghatch.tenant` to each instrument that has a message. A message with no tenant gets no tag. The default stays as D133 says, so the option is no breaking change, and the version raises the minor.
  - The OTel .NET SDK keeps at most 2,000 tag combinations for each metric by default, and merges the rest into one overflow series with no error. The README of the option names this limit, and gives the number of tenants that it allows for the instruments of the host.
  - The tenant id then goes to the metrics backend of the host. The README tells this before the host turns the option on.
  - The metrics get no company tag and no user tag. The company is not on the messages, so a tag needs a lookup in the recipient directory for each try. A user id or a company id makes the number of series grow with no limit, and sends customer ids to the backend. A view of one company uses the traffic wrappers of phase 58 and the access rules of the host.
- The give-back of the claimed messages that did not start, at a stop of the host. Today, each dispatch loop keeps up to `QueueCapacity` claimed messages (16 by default) that no worker started, and these messages stay leased until their lease ends (`Lease`, 60 seconds by default). The item needs no breaking change (item 2 of the release phase), so a minor version after 1.0.0 can add it:
  - `IInboxDispatchStore` and `IOutboxDispatchStore` get `ReleaseAsync(messages, nowUtc, ct)`. For each message whose stored lease end equals the lease end of its claim (D373), the store sets `NextTryAtUtc` to `nowUtc` and ends the lease. It adds no try, and keeps `TryCount`, `LastTryAtUtc`, `LastError`, and the status. A message was due at its claim, so the release makes it due again at once.
  - The default implementation of `ReleaseAsync` does nothing. So a store of another storage keeps the behavior of today: the message is due again when its lease ends.
  - The logging wrappers, the traffic wrappers, and the tenant dispatch stores forward the call, as `TenantSourceLoggingWrapper` forwards `ContainsAsync`. With no forward, the default hides the release of the inner store. The tenant dispatch stores group the messages by tenant.
  - The memory, file, SQLite, EF Core, and MongoDB stores implement it, and `docs/stores.md` gets the rule. The memory outbox puts each message back into its index of A-17 (phase 65).
  - At a stop, `DispatchLoop` releases in one call each message that `ProcessAsync` did not get: the messages in the work queue, and a message that a worker took after the stop. `RunOnceAsync` releases each message that `Parallel.ForAsync` did not start. A message whose pipeline or send started is never released.
  - The call uses the token of D383 (phase 65), because the stop cancels the token of the loop.
  - Check before the code: whether the package validation with a baseline accepts a new interface member with a default implementation (the first check of the release phase).
  - Tests, each one failed first:
    - `InboxStoreTestsBase` and `OutboxStoreTestsBase`: a release makes the message due at `nowUtc` with the same try count, and a release after a second claim changes nothing.
    - `InboxProcessorUnitTests` and `OutboxDispatcherUnitTests`: a stop with a full work queue releases each queued message, and no started message.
    - The unit tests of each wrapper check the forward.
