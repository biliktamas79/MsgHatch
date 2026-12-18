# MsgHatch.Channels.Email.Resend

The Resend client of the [MsgHatch](https://github.com/biliktamas79/MsgHatch) email channel. The package implements `IEmailClient` of `MsgHatch.Channels.Email` with the HTTP API of Resend. Each send carries an idempotency key, so a send again of the same message within 24 hours gives no second email.

## Install

```shell
dotnet add package MsgHatch.Channels.Email.Resend
```

## Quick start

[//]: # (snippet: setup)
```csharp
services.AddMsgHatch()
    .UseResend();
```

`UseResend` selects the Resend client, the email transport, and a named HTTP client, which the host can configure further. It binds `ResendOptions` from the section `Resend` under the root of `AddMsgHatch`, by default `MsgHatch:Resend`, and validates them at the start of the host. A value from code wins over the configuration:

[//]: # (snippet: setup-code)
```csharp
services.AddMsgHatch()
    .UseResend(o => o.SenderName = "Example Shop");
```

## Errors

The client returns a `Failure` for each failure, and does not throw. A cancelled token gives `OperationCancelled`. The mapping of a send:

| Failure | Error | Log event |
|---|---|---|
| The rate limit or the daily quota: 429 | `RateLimited` | |
| A status 500 or more | `Unavailable` | |
| An error of the API key: each 401, or a 403 `restricted_api_key` or `suspended_api_key` | `Unauthenticated` | 3000, Critical |
| A refusal of the setup of the account: each other 403, for example a `validation_error` for a domain of `from` that is not verified, or for a recipient other than the own address in the test mode of an account | `Unavailable` | 3002, Critical |
| A send in progress under the same idempotency key: 409 `concurrent_idempotent_requests` | `Unavailable` | |
| Each other error response, for example a 422 `missing_required_field` | `Rejected` | |
| No network | `Unavailable` | |
| A request that does not end within `Timeout` | `Unavailable` | |
| A status 2xx with a reply that has no readable id: the email is sent, so the send is a success with no provider id | none | 3001, Warning |
| Each other exception | `Exception` | |

The classifiers of the host, which `AddExceptionClassifier<ResendEmailClient, TClassifier>()` adds, decide for an exception before the built-in mapping. An error response is not an exception, so they do not see it. The event 3000 holds the HTTP status and the error name of Resend. The event 3001 holds the id of the outgoing message, the HTTP status, and the name of the exception type. The event 3002 holds the id of the outgoing message, the HTTP status, and the error name of Resend. The messages stay pending until an administrator verifies the domain or ends the test mode. The health check reads the domains and does not see the sender, so a wrong sender does not keep the channel down: the loop marks the channel up after each `CheckInterval`, one try of one message fails again with the event 3002 and marks it down, and the message fails at `MaxTryCount`. So an administrator has the time of the retries to correct the sender. The errors of one email registration with its own sender count toward the down state of the whole channel.

The health check reads `GET /domains`. A 401 `restricted_api_key` is a success, because it comes from a valid key that can only send. A 401 other than `restricted_api_key`, a 400 `validation_error`, and a 403 `restricted_api_key` or `suspended_api_key` give `Unauthenticated`. A 429 gives `RateLimited`, and each other error gives `Unavailable`. The health check writes no log event.

The message of an error has only the HTTP status and the error name of Resend, for example `Resend: HTTP 401 validation_error`, because the message of a Resend error can contain an address. An error response has the wait of its header `retry-after` in seconds as `RetryAfter`. The errors of the API key are transient, so the messages stay pending and the channel goes down after `ErrorThreshold` errors, until the health check passes.

## Attachments

The client sends the attachments of an email in `attachments` of the API, with the content in Base64, `filename`, and `content_type`. Resend allows 40 MB for each email after the Base64 encoding. The client reads each file into memory before the send. The email transport of `MsgHatch.Channels.Email` opens each file of the attachment store, and disposes it after the send.

## Options

[//]: # (options: ResendOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `ApiKey` | `string` | none | Required. An API key with the permission "sending access" is enough. Keep it in a secret store, not in `appsettings.json`. |
| `SenderEmail` | `string` | none | Required. The sender address of each email with no address of its own. Its domain must be verified in Resend. |
| `SenderName` | `string?` | none | At most 100 characters, with no control character. A name with one of the characters `,;<>()[]:`, a double quote, or a backslash is sent in double quotes. |
| `Timeout` | `TimeSpan` | 30 seconds | From 1 second to 5 minutes. The time limit of one request to Resend, also of the health check. |

[//]: # (snippet: options)
```json
{
  "MsgHatch": {
    "Resend": {
      "SenderEmail": "noreply@example.com",
      "SenderName": "Example Shop"
    }
  }
}
```

The example has no `ApiKey`, because the key comes from a secret store, for example the user secrets or an environment variable `MsgHatch__Resend__ApiKey`.

## Links

- [MsgHatch on GitHub](https://github.com/biliktamas79/MsgHatch)
- [Design](https://github.com/biliktamas79/MsgHatch/blob/main/docs/design.md)
- [MsgHatch.Channels.Email](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Channels.Email)
- [MsgHatch.Channels.Email.AmazonSes](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Channels.Email.AmazonSes)
- [MsgHatch.Channels.Email.Smtp](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Channels.Email.Smtp)
