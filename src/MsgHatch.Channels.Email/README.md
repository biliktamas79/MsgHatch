# MsgHatch.Channels.Email

The email channel of [MsgHatch](https://github.com/biliktamas79/MsgHatch). The package has the email composer, which renders an email from a template of `MsgHatch.Templates` and a payload, the email transport, and the `IEmailClient` contract. A client package sends the email: `MsgHatch.Channels.Email.AmazonSes`, `MsgHatch.Channels.Email.Resend`, `MsgHatch.Channels.Email.Smtp`, or a client of the host.

## Install

```shell
dotnet add package MsgHatch.Channels.Email
```

A host that sends the emails also adds a client package, for example `MsgHatch.Channels.Email.AmazonSes`.

The composer renders an email in the culture of its language, so the host needs the ICU culture data of .NET. Set `InvariantGlobalization` to false in the project of the host, as the README of `MsgHatch` describes.

## Quick start

A publisher host selects an email client. A client package has its own setup method, for example `UseAmazonSes`. A client of the host implements `IEmailClient`:

[//]: # (snippet: setup)
```csharp
services.AddMsgHatch()
    .UseEmailClient<SmtpEmailClient>();
```

`UseEmailClient` also selects the email transport, with a logging wrapper for the client and the transport. The container disposes the client of the host one time at the stop of the host, with logging on and with logging off: the wrapper forwards `Dispose` and `DisposeAsync` to the client. A client with only `IAsyncDisposable` throws `InvalidOperationException` at a sync dispose of the provider. The retries, the down state, and the test delivery of the channel `Email` come from the options of `MsgHatch`.

## Register a message type on the email channel

In the payload builder of a message type, `AsEmail(name)` registers the email of one payload type. The content type is `Email:{name}`, and the name selects the template. The default engine is the placeholder engine of `MsgHatch.Templates`, so the payload type has the attribute `[PlaceholderPayload]`, and the generator of the package writes its placeholder writer. `AsEmail(name, engine)` selects another engine, for example `LiquidTemplates.Engine` of `MsgHatch.Templates.Liquid`.

The settings of a route on the email channel are `EmailChannelSettings`: the language of the email, the format `Html` or `PlainText`, and the address lists `To`, `Cc`, `Bcc`, and `ReplyTo`. An email goes to the address of the route, and then to each address of `To`. A route with no address and no `To` address fails. `ReplyTo` of the settings wins over `ReplyTo` of the sender options:

[//]: # (snippet: settings)
```csharp
var settings = new EmailChannelSettings(
    Language: "hu",
    To: [new EmailAddress("odon@example.com", "Ödön Űr"), new EmailAddress("orders@example.com")],
    Bcc: [new EmailAddress("archive@example.com")],
    ReplyTo: [new EmailAddress("support@example.com", "Support")]);
```

Each address is an `EmailAddress`: the address, and a display name or null. `EmailAddress.Create(text)` reads the text of an address from outside, for example from the directory of the host, and gives `ValidationFailed` with the broken rule. The constructor throws an `ArgumentException` for an address and a name that break a rule. Two values are equal when their addresses and names are equal with case. The text of a value, which `ToString` gives, is the address only, or `Name <address>`, with the name in double quotes when it has one of the characters `,;<>()[]:`. The JSON of a value is its text, so the stored JSON of the outbox and of the subscriptions, and the HTTP JSON of the settings, keep their strings. The converter `EmailAddressJsonConverter` is public, so that a source-generated JSON context of the host can hold an email address.

An address that `MailAddress` can read is valid, but a display name must not have `@`, `"`, or `\`, and a display name with a comma or a semicolon needs double quotes. Put a display name with a comma or a semicolon in double quotes, because a provider reads a comma with no quotes as the end of an address. Give each address as its own item of the list:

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

## Attachments

An email registration can attach files with the parameter `attachments` of `AsEmail`:

- `WithAttachments` selects the files of a payload as `EmailAttachmentSource` values: a file name, a content type, and the bytes. The payload loader loads them with the payload of each route. One source object that the payloads of several routes share gets one save.
- `WithRenderedAttachment` declares an optional `PlainText` part of the template, for example a calendar invite. The composer renders it in the language and the scope of the html body, and attaches the UTF-8 bytes. A missing template of the part gives no attachment. The template queries and the admin UI show the part.
- `WithStaticAttachments` declares the optional `PlainText` part `attachments`, a list of static files of the template folders, for example terms of use. The template queries and the admin UI show the part.

[//]: # (snippet: attachments)
```csharp
message.WithPayload<OrderEmail, OrderLoader>(static p => p.AsEmail(
    "OrderEmail",
    configure: static c => c.WithRetry(static r => r.Expiry = TimeSpan.FromDays(2)),
    attachments: static a => a
        .WithAttachments(static order => [InvoiceOf(order)])
        .WithRenderedAttachment("invite", "invite.ics", "text/calendar")
        .WithStaticAttachments()));
```

`InvoiceOf` is code of the host that gives the bytes of the invoice of an order. A registration with attachments needs two things at the start of the host:

- An attachment store, for example `UseFileAttachmentStore` of `MsgHatch.Data.FileSystem`. The composer saves each file in the store before the outbox stores the email, and the outbox keeps only the key of each file.
- An `Expiry` of the retry options of the registration, because `PurgeAsync` of the delivery commands deletes the files by age.

The list part has one name of a static file on each line. The composer renders it for each route, so a condition of the Liquid engine can select the files of each email. For example, the file `OrderShipped.en.attachments.txt` of the message type `OrderShipped` in the template folder can hold:

```text
terms.pdf
{% if Total > 1000 %}insurance.pdf{% endif %}
```

The composer renders the list in the language and the scope of the html body. It finds each file in the folder `Attachments` of the template stores, for example `Attachments/en.terms.pdf` or `acme/Attachments/en.terms.pdf` for the company `acme`, with the same fallback as a template part: the store of the tenant, the shared store, the company folder, and the default language. So each file falls back on its own. The spaces at the ends of a line go away, an empty line is skipped, and a second line with the same name adds nothing. The email shows the name of the file, and the content type comes from its extension: `pdf`, `txt`, `csv`, `ics`, `html`, `png`, `jpg`, `jpeg`, `gif`, `zip`, `docx`, and `xlsx` have their common types, and each other extension gives `application/octet-stream`. The static files count against the limits of `EmailAttachmentOptions`. A rendered attachment cannot use the part `attachments`.

The composer saves each static file as a version of the attachment store, one time for each compose call. A file with the content of its newest version gets that version, so the store copies a static file one time for each change. A waiting email keeps the bytes of its compose, also when an operator changes the file in the template folder.

A line with a name that breaks the rule of the static files, or with a name that no template store has, fails the route with `TemplateInvalid`. The error names the line and the language, and never the name, because a list of the Liquid engine can render a payload value into a name. The rule of a name is in the README of `MsgHatch.Templates`.

A route whose files break a rule fails alone with `ValidationFailed`: more files or more bytes than `EmailAttachmentOptions` allow, a file name with no character, more than 255 characters, a control character, `/`, or `\`, or a content type that is not `type/subtype`. The error names the position of the file, and never its name, because a file name can hold personal data.

## Health check

`WithEmailHealthCheck` adds the health check of the email channel with `WithChannelHealthCheck` of `MsgHatch`: the registration `msghatch-channel-Email` with the options of the section `ChannelCheck:Email` under the root. Call it after the setup method of the email client, for example `UseAmazonSes`, so the options of the check are next to the setup of the channel, for example `WithEmailHealthCheck(options => options.DownStatus = HealthStatus.Unhealthy)`. The check gives the stored state of the channel, and checks the provider of an idle channel in the background. The section "Health checks" of the README of `MsgHatch` has the results and the options.

## Performance

The benchmarks of the repository give these figures for version 0.28.2. They ran with BenchmarkDotNet 0.15.8 on .NET 10.0.16 in Release, on an AMD Ryzen AI 7 350 with 8 cores and Windows 11. The registration uses `AsEmail` with the placeholder engine. The template has a subject with two placeholders, an html body with three placeholders, and no text body. The template store and the payload loader give results that they made before the measurement, so the figure shows only the cost of MsgHatch.

| Operation | Mean time | Per second | Allocated |
|---|---|---|---|
| The composer of `AsEmail` makes the email of one route, with hits of the parsed template cache | 7.1 µs | 140,000 | 1,872 B |

The column "Per second" is 1 divided by the mean time, rounded to two significant digits. It is the number of operations that one thread completes in one second. The figure includes no read of a real template store, no write of the outbox, and no send of the email client. A host with these steps gets fewer operations in one second.

The composer prepares the subject, the html body, and the text body one time for the routes with the same language and template scope, and renders them for each route. The figure does not include the send of the email client, for example `MsgHatch.Channels.Email.AmazonSes` or `MsgHatch.Channels.Email.Resend`. `MsgHatch.Templates` has the figures of the placeholder engine.

## Options

The sender and the Reply-To of the emails of one registration are `EmailSenderOptions`, named options with the content type of the registration as the name, for example `Email:OrderEmail`. They bind the section `EmailSender` under the root of `AddMsgHatch` for each email registration, and then the section `EmailSender:{name}` for the registration of that name, by default `MsgHatch:EmailSender` and `MsgHatch:EmailSender:{name}`. With no `From`, the email client sends from its own sender:

[//]: # (options: EmailSenderOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `From` | `string?` | the sender of the email client | The text of an `EmailAddress`: the address only, or `Name <address>`, with the rules of `EmailAddress.Create`. |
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

The limits of the attachments of one email are `EmailAttachmentOptions` in the section `EmailAttachments` under the root of `AddMsgHatch`, by default `MsgHatch:EmailAttachments`. Each email registration with attachments shares them. Amazon SES and Resend allow 40 MB for each email after the Base64 encoding, and many mail servers accept less:

[//]: # (options: EmailAttachmentOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `MaxCount` | `int` | `10` | 1 to 100. The most attachments of one email. |
| `MaxTotalBytes` | `int` | `10485760` | 1 or more. The most bytes of all attachments of one email, 10 MiB by default. |

[//]: # (snippet: attachment-options)
```json
{
  "MsgHatch": {
    "EmailAttachments": {
      "MaxCount": 5,
      "MaxTotalBytes": 5242880
    }
  }
}
```

## Links

- [MsgHatch on GitHub](https://github.com/biliktamas79/MsgHatch)
- [Design](https://github.com/biliktamas79/MsgHatch/blob/main/docs/design.md)
- [MsgHatch.Channels.Email.AmazonSes](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Channels.Email.AmazonSes)
- [MsgHatch.Channels.Email.Resend](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Channels.Email.Resend)
- [MsgHatch.Channels.Email.Smtp](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Channels.Email.Smtp)
- [MsgHatch.Templates](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Templates)
