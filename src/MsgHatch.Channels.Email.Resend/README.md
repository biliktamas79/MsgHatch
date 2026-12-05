# MsgHatch.Channels.Email.Resend

The Resend client of the [MsgHatch](https://github.com/biliktamas79/MsgHatch) email channel. The package implements `IEmailClient` of `MsgHatch.Channels.Email` with the HTTP API of Resend. Each send carries an idempotency key, so a send again of the same message within 24 hours gives no second email.

## Install

```shell
dotnet add package MsgHatch.Channels.Email.Resend
```

## Setup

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

## Options

[//]: # (options: ResendOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `ApiKey` | `string` | none | Required. An API key with the permission "sending access" is enough. Keep it in a secret store, not in `appsettings.json`. |
| `SenderEmail` | `string` | none | Required. The sender address of each email with no address of its own. Its domain must be verified in Resend. |
| `SenderName` | `string?` | none | At most 100 characters, with no control character. A name with one of the characters `,;<>()[]:`, a double quote, or a backslash is sent in double quotes. |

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

## Errors

The client returns an `Error` for each failure, and does not throw. A cancelled token gives `OperationCancelled`. The mapping of a send:

| Failure | Error | Log event |
|---|---|---|
| The rate limit or the daily quota: 429 | `RateLimited` | |
| A status 500 or more | `Unavailable` | |
| An error of the API key: each 401, or a 403 `restricted_api_key` or `suspended_api_key` | `Unauthenticated` | 3000, Critical |
| A send in progress under the same idempotency key: 409 `concurrent_idempotent_requests` | `Unavailable` | |
| Each other error response, for example a 422 `missing_required_field` | `Rejected` | |
| No network | `Unavailable` | |
| Each other exception | `Exception` | |

The classifiers of the host, which `AddExceptionClassifier<ResendEmailClient, TClassifier>()` adds, decide for an exception before the built-in mapping. An error response is not an exception, so they do not see it. The event 3000 holds the HTTP status and the error name of Resend.

The health check reads `GET /domains`. A 401 `restricted_api_key` is a success, because it comes from a valid key that can only send. A 401 other than `restricted_api_key`, a 400 `validation_error`, and a 403 `restricted_api_key` or `suspended_api_key` give `Unauthenticated`. A 429 gives `RateLimited`, and each other error gives `Unavailable`. The health check writes no log event.

The message of an error has only the HTTP status and the error name of Resend, for example `Resend: HTTP 401 validation_error`, because the message of a Resend error can contain an address. An error response has the wait of its header `retry-after` in seconds as `RetryAfter`. The errors of the API key are transient, so the messages stay pending and the channel goes down after `ErrorThreshold` errors, until the health check passes.

## Version history

### 0.20.0 (2026-12-05)

- Breaking: an error of the API key gives `Errors.Unauthenticated` (D440), in place of `Errors.Unavailable` (D448). A send gives it for each 401, and for a 403 `restricted_api_key` or `suspended_api_key`, with the Critical event 3000 as before. The health check gives it for a 401 other than `restricted_api_key`, for a 400 `validation_error`, and for a 403 `restricted_api_key` or `suspended_api_key`, with no event as before. A 401 `restricted_api_key` of the health check stays a success, because it comes from a valid key that can only send. The type is transient, so the messages stay pending, and the channel goes down after `ErrorThreshold` errors, as before. The public API does not change.

### 0.19.0 (2026-12-04)

- The package sets `IsAotCompatible` (D399). So the trim and AOT analyzers check its code in each build, and each warning is an error. A host can publish the package trimmed or with native AOT. The API does not change. The rule `MaxLength(100)` of `SenderName` suppresses the trim warning IL2026 of the attribute, because the source-generated validator checks the rule with no reflection. A name of more than 100 characters still fails the startup validation.

### 0.17.1 (2026-12-04)

- The Critical event 3000 of an error of the API key holds the HTTP `Status` and the error name as `Reason`, which is null when Resend gives no name. The event no longer makes a text of the status, so it allocates no string.

### 0.16.0 (2026-12-02)

- Breaking: `ResendOptionsValidator` is internal, because only `UseResend` builds it (D380). The setup validates the options at the start, as before.
- Breaking: A `SenderName` with a control character fails the startup validation, because it can start another header. A sender name with one of the characters `,;<>()[]:`, a double quote, or a backslash is sent in double quotes (D385).
- The client sends the text of each `EmailAddress` of an email, which `ToString` gives (D389).
- The texts of the errors, the exceptions, and the options and setup failures state the rule that a value breaks, or the cause of the failure (D397). They give the data to find and fix the fault, for example the limit and the actual length, or the id of the message. The error codes do not change.

### 0.13.0 (2026-12-02)

- The client sends each address of the list `EmailMessage.To` in `to`, and the addresses of `EmailMessage.ReplyTo` in `reply_to` (D353). Resend accepts at most 50 addresses in `to`.

### 0.8.0 (2026-11-26)

- Breaking: the constant `ResendOptions.SectionName` is removed. `ResendOptions.SectionKey` is `Resend`, the key of the section under the root of `AddMsgHatch`, by default `MsgHatch:Resend`. The section follows the root of `AddMsgHatch`, which the parameter `configSectionPath` of `MsgHatch.Domain` 0.8.0 sets. A host with the default root changes no setting.

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.6.0 (2026-11-25)

- Breaking: the package id is `MsgHatch.Channels.Email.Resend`, not `MsgHatch.Email.Resend`. Each namespace starts with `MsgHatch.Channels.Email.Resend`, not `MsgHatch.Email.Resend`. The class names and the setup methods do not change, so a host changes only its package reference and its `using` directives.

### 0.2.1 (2026-11-24)

- The package depends on the latest stable version of `Microsoft.Extensions.Http` within the major 10 at the time of the pack, not on 10.0.14. The API does not change.

### 0.1.0 (2026-11-22)

- The first version: the Resend email client with `UseResend`, with an idempotency key for each send.
