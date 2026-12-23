# Example app

`ExampleApp` runs the subscription example of section 1.1 of `docs/design.md` as a web app. It needs no broker server, no SMTP server, no cloud account, and no network. It writes each email to the log, sends the broker messages to a local Wolverine queue, and keeps all data in one SQLite file. It maps the HTTP APIs of the subscriptions, the delivery, the registry, and the templates.

`examples/AdminUiExample` is the admin UI of this app. It calls the subscription, template, registry, and delivery APIs of `ExampleApp` through the HTTP clients.

Run each command from the root folder of the repository. The commands work in PowerShell and in bash.

## Requirements

- The .NET 10 SDK.
- Nothing else. The app makes its own data at its first start.

## Setup

Do these steps one time.

1. Make a token for the user `"1"` with the roles that you need:

   ```bash
   dotnet user-jwts create --project examples/ExampleApp --name 1 --role TemplateAdmin
   ```

   The first run makes the signing key, and writes it into the user secrets of `ExampleApp`. Git does not see the user secrets. The tool also writes the issuer `dotnet-user-jwts` and the audience `http://localhost:5080` into `appsettings.Development.json`. The repository already holds these values, so the run changes no file of the repository.

2. Select the roles of the token from this table. One token can have more than one role, with one `--role` for each role.

   | Role | Endpoints |
   |---|---|
   | None | The subscription endpoints of the signed-in user under `/api/subscriptions/me`. Each signed-in user passes. |
   | `SubscriptionAdmin` | The administrator endpoints of the subscriptions under `/api/subscriptions`, with no `/me`, which accept each company id and user id, and the routing verification. |
   | `TemplateAdmin` | The template endpoints under `/api/templates` (D225). |
   | `RegistryAdmin` | The registry endpoints under `/api/registry` (D170). |
   | `TenantRegistryAdmin` | The tenant endpoints under `/api/tenants` (D394). |
   | `DeliveryAdmin` | The delivery overview and actions under `/api/delivery` (D165). |
   | `DeliveryContent` | The content of the delivered messages under `/api/delivery` (D165). |

   For example, a token for all endpoints:

   ```bash
   dotnet user-jwts create --project examples/ExampleApp --name 1 --role TemplateAdmin --role RegistryAdmin --role TenantRegistryAdmin --role DeliveryAdmin --role DeliveryContent --role SubscriptionAdmin
   ```

## Start the example app

```bash
dotnet run --project examples/ExampleApp
```

The app listens on `http://localhost:5080`.

- **The first start** writes the scenario "Acme and Globex" of `docs/subscription-domain.md`: the companies, the users, and the 12 subscriptions. The data goes into `msghatch-example.db` in `examples/ExampleApp`, and git ignores this file.
- **In the `Development` environment,** the start also writes an example history of the channel states (D288), so that the History dialog of the admin UI has data. Email gets four down states, one of them 40 days ago, before the 30-day window, and one of them a pause with the note "Example maintenance". SignalR gets one down state, and Broker gets no row. Each down state ends, so each channel is up after the start. The start writes the history only for a channel with no state row. So a new database file gets the history, and a channel with a state row keeps its history as it is.
- **The message type A** registers the channels Email and SignalR. The scenario registers only Email for A, so its example M10 is not true in this app. With SignalR on A, the admin UI can make a UI notification of A for a company, for example Acme.
- **To start again from the scenario,** stop the app. Then delete the files `msghatch-example.db*` in `examples/ExampleApp`.
- **The email templates** are in the folder `Templates` of the build output (D221). A write through the template endpoints changes only the build output, never the files of the repository. A build does not replace a changed template, because it copies only the newer files. To get back the templates of the repository, stop the app. Then delete the folder `examples/ExampleApp/bin/Debug/net10.0/Templates`. The next build or run copies the templates again.
- **The password reset email F** uses the Liquid engine. Its html body captures its text, and renders the layout partial `Partials.en.layout.html` or `Partials.hu.layout.html` with it (D363, D364). A change of a layout partial changes each html body that renders it.

To call an endpoint, put a new token into the header. This example lists the subscriptions of the signed-in user:

