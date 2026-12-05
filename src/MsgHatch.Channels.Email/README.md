# MsgHatch.Channels.Email

The email channel of [MsgHatch](https://github.com/biliktamas79/MsgHatch). The package has the email composer, which renders an email from a template of `MsgHatch.Templates` and a payload, the email transport, and the `IEmailClient` contract. A client package sends the email: `MsgHatch.Channels.Email.AmazonSes`, `MsgHatch.Channels.Email.Resend`, `MsgHatch.Channels.Email.Smtp`, or a client of the host.

## Install

```shell
dotnet add package MsgHatch.Channels.Email
```

A host that sends the emails also adds a client package, for example `MsgHatch.Channels.Email.AmazonSes`.

The composer renders an email in the culture of its language, so the host needs the ICU culture data of .NET. Set `InvariantGlobalization` to false in the project of the host, as the README of `MsgHatch.Domain` describes (G-15).

## Setup

A publisher host selects an email client. A client package has its own setup method, for example `UseAmazonSes`. A client of the host implements `IEmailClient`:

[//]: # (snippet: setup)
```csharp
services.AddMsgHatch()
    .UseEmailClient<SmtpEmailClient>();
```

`UseEmailClient` also selects the email transport, with a logging wrapper for the client and the transport. The retries, the down state, and the test delivery of the channel `Email` come from the options of `MsgHatch.Domain`.

## Register a message type on the email channel

In the payload builder of a message type, `AsEmail(name)` registers the email of one payload type. The content type is `Email:{name}`, and the name selects the template. The default engine is the placeholder engine of `MsgHatch.Templates`, so the payload type has the attribute `[PlaceholderPayload]`, and the generator of the package writes its placeholder writer. `AsEmail(name, engine)` selects another engine, for example `LiquidTemplates.Engine` of `MsgHatch.Templates.Liquid`.

The settings of a route on the email channel are `EmailChannelSettings`: the language of the email, the format `Html` or `PlainText`, and the address lists `To`, `Cc`, `Bcc`, and `ReplyTo` (D351). An email goes to the address of the route, and then to each address of `To`. A route with no address and no `To` address fails. `ReplyTo` of the settings wins over `ReplyTo` of the sender options:

[//]: # (snippet: settings)
```csharp
var settings = new EmailChannelSettings(
    Language: "hu",
    To: [new EmailAddress("odon@example.com", "Ödön Űr"), new EmailAddress("orders@example.com")],
    Bcc: [new EmailAddress("archive@example.com")],
    ReplyTo: [new EmailAddress("support@example.com", "Support")]);
```

Each address is an `EmailAddress` (D389): the address, and a display name or null. `EmailAddress.Create(text)` reads the text of an address from outside, for example from the directory of the host, and gives `ValidationFailed` with the broken rule. The constructor throws an `ArgumentException` for an address and a name that break a rule. Two values are equal when their addresses and names are equal with case. The text of a value, which `ToString` gives, is the address only, or `Name <address>`, with the name in double quotes when it has one of the characters `,;<>()[]:`. The JSON of a value is its text, so the stored JSON of the outbox and of the subscriptions, and the HTTP JSON of the settings, keep their strings. The converter `EmailAddressJsonConverter` is public, so that a source-generated JSON context of the host can hold an email address.

The text of an address has the rules of D355 and D389. Put a display name with a comma or a semicolon in double quotes, because a provider reads a comma with no quotes as the end of an address. Give each address as its own item of the list:

| Text | Valid | Why |
|---|---|---|
| `john@acme.example` | yes | The address only. |
| `John Smith <john@acme.example>` | yes | A display name with no comma. |
| `Ödön Űr <odon@example.com>` | yes | A display name with accents. A client encodes it when its provider needs that. |
| `"Smith, John" <john@acme.example>` | yes | A display name with a comma, in double quotes. In JSON, the quotes need a backslash: `"\"Smith, John\" <john@acme.example>"`. |
| `Smith, John <john@acme.example>` | no | A comma with no quotes. A provider can read it as the two addresses `Smith` and `John <john@acme.example>`. |
| `a@acme.example, b@acme.example` | no | Two addresses in one text. Give them as two items. |
| `john@acme <john@acme.example>` | no | A display name with `@`. |
| `"Ann \"Ops\"" <ann@example.com>` | no | A display name with a double quote. `MailAddress` keeps the backslash of an escaped quote in the name. |
| `Ann\Ops <ann@example.com>` | no | A display name with a backslash. |

`EmailAddress` refuses a text that `MailAddress` cannot read, a display name with `@`, because `MailAddress` reads the text `a@x, b@y` as one address with the name `a@x,`, a display name with a comma or a semicolon and no quotes, and a display name with `"` or `\`. `Create` removes the spaces at the start and the end of a display name. The settings validator refuses a null item of a list, because the JSON converter gets no call for it. No address is two times in `To`, `Cc`, and `Bcc`, with no regard to case, and these lists have at most 50 addresses together. The composer reads the address of a route and the addresses of the sender options with `EmailAddress.Create`, so a bad address from the directory fails only the email of its route. The stored email keeps the text of each address, and a client changes it when its provider needs another form.

The `ValidationFailed` error of a bad address names its list, its position, and the rule that it breaks, for example `Each address of To, Cc, and Bcc must be unique, with no regard to case. Address 2 of Cc is the same as address 1 of To.` The error of the composer also names the source of the addresses: the address of the route with its target, for example `user u1`, or the email settings of the route. No error names an address, because the logging wrappers log the message of an error, and an address must not reach a log.

The example app of the repository shows a complete registration: [`ExampleSetup.cs`](https://github.com/biliktamas79/MsgHatch/blob/main/examples/ExampleApp/ExampleSetup.cs).

## Sender options

The sender and the Reply-To of the emails of one registration are `EmailSenderOptions`, named options with the content type of the registration as the name, for example `Email:OrderEmail` (D354). They bind the section `EmailSender` under the root of `AddMsgHatch` for each email registration, and then the section `EmailSender:{name}` for the registration of that name, by default `MsgHatch:EmailSender` and `MsgHatch:EmailSender:{name}`. With no `From`, the email client sends from its own sender:

[//]: # (options: EmailSenderOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `From` | `string?` | the sender of the email client | The text of an `EmailAddress`: the address only, or `Name <address>`, with the rules of D355 and D389. |
| `ReplyTo` | `string?` | none | One address in the form of `From`. It is one address, because the configuration binder joins the lists of two sections. |

[//]: # (snippet: sender-options)
```json
{
  "MsgHatch": {
    "EmailSender": {
      "From": "Example Shop <noreply@example.com>",
      "OrderEmail": {
        "From": "Orders <orders@example.com>",
        "ReplyTo": "Support <support@example.com>"
      }
    }
  }
}
```

The optional action `sender` of `AsEmail` wins over both sections:

[//]: # (snippet: sender)
```csharp
message.WithPayload<OrderEmail, OrderLoader>(static p => p
    .AsEmail("OrderEmail", sender: static o => o.From = "Order Desk <desk@example.com>"));
```

The settings of a subscription have no `From`, so a person with the right to write subscriptions cannot send as another address of the domain.

## Health check

`WithEmailHealthCheck` adds the health check of the email channel with `WithChannelHealthCheck` of `MsgHatch.Domain` (D432): the registration `msghatch-channel-Email` with the options of the section `ChannelCheck:Email` under the root. Call it after the setup method of the email client, for example `UseAmazonSes`, so the options of the check are next to the setup of the channel, for example `WithEmailHealthCheck(options => options.DownStatus = HealthStatus.Unhealthy)`. The check gives the stored state of the channel, and checks the provider of an idle channel in the background (D437). The section "Health checks" of the README of `MsgHatch.Domain` has the results and the options.

## Performance

The benchmarks of the repository give these figures for version 0.16.1. They ran with BenchmarkDotNet 0.15.8 on .NET 10.0.15 in Release, on an AMD Ryzen AI 7 350 with 8 cores and Windows 11. The registration uses `AsEmail` with the placeholder engine. The template has a subject with two placeholders, an html body with three placeholders, and no text body. The template store and the payload loader give results that they made before the measurement, so the figure shows only the cost of MsgHatch.

| Operation | Mean time | Per second | Allocated |
|---|---|---|---|
| The composer of `AsEmail` makes the email of one route, with hits of the parsed template cache | 7.3 µs | 140,000 | 2,336 B |

The column "Per second" is 1 divided by the mean time, rounded to two significant digits. It is the number of operations that one thread completes in one second. The figure includes no read of a real template store, no write of the outbox, and no send of the email client. A host with these steps gets fewer operations in one second.

The composer prepares the subject, the html body, and the text body one time for the routes with the same language and template scope, and renders them for each route. The figure does not include the send of the email client, for example `MsgHatch.Channels.Email.AmazonSes` or `MsgHatch.Channels.Email.Resend`. `MsgHatch.Templates` has the figures of the placeholder engine.

## Version history

### 0.22.0 (2026-12-05)

- `WithEmailHealthCheck` adds the health check of the email channel, with the options of its channel check (D432).

### 0.19.0 (2026-12-04)

- The type parameter `TClient` of `UseEmailClient<TClient>` has the attribute `DynamicallyAccessedMembers(PublicConstructors)`, so a trimmed host keeps the public constructors of the client (D399). The package sets `IsAotCompatible`, so the trim and AOT analyzers check its code in each build. The API does not change. A host that runs the trim analyzer and gives its own type parameter to `UseEmailClient` gets IL2091, and adds the same attribute to its type parameter.

### 0.16.1 (2026-12-03)

- The README says that the composer needs the ICU culture data of .NET, so a host does not set `InvariantGlobalization` (G-15).
- The composer writes the rendered subject on one line: each line break becomes a space, and the subject loses the white space at its start and its end (G-1). Before, the final line break that an editor adds to a subject file, or a line break of a payload value, went into the subject.

### 0.16.0 (2026-12-02)

- Breaking: `EmailComposer`, `EmailTransport`, `EmailChannelSettingsValidator`, and `EmailSenderOptionsValidator` are internal, because only the setup methods build them (D380). `AsEmail` and `UseEmailClient` register them, as before.
- Breaking: the addresses of `EmailMessage` (`From`, `To`, `Cc`, `Bcc`, and `ReplyTo`) and of `EmailChannelSettings` (`To`, `Cc`, `Bcc`, and `ReplyTo`) are `EmailAddress` values in place of strings (D389). `EmailAddress.Create(text)` reads a text with the rules of D355, and also refuses a display name with `"` or `\`. The JSON of an address is its text, so the stored JSON and the envelope version 1 do not change. `EmailChannelSettings` implements `IAddressListSettings` explicitly with the text of each address.
- The settings validator refuses a null item of a list. The form of each address is checked when the `EmailAddress` is made.
- A `RedirectTo` of the test delivery that is not an email address gives `ValidationFailed` for the send of an email (D389).
- `EmailMessage` and `EmailChannelSettings` compare the items of their lists and dictionaries in `Equals` and `GetHashCode`, so two values with equal items are equal (D388). Before, they compared the lists by reference. `EmailChannelSettings` compared the items before, with hand-written code. The generator `Equatable.Generator` writes the code at compile time, so the package has no new dependency.
- The texts of the errors, the exceptions, and the options and setup failures state the rule that a value breaks, or the cause of the failure (D397). They give the data to find and fix the fault, for example the limit and the actual length, or the id of the message. The error codes do not change.

### 0.13.0 (2026-12-02)

- Breaking: `EmailMessage.To` is the list of the recipient addresses, `IReadOnlyList<string>`, not one string (D353). A host that builds an `EmailMessage` gives `[address]`. The envelope keeps the content version 1 with no upgrade, so an email that an earlier version stored in the outbox does not read: send or delete the pending emails before the update.
- `EmailMessage.ReplyTo`, a nullable list of the addresses of a reply, at the end of the record. Each address of an email is the address only, or `Name <address>` (D355).
- The redirect of a test message sends to the one redirect address with no copies, and keeps the Reply-To addresses.
- Breaking: `EmailChannelSettings` has the nullable lists `To`, `Cc`, `Bcc`, and `ReplyTo` at the end, and implements `IAddressListSettings` (D351). The settings keep the version 1. Two settings are equal when their lists are equal in the same order. The composer sends to the address of the route and then to `To`, with `Cc`, `Bcc`, and `ReplyTo`.
- `EmailSenderOptions` with `From` and `ReplyTo` for each email registration, with the sections `EmailSender` and `EmailSender:{name}` (D354). Breaking: both `AsEmail` overloads have the new optional parameter `sender`, and the constructor of `EmailComposer` has the new optional parameter `sender`. A caller compiled against 0.12.0 must compile again, and its source does not change.
- The settings validator and the composer check each address with the rules of D355: a display name has no `@`, and a display name with a comma or a semicolon is in double quotes. A bad address from the directory fails only its route.
- The error of a bad address names its list, its position, and its rule, and the composer adds the source of the addresses and the target of the route. No error names an address.

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.6.0 (2026-11-25)

- Breaking: the package id is `MsgHatch.Channels.Email`, not `MsgHatch.Email`. Each namespace starts with `MsgHatch.Channels.Email`, not `MsgHatch.Email`. The class names and the setup methods do not change, so a host changes only its package reference and its `using` directives.

### 0.1.0 (2026-11-22)

- The first version: the email channel, the email composer on the template library, the email transport, and `IEmailClient` with `UseEmailClient`.
