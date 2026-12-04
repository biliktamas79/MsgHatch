# MsgHatch.Channels.Email.Smtp

The SMTP client of the [MsgHatch](https://github.com/biliktamas79/MsgHatch) email channel. The package implements `IEmailClient` of `MsgHatch.Channels.Email` with `SmtpClient` of MailKit. It gives each email to one SMTP server, for example Office 365, the SMTP interface of Amazon SES, or a relay of the host.

## Install

```shell
dotnet add package MsgHatch.Channels.Email.Smtp
```

## Setup

[//]: # (snippet: setup)
```csharp
services.AddMsgHatch()
    .UseSmtp();
```

`UseSmtp` selects the SMTP client and the email transport. It binds `SmtpOptions` from the section `Smtp` under the root of `AddMsgHatch`, by default `MsgHatch:Smtp`, and validates them at the start of the host. A value from code wins over the configuration:

[//]: # (snippet: setup-code)
```csharp
services.AddMsgHatch()
    .UseSmtp(o => o.SenderName = "Example Shop");
```

## Options

[//]: # (options: SmtpOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `Host` | `string` | none | Required. The name or the address of the SMTP server, for example `smtp.office365.com`. |
| `Port` | `int?` | 587 for `StartTls`, 465 for `Implicit`, and 25 for `None` | From 1 to 65535. |
| `Tls` | `SmtpTls` | `StartTls` | `StartTls`, `Implicit`, or `None`. |
| `UserName` | `string?` | none | The user name of the login. Required with `Password`. Not allowed with `Tls` `None`. |
| `Password` | `string?` | none | Required with `UserName`. Keep it in a secret store, not in `appsettings.json`. |
| `ServerCertificateThumbprint` | `string?` | none | The SHA-256 thumbprint of one certificate as 64 hexadecimal characters. |
| `SenderEmail` | `string` | none | Required. The sender address of each email with no address of its own. |
| `SenderName` | `string?` | none | At most 100 characters, with no control character. |
| `Timeout` | `TimeSpan` | 30 seconds | From 1 second to 5 minutes. The read timeout and the write timeout of each command. |

[//]: # (snippet: options)
```json
{
  "MsgHatch": {
    "Smtp": {
      "Host": "smtp.example.com",
      "Tls": "StartTls",
      "UserName": "shop@example.com",
      "SenderEmail": "noreply@example.com",
      "SenderName": "Example Shop"
    }
  }
}
```

The example has no `Password`, because the password comes from a secret store, for example the user secrets or an environment variable `MsgHatch__Smtp__Password`.

Keep `Timeout` much shorter than the lease of the dispatch, so that a send that does not get an answer ends before another publisher instance can claim the message again.

## TLS

`Tls` has three values, and no value falls back to plain text when the server offers no TLS:

- `StartTls`: the connection starts with no TLS, and the client starts TLS with STARTTLS before the login. A server with no STARTTLS fails the connection.
- `Implicit`: the connection starts with TLS.
- `None`: no TLS, for a local test server or a relay on the same machine. A login with `None` fails at startup, because the password then crosses the network as plain text.

.NET checks the certificate of the server against the trust store of the operating system. With `ServerCertificateThumbprint`, the client also accepts the one certificate with that SHA-256 thumbprint, for example the self-signed certificate of a relay.

## The email and the receipt

The client sends `From` of the email, or else the sender of the options, the addresses of `To`, `Cc`, and `ReplyTo` in their headers, and the subject. It sends each address of `Bcc` only in the envelope, and writes no Bcc header. An email with a text body and an HTML body is `multipart/alternative`. A display name with letters outside 7-bit ASCII is an encoded word of RFC 2047.

The header Message-ID is `<{outgoing message id}@{domain of the sender}>`, with the domain in Punycode. So each try of one message has the same Message-ID, and a receiver can find the duplicate of a send whose reply did not arrive. SMTP has no idempotency key.

`PublishReceipt.ProviderResponse` holds the text of the reply of the server to the end of the email, with no status code, for example `2.0.0 Ok: queued as 4FQX2`. `ProviderMessageId` holds the id of a known form of that text:

| Server | Reply | `ProviderMessageId` |
|---|---|---|
| Postfix and Mailpit | `250 2.0.0 Ok: queued as 4FQX2` | `4FQX2` |
| The SMTP interface of Amazon SES | `250 Ok 0100018c5e0f4c2f-...-000000` | `0100018c5e0f4c2f-...-000000` |
| Each other server | any other text | null |

## Version history

### 0.18.0 (2026-12-04)

- The first version: the SMTP email client with `UseSmtp`, on MailKit 5 (D403). It has three TLS modes with no fallback to plain text (D404), a pin of the certificate of the server (D405), a login with a user name and a password, the Message-ID of the outgoing message, and the reply of the server in `PublishReceipt.ProviderResponse` (D409). The package sets `IsAotCompatible` (D411).