```bash
curl -H "Authorization: Bearer $(dotnet user-jwts create --project examples/ExampleApp --name 1 --output token)" http://localhost:5080/api/subscriptions/me
```

`--output token` writes only the token, so the token does not show on the screen.

The `/me` routes take the tenant from the claim `tenant` of the token, for example `--claim tenant=north` (D476). A token with no such claim reads the subscriptions of no tenant.

A test message has the flag `Test` of its caller (D82), and stays in the inbox and the outbox until a delete. This request deletes the test messages of all tenants, and gives the counts, for example `{"inboxMessages":2,"outboxMessages":5,"attachmentDays":0,"staticVersions":0}` (D291). It deletes no attachment file, so the last two counts are 0. It needs the role `DeliveryAdmin`, and a `tenantId` gives 400:

```bash
curl -X DELETE -H "Authorization: Bearer $(dotnet user-jwts create --project examples/ExampleApp --name 1 --role DeliveryAdmin --output token)" http://localhost:5080/api/delivery/test-data
```

Each delivery route writes its errors as problem details with the member `errorType` (D233), for example 503 for `Unavailable`.

The health endpoints need no token (D430):

- `/health` runs each check.
- `/health/live` runs only the check of the dispatch loops, which has the tag `live`. Use it for a liveness probe.
- `/health/ready` runs the checks with the tag `ready`: the inbox store, the outbox store, the outbox backlog, and the channels Email, SignalR, and Broker. Use it for a readiness probe.

Each endpoint gives the text `Healthy`, `Degraded`, or `Unhealthy`. The status is 200 for `Healthy` and `Degraded`, and 503 for `Unhealthy`:

```bash
curl http://localhost:5080/health/ready
```

## Start the admin UI

1. Make a token with the roles `TemplateAdmin`, `RegistryAdmin`, `TenantRegistryAdmin`, `DeliveryAdmin`, `DeliveryContent`, and `SubscriptionAdmin`. This command also stores the token in the user secrets of `AdminUiExample`:

   ```bash
   dotnet user-secrets set "AdminUiExample:ApiToken" $(dotnet user-jwts create --project examples/ExampleApp --name 1 --role TemplateAdmin --role RegistryAdmin --role TenantRegistryAdmin --role DeliveryAdmin --role DeliveryContent --role SubscriptionAdmin --output token) --project examples/AdminUiExample
   ```

   The role `TemplateAdmin` gives access to the template endpoints. The role `RegistryAdmin` gives access to the registry endpoints, which the pages Channels and Message types read (D170). The role `DeliveryAdmin` gives access to the delivery endpoints, which the pages Traffic, Outbox, and Inbox and the pending counts of the channel pages read. The role `DeliveryContent` gives access to the content of a message, which a message page reads after a click on "Show content" (D165, D296). The role `SubscriptionAdmin` gives access to the administrator endpoints of the subscriptions, which the subscription pages read. Never write a token into a file of the repository.

2. Start `ExampleApp` in a terminal, and keep it open:

   ```bash
   dotnet run --project examples/ExampleApp
   ```

3. Start `AdminUiExample` in a second terminal:

   ```bash
   dotnet run --project examples/AdminUiExample
   ```

4. Open `http://localhost:5090`. The admin UI has no sign-in, and listens only on `localhost`. It sends the same token for each user.

In PowerShell 7, one command does steps 2 and 3 in one terminal:

```bash
pwsh ./start-admin-ui.ps1
```

The script checks that the token of `AdminUiExample` has the four roles of step 1, and shows a warning for each role that is missing. It starts `ExampleApp` and then `AdminUiExample`, and waits until each app answers on its port. An app that already runs stays as it is. The output of each app goes to `artifacts/admin-ui`. Ctrl+C stops the apps that the script started.

In Visual Studio, the launch profile "ExampleApp and AdminUiExample" of `MsgHatch.slnLaunch` does steps 2 and 3 with the debugger. Select it in the list of the start button. The list shows it only with the preview feature "Enable Multi-Project Launch Profiles" in Tools > Options. Visual Studio starts both apps at the same time, so the pages show the text of unavailable until `ExampleApp` answers.

The emails of the message types A to E use the placeholder engine, so their html parts open in the plain editor with the HTML highlight. The password reset email of F uses the Liquid engine, so its parts open in the Liquid editor with its check.

