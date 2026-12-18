# MsgHatch.Channels.Email.AmazonSes

The Amazon SES client of the [MsgHatch](https://github.com/biliktamas79/MsgHatch) email channel. The package implements `IEmailClient` of `MsgHatch.Channels.Email` with the SES v2 API of the AWS SDK.

SES has no idempotency key. If the process stops after SES accepts an email and before the outbox records the try, the email is sent again.

## Install

```shell
dotnet add package MsgHatch.Channels.Email.AmazonSes
```

## Quick start

[//]: # (snippet: setup)
```csharp
services.AddMsgHatch()
    .UseAmazonSes();
```

`UseAmazonSes` selects the SES client and the email transport. It registers an `IAmazonSimpleEmailServiceV2` client for the region of the options when the host has not registered one, so the AWS SDK gives the credentials. That client makes no retry of the AWS SDK, because the outbox tries a failed send again, and a retry after a timeout can send an email that SES accepted a second time. A client that the host registers keeps its own settings. It binds `AmazonSesOptions` from the section `AmazonSes` under the root of `AddMsgHatch`, by default `MsgHatch:AmazonSes`, and validates them at the start of the host. A value from code wins over the configuration:

[//]: # (snippet: setup-code)
```csharp
services.AddMsgHatch()
    .UseAmazonSes("noreply@example.com");
```

## Permissions

The credentials need two IAM actions: `ses:SendEmail` for each email, and `ses:GetAccount` for the health check of the channel. The section [Errors](#errors) gives the error and the log event of refused credentials and of a missing permission.

## Addresses

Each address of an email is an `EmailAddress` of `MsgHatch.Channels.Email`, with an address and an optional display name. SES accepts only 7-bit ASCII, so the client writes a display name with other letters in the encoded-word syntax of RFC 2047, and a domain with other letters in Punycode. It reads the name and the address of each value with no new parse. A local part with other letters, and a domain with no Punycode, stay as they are, and SES refuses the email. SES accepts at most 50 addresses in To, Cc, and Bcc together.

## Errors

The client returns a `Failure` for each failure, and does not throw. A cancelled token gives `OperationCancelled`. Then the classifiers of the host decide, which `AddExceptionClassifier<AmazonSimpleEmailServiceClient, TClassifier>()` adds. Then the built-in mapping applies:

| Failure | Error | Log event |
|---|---|---|
| A throttle: `TooManyRequestsException` or `LimitExceededException` | `RateLimited` | |
| Credentials that AWS refuses: the AWS error code `UnrecognizedClientException`, `InvalidClientTokenId`, `SignatureDoesNotMatch`, `InvalidSignatureException`, `IncompleteSignature`, `MissingAuthenticationToken`, `MissingAuthenticationTokenException`, `ExpiredToken`, or `ExpiredTokenException` | `Unauthenticated` | 2101, Critical |
| No credentials from the credential source of the AWS SDK: an `AmazonClientException`, for example `ProfileNotFoundException`, or `ProcessAWSCredentialException`, `FederatedAuthenticationFailureException`, or `FederatedAuthenticationCancelledException` | `CredentialsUnavailable` | 2102, Critical |
| An account that cannot send: `SendingPausedException`, `AccountSuspendedException`, or each other AWS error with the status 401 or 403, for example a missing permission | `Unavailable` | 2100, Critical |
| A sender domain that SES does not accept: `MailFromDomainNotVerifiedException` | `Unavailable` | 2103, Critical |
| No network, or an AWS error with the status 500 or more | `Unavailable` | |
| A refused email: `MessageRejectedException`, `BadRequestException`, or `NotFoundException` | `Rejected` | |
| Each other exception | `Exception` | |

The reason of the events 2100 and 2101 is the AWS error code, and the reason of the events 2102 and 2103 is the name of the exception type. The event 2103 also holds the id of the outgoing message, and no address. The message of an error is `Amazon SES:` and the name of the exception type, because the text of an SES exception can contain an address or the name of a profile. An error has the wait that SES asked for in its response as `RetryAfter`. The health check uses the same mapping, and gives `Unavailable` when sending is disabled for the account. The errors of the credentials and of the account are transient, so the messages stay pending and the channel goes down after `ErrorThreshold` errors, until the health check passes. The health check reads the account and does not see the sender, so a wrong sender domain does not keep the channel down: the loop marks the channel up after each `CheckInterval`, one try of one message fails again with the event 2103 and marks it down, and the message fails at `MaxTryCount`. So an administrator has the time of the retries to correct the sender. `MessageRejectedException` stays `Rejected`, because SES gives it also for a refused content. The errors of one email registration with its own sender count toward the down state of the whole channel.

The client of `UseAmazonSes` gets its credentials from the default credential chain of the AWS SDK, for example from the environment variables, a profile, or the role of the container or the instance. With no credentials, no request reaches AWS. A host that registers its own `IAmazonSimpleEmailServiceV2` with its own credential provider adds a classifier for the exceptions of that provider, because the built-in mapping cannot tell them from an error of SES.

## Attachments

The client sends the attachments of an email in `Attachments` of the simple content of the SES API v2, so SES builds the MIME message. SES allows 40 MB for each email after the Base64 encoding, and refuses some file types. The client reads each file into memory before the send. The email transport of `MsgHatch.Channels.Email` opens each file of the attachment store, and disposes it after the send.

## Options

[//]: # (options: AmazonSesOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `SenderEmail` | `string` | none | Required. The sender address of each email with no address of its own. Only 7-bit ASCII, so a domain with other letters must be in Punycode. |
| `SenderName` | `string?` | none | At most 100 characters, with no control character. A name with one of the characters `,;<>()[]:`, a double quote, or a backslash is sent in double quotes. |
| `Region` | `string?` | the region of the AWS SDK configuration | An AWS region, for example `eu-west-1`. |

[//]: # (snippet: options)
```json
{
  "MsgHatch": {
    "AmazonSes": {
      "SenderEmail": "noreply@example.com",
      "SenderName": "Example Shop",
      "Region": "eu-west-1"
    }
  }
}
```

## Links

- [MsgHatch on GitHub](https://github.com/biliktamas79/MsgHatch)
- [Design](https://github.com/biliktamas79/MsgHatch/blob/main/docs/design.md)
- [MsgHatch.Channels.Email](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Channels.Email)
- [MsgHatch.Channels.Email.Resend](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Channels.Email.Resend)
- [MsgHatch.Channels.Email.Smtp](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Channels.Email.Smtp)
