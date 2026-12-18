# MsgHatch.Channels.Email.Smtp

The SMTP client of the [MsgHatch](https://github.com/biliktamas79/MsgHatch) email channel. The package implements `IEmailClient` of `MsgHatch.Channels.Email` with `SmtpClient` of MailKit. It gives each email to one SMTP server, for example Office 365, the SMTP interface of Amazon SES, or a relay of the host.

## Install

```shell
dotnet add package MsgHatch.Channels.Email.Smtp
```

## Quick start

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

The client is a singleton of DI, so DI disposes it at the stop of the host. The dispose sends QUIT on each idle connection, and a connection that a send uses gets QUIT at the end of the send. `DisposeAsync` sends QUIT on the idle connections at the same time, and the sync dispose sends it on one connection after another. Both wait at most 2 seconds in total for the replies, and then close each connection. A connection that a send gives back after the dispose gets QUIT with its own 2 seconds. The dispose also waits for the QUIT of each expired connection that a send closes in the background before the dispose, within the 2 seconds of that close.

## TLS

`Tls` has three values, and no value falls back to plain text when the server offers no TLS:

- `StartTls`: the connection starts with no TLS, and the client starts TLS with STARTTLS before the login. A server with no STARTTLS fails the connection.
- `Implicit`: the connection starts with TLS.
- `None`: no TLS, for a local test server or a relay on the same machine. A login with `None` fails at startup, because the password then crosses the network as plain text.

.NET checks the certificate of the server against the trust store of the operating system. With `ServerCertificateThumbprint`, the client also accepts the one certificate with that SHA-256 thumbprint, for example the self-signed certificate of a relay.

## Login

With no `UserName`, the client sends no AUTH, for example to a relay on the same machine. With `UserName` and `Password`, MailKit selects a SASL mechanism that the server offers.

For a login with an OAuth2 access token, the host implements `ISmtpAccessTokenSource`, and the setup calls `UseSmtp<TTokenSource>`, which registers the source as a singleton. The client asks the source for a token for each new connection, and logs in with XOAUTH2, `UserName`, and the token. A connection of the pool is already logged in, so it asks for no token. `UserName` must have a value and `Password` must be empty, else the startup fails. An error or an exception of the source gives `CredentialsUnavailable` and the event 3502, so a failed source and a refused login have their own error types and events. The package keeps no token, and references no identity library.

The example sends through Office 365. `IMailboxTokens` is a service of the host, which gets the token, for example with `Azure.Identity`, for the scope that Microsoft documents for SMTP AUTH with OAuth2:

[//]: # (snippet: token-source)
```csharp
public sealed class OfficeTokenSource(IMailboxTokens tokens) : ISmtpAccessTokenSource
{
    public async ValueTask<FailureOr<string>> GetAccessTokenAsync(CancellationToken ct) =>
        await tokens.GetSmtpAccessTokenAsync(ct);
}
```

[//]: # (snippet: token-setup)
```csharp
services.AddMsgHatch()
    .UseSmtp<OfficeTokenSource>(o =>
    {
        o.Host = "smtp.office365.com";
        o.UserName = "shop@example.com";
        o.SenderEmail = "shop@example.com";
    });
```

## Other servers

The SMTP interface of Amazon SES takes STARTTLS on the port 587. `UserName` and `Password` are the SMTP credentials that the SES console makes. Keep both in a secret store:

[//]: # (snippet: ses-setup)
```csharp
services.AddMsgHatch()
    .UseSmtp(o =>
    {
        o.Host = "email-smtp.eu-west-1.amazonaws.com";
        o.SenderEmail = "noreply@example.com";
    });
```

A relay on the same machine, for example Postfix, takes the email with no TLS and no login on the port 25:

[//]: # (snippet: relay-setup)
```csharp
services.AddMsgHatch()
    .UseSmtp(o =>
    {
        o.Host = "127.0.0.1";
        o.Tls = SmtpTls.None;
        o.SenderEmail = "noreply@example.com";
    });
```

## The email and the receipt

The client sends `From` of the email, or else the sender of the options, the addresses of `To`, `Cc`, and `ReplyTo` in their headers, and the subject. It sends each address of `Bcc` only in the envelope, and writes no Bcc header. An email with a text body and an HTML body is `multipart/alternative`. A display name with letters outside 7-bit ASCII is an encoded word of RFC 2047.

The header Message-ID is `<{outgoing message id}@{domain of the sender}>`, with the domain in Punycode. So each try of one message has the same Message-ID, and a receiver can find the duplicate of a send whose reply did not arrive. SMTP has no idempotency key.

`PublishReceipt.ProviderResponse` holds the text of the reply of the server to the end of the email, with no status code, for example `2.0.0 Ok: queued as 4FQX2`. `ProviderMessageId` holds the id of a known form of that text:

| Server | Reply | `ProviderMessageId` |
|---|---|---|
| Postfix and Mailpit | `250 2.0.0 Ok: queued as 4FQX2` | `4FQX2` |
| The SMTP interface of Amazon SES | `250 Ok 0100018c5e0f4c2f-...-000000` | `0100018c5e0f4c2f-...-000000` |
| Each other server | any other text | null |

## Errors

The client returns a `Failure` for each failure, and does not throw. A cancelled token gives `OperationCancelled`. Then the classifiers of the host decide, which `AddExceptionClassifier<SmtpEmailClient, TClassifier>()` adds. Then the built-in mapping applies:

| Failure | Error | Log event |
|---|---|---|
| A refused login, a server that offers no authentication or no mechanism of the login, or a reply 530, 534, 535, or 538 to a later command | `Unauthenticated` | 3500, Critical |
| A failed TLS: no STARTTLS, or a certificate that fails the check | `Unavailable` | 3501, Critical |
| An error or an exception of the token source, with no classifier of the host for it | `CredentialsUnavailable` | 3502, Critical |
| A reply 550, 551, 553, or 554 to `MAIL FROM`, which refuses the sender | `Unavailable` | 3503, Critical |
| Each other reply 4xx | `Unavailable` | |
| Each other reply 5xx, for example a refused recipient, or a reply 552 to `MAIL FROM`, which refuses the size of the email | `Rejected` | |
| A lost connection, a timeout, or an error of the protocol or the network | `Unavailable` | |
| Each other exception | `Exception` | |

A refused login, a failed token source, a failed TLS, and a refused sender come from the account or the configuration. Their error types are transient, so the messages stay pending and the channel goes down after `ErrorThreshold` errors. The health check gives `Unauthenticated` for a refused login and `CredentialsUnavailable` for a failed token source, and `Unavailable` for each other failure. Exchange Online refuses a login with a password with the reply `550 5.7.30` when the tenant turned off Basic authentication, so the send gives `Unauthenticated` and the event 3500. A refused recipient fails the whole email with `Rejected`, and the client sends no data. The event 3503 holds the id of the outgoing message and the reply status, and no address. The health check of the client sends NOOP and does not see the sender, so a wrong sender does not keep the channel down: the loop marks the channel up after each `CheckInterval`, one try of one message fails again with the event 3503 and marks it down, and the message fails at `MaxTryCount`. So an administrator has the time of the retries to correct the sender. The errors of one email registration with its own sender count toward the down state of the whole channel. The message of an error has only the status code and the error code of MailKit, for example `SMTP: 550 RecipientNotAccepted`, or the name of the exception type, because the text of a reply can contain an address. A reply of SMTP gives no wait, so `RetryAfter` is null. A classifier of the host can give `RateLimited` for the throttle reply of its provider.

## Attachments

The client adds each attachment of an email as a MIME part with its file name and its content type. The client reads each file into memory before the send. The SMTP server sets the size limit of an email. The email transport of `MsgHatch.Channels.Email` opens each file of the attachment store, and disposes it after the send.

## Options

[//]: # (options: SmtpOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `Host` | `string` | none | Required. The name or the address of the SMTP server, for example `smtp.office365.com`. |
| `Port` | `int?` | 587 for `StartTls`, 465 for `Implicit`, and 25 for `None` | From 1 to 65535. |
| `Tls` | `SmtpTls` | `StartTls` | `StartTls`, `Implicit`, or `None`. |
| `UserName` | `string?` | none | The user name of the login. Required with `Password` and with a token source. Not allowed with `Tls` `None`. |
| `Password` | `string?` | none | Required with `UserName`, and empty with a token source. Keep it in a secret store, not in `appsettings.json`. |
| `ServerCertificateThumbprint` | `string?` | none | The SHA-256 thumbprint of one certificate as 64 hexadecimal characters. |
| `SenderEmail` | `string` | none | Required. The sender address of each email with no address of its own. |
| `SenderName` | `string?` | none | At most 100 characters, with no control character. |
| `Timeout` | `TimeSpan` | 30 seconds | From 1 second to 5 minutes. The read timeout and the write timeout of each command. |
| `MaxConnections` | `int` | 2 | From 1 to 100. The most open connections of the client. |
| `IdleTimeout` | `TimeSpan` | 30 seconds | From 1 second to 10 minutes. A connection with no send for this time closes with QUIT in the background at its next use, and the send does not wait for the reply. |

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

Keep `IdleTimeout` shorter than the idle time after which the server closes a connection. The server can still close an idle connection first. MailKit then reports a reset, a close with no reply, or a reply 421, and the send uses a new connection one time. Each other failure, and each failure of a new connection, gives its error with no second try.

## Links

- [MsgHatch on GitHub](https://github.com/biliktamas79/MsgHatch)
- [Design](https://github.com/biliktamas79/MsgHatch/blob/main/docs/design.md)
- [MsgHatch.Channels.Email](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Channels.Email)
- [MsgHatch.Channels.Email.AmazonSes](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Channels.Email.AmazonSes)
- [MsgHatch.Channels.Email.Resend](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Channels.Email.Resend)