Each row of the template list has the buttons View and Edit. The view page shows the stored text read-only. The edit page shows the editor. Both pages show a preview of the text next to it, or under it on a narrow screen. The preview renders the text with the sample payload that `ExampleSetup` gives each email with `WithTemplateSample` (D254). For example, the preview of the password reset email shows the link `https://example.com/reset`. The edit page renders the preview again 500 ms after the last change of the text. An html part shows its preview in a frame that runs no script.

The page Template files lists the static attachment files of the folders `Attachments` of the template store (D617). The example has no such file at its start. The button "+ Upload file" saves a file of at most 10 MiB into the folder `Templates/Attachments` of the build output, and each row has the buttons Download and Delete. An email of the example names no static file, so an uploaded file goes into no email.

The menu has the order Channels, Message types, Tenants, Subscriptions, Templates, Template files, Verification, Traffic, Live traffic, Simulator, Outbox, and Inbox. The section "Live traffic" below describes the pages Live traffic and Simulator. The page Channels shows the channels of `ExampleApp`, each with its state: the badge Up or Down, the reason of a down state, and the start of the state with the time since then and the duration of the previous state. The column "Up time" shows the part of the last day, the last week, and the last 30 days in which the channel was up. The button Check runs the health check of the channel, and shows the result above the list. The transports of the example give no error, so a check only ends a down state for errors, and never a pause. The button History opens a timeline of the last 30 days, red where the channel was down, with the list of its state changes. The view page of a channel shows the same state, and the message types that register it. The page Message types shows each message type with its channels and its number of subscriptions of each owner level, and each number links to the subscription list with these filters. In the `Development` environment, the History dialog shows the example history of the first start. The channel pages also show the pending messages, the pending test messages, and the oldest due time of each channel. The button Pause asks for a note of at most 500 characters, and pauses the channel. The button Resume of a down channel ends the down state (D297).

The button Edit of a channel row, of the view page of a channel, and of a message type row opens the edit page of the stored settings (D287). It edits the display name, the description, and the enabled flag, and on a message type also a check box "Send on {channel}" for each of its channels. An empty text field gives the value of the code. A change applies to the next events of `ExampleApp`, and the outbox still sends the messages that it holds. The button Reset deletes the stored settings, so the values of the code apply again. The edit pages need the role `RegistryAdmin`, as the other registry pages.

The page Traffic shows the counts of the inbox and of the outbox, and each count links to its list with the filters of its row. The button "Delete test data" deletes the test messages of all tenants, and the button Purge deletes the finished messages before a time (D298). The pages Outbox and Inbox show the messages with filters, one page of 50 messages at a time, with the buttons Newer and Older. "Retry filtered" and "Cancel filtered" act on the messages of the filters, and are disabled with no filter (D295). The button View opens the page of one message, with its tries, its trace, Retry, and Cancel. The content of a message shows only after a click on "Show content" (D296).

The admin UI reads the token one time, at its start. After a change of the token, restart `AdminUiExample`.

## Live traffic

The page Live traffic of the admin UI package `MsgHatch.AdminUI.Blazor` shows the messages of one tenant, or of one company of a tenant, while they flow (D343 to D349). `ExampleApp` counts its traffic with `UseTrafficMonitoring`, runs the traffic monitor in `MsgHatchWorker`, and maps the traffic hub of `MsgHatch.AspNetCore` at `/hubs/traffic` with the rules of `TrafficAccess`. `AdminUiExample` watches the hub with the client of `MsgHatch.Api.Client`. The [architecture overview](../../docs/architecture.md) draws the flow.

1. Start `ExampleApp` with the traffic simulator:

   ```bash
   dotnet run --project examples/ExampleApp --launch-profile Traffic
   ```

   The launch profile `Traffic` turns on the simulator, and sets the log level `Warning` for `ExampleApp.Channels`, so the console does not show each email. At its first start, the simulator writes the scenario "Acme and Globex" into the tenants `north` and `south`. A company id is unique only inside its tenant, so Acme of `north` and Acme of `south` are two companies. The email client of the app is `LogEmailClient`, so no real email goes out.

2. Start `AdminUiExample` in a second terminal, as step 3 of "Start the admin UI" shows.

   In Visual Studio, the launch profile "ExampleApp with traffic and AdminUiExample" of `MsgHatch.slnLaunch` does steps 1 and 2 with the debugger. It starts `ExampleApp` with its launch profile `Traffic`. The profile "ExampleApp and AdminUiExample" starts `ExampleApp` with no simulator, so the page Live traffic then shows zero.

3. Open `http://localhost:5090/msghatch/live-traffic`. The page Simulator at `http://localhost:5090/simulator` sets the rate of the simulator.

These settings of `ExampleApp` change the traffic:

| Setting | Default | Meaning |
|---|---|---|
| `TrafficSimulator:Enabled` | `false` | True sends simulated events. The profile `Traffic` sets it. |
| `TrafficSimulator:EventsPerSecond` | `2` | The simulated events of each second at the start, 0.1 to 100. The select "Simulated events" of the page Simulator changes the rate while the app runs. |
| `TrafficSimulator:Weights:{type}` | A=5, B=1, C=2, D=2, E=1, F=1 | The weight of each message type in the mix. A weight of 0 leaves the type out. |
| `TrafficSimulator:Tenants` | `north`, `south` | The tenants of the simulated events. |
| `TrafficSimulator:TestShare` | `10` | The percent of the events with the flag `Test`, 0 to 100. |
| `MsgHatch:Traffic:HistorySeconds` | `600` | The closed seconds that the traffic monitor keeps for each tenant, 60 to 3600. A page that opens or reconnects gets them at once. 600 seconds fill 60 bars of 10 seconds. |

A value on the command line changes a setting for one run, for example:

```bash
dotnet run --project examples/ExampleApp --launch-profile Traffic -- --TrafficSimulator:EventsPerSecond=20 --TrafficSimulator:Weights:A=0
```

The page has these parts:

- **Tenant and Company.** The selects show the scopes that the token may watch, from the tenants and the companies that the traffic monitor saw. "All companies" shows the received events and each try of the tenant. A company shows only the tries of the messages to the company and to its users. A message to the whole tenant, and a message to a user with no company, show only with "All companies".
- **Interval.** The server sends each closed second, and the page groups the seconds into bars of 1 to 10 seconds, aligned to the clock. The interval belongs to the page only, so it needs no call to the server, and a change groups the kept seconds again at once, with no gap and no lost count.
- **Simulated events.** The page Simulator has this select, and only a token with the role `DeliveryAdmin` sees it, and only while the simulator runs. It sets the simulated events of each second for all tenants, from 0.5 to 100, and the next tick of the simulator uses the new rate. The rate stays until the next change or a restart of `ExampleApp`. Another open page shows the new rate after a reload.
- **Test traffic.** The switch shows or hides the rows of the test messages, with no call to the server. A test message has the default test delivery `Suppress`, so its tries have the outcome `Suppressed`.
- **The chart.** One stacked bar for each of the last 60 intervals, on a time axis with the newest bar on the right. The width of a bar is the interval, or the seconds so far of the newest bar, and its height is the tries per second, so its area is the tries of the bar. The y-axis shows the tries per second at round steps. The time axis shows the time at round steps of 5 seconds to 10 minutes, which include each whole minute. The blue part is the tries of the messages that are not test. While the switch "Test traffic" is on, the orange part on top is the tries of the test messages. The tooltip of a bar shows its time, its tries, and its tries per second, with the split into normal and test tries while the switch is on. The colors pass the checks for color blindness and contrast in the light and the dark mode.
- **Received and Outgoing.** The processed events per second of each message type, and the tries per second of each message type, channel, and outcome, in the newest full bar.
- **Errors.** While `ExampleApp` does not run, the page shows the text of `Unavailable`. The client connects again after 1, 2, and 5 seconds and then each 10 seconds, and the page gets the kept seconds of the new start. A scope outside the rights of the token shows the text of `Rejected`.

The roles of `ExampleApp` decide what a token may watch (D339):

| Role | Claims | Watches |
|---|---|---|
| `DeliveryAdmin` | none | Each tenant and each company. |
| `TenantAdmin` | `tenant` | All traffic of its tenant, or one company of it. |
| `CompanyAdmin` | `tenant`, `company` | Only its company. |

Only `DeliveryAdmin` sets the simulated events of each second, because the rate applies to all tenants.

The token of step 1 of "Start the admin UI" has the role `DeliveryAdmin`, so it watches each scope. To see the page as a company admin, store a token of a company admin as the traffic token, and restart `AdminUiExample`. The other pages keep the token of step 1:

```bash
dotnet user-secrets set "AdminUiExample:TrafficToken" $(dotnet user-jwts create --project examples/ExampleApp --name 1 --role CompanyAdmin --claim tenant=north --claim company=100 --output token) --project examples/AdminUiExample
```

A tenant admin has `--role TenantAdmin --claim tenant=north`. This command removes the traffic token, so the page uses the token of step 1 again:

```bash
dotnet user-secrets remove "AdminUiExample:TrafficToken" --project examples/AdminUiExample
```

## Run the tests

The tests make their own tokens and their own data in a temporary folder. They need no setup:

```bash
dotnet test tests/ExampleApp.Tests.Unit
```

```bash
dotnet test tests/AdminUiExample.Tests.Unit
```

## Problems

| Problem | Cause | Fix |
|---|---|---|
| Each page of the admin UI shows "You have no permission to do this action." | `ExampleApp` rejects the token of the admin UI with 401. The token is not a JWT (for example a placeholder text), or it expired, or another signing key signed it. | Store a new token with step 1 of "Start the admin UI". Then restart `AdminUiExample`. |
| An endpoint gives 403. | The token does not have the role of the endpoint. | Make a token with the role from the table in "Setup". |
| The pages Channels and Message types show "You have no permission to do this action.", and the other pages work. | `ExampleApp` rejects the calls of the registry pages with 403, because the token has no role `RegistryAdmin`. | Store a new token with step 1 of "Start the admin UI". Then restart `AdminUiExample`. |
| The page Tenants shows "You have no permission to do this action.", and the other pages work. | `ExampleApp` rejects the calls of the tenant pages with 403, because the token has no role `TenantRegistryAdmin`. | Store a new token with step 1 of "Start the admin UI". Then restart `AdminUiExample`. |
| The pages Traffic, Outbox, and Inbox show "You have no permission to do this action.", and the channel pages show it above the list. | `ExampleApp` rejects the delivery calls with 403, because the token has no role `DeliveryAdmin`. | Store a new token with step 1 of "Start the admin UI". Then restart `AdminUiExample`. |
| The subscription pages show "You have no permission to do this action.", and the other pages work. | `ExampleApp` rejects the calls of the subscription pages with 403, because the token has no role `SubscriptionAdmin`. | Store a new token with step 1 of "Start the admin UI". Then restart `AdminUiExample`. |
| A message page shows "You have no permission to do this action." after a click on "Show content", and the rest of the page works. | `ExampleApp` rejects the content call with 403, because the token has no role `DeliveryContent`. | Store a new token with step 1 of "Start the admin UI". Then restart `AdminUiExample`. |
| `AdminUiExample` stops at its start with an options error about `ApiToken`. | The user secrets of `AdminUiExample` have no token. | Do step 1 of "Start the admin UI". |
| `dotnet user-jwts` gives "Could not find file ... appsettings.Development.json". | The checkout is older than the commit that added this file. | Pull `main`. |
| `dotnet run` gives an error that the address is in use. | The app already runs in another terminal. | Use the app that runs, or stop it first. |
| The page Live traffic shows "The API is not available. Try again later.", or the page Simulator shows "ExampleApp does not answer". | `ExampleApp` does not run. | Start `ExampleApp`. The page Live traffic connects again by itself, and the page Simulator needs a reload. |
| The page Live traffic shows no tenant, or only zero. | The simulator is off, for example with the Visual Studio profile "ExampleApp and AdminUiExample". | Start `ExampleApp` with `--launch-profile Traffic`, or with the Visual Studio profile "ExampleApp with traffic and AdminUiExample", and reload the page. |
| The page Live traffic shows "You have no permission to do this action.". | The token may not watch the selected scope, so the hub gives `Rejected`. | Select a scope of the token, or store another traffic token. |
