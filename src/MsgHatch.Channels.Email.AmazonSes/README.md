# MsgHatch.Channels.Email.AmazonSes

The Amazon SES client of the [MsgHatch](https://github.com/biliktamas79/MsgHatch) email channel. The package implements `IEmailClient` of `MsgHatch.Channels.Email` with the SES v2 API of the AWS SDK.

SES has no idempotency key. If the process stops after SES accepts an email and before the outbox records the try, the email is sent again.

## Install

```shell
dotnet add package MsgHatch.Channels.Email.AmazonSes
```

## Setup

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

## Permissions

The credentials need two IAM actions: `ses:SendEmail` for each email, and `ses:GetAccount` for the health check of the channel. The section [Errors](#errors) gives the error and the log event of refused credentials and of a missing permission.

## Addresses

Each address of an email is an `EmailAddress` of `MsgHatch.Channels.Email`, with an address and an optional display name (D389). SES accepts only 7-bit ASCII, so the client writes a display name with other letters in the encoded-word syntax of RFC 2047, and a domain with other letters in Punycode. It reads the name and the address of each value with no new parse. A local part with other letters, and a domain with no Punycode, stay as they are, and SES refuses the email. SES accepts at most 50 addresses in To, Cc, and Bcc together.

## Errors

The client returns an `Error` for each failure, and does not throw. A cancelled token gives `OperationCancelled`. Then the classifiers of the host decide, which `AddExceptionClassifier<AmazonSimpleEmailServiceClient, TClassifier>()` adds. Then the built-in mapping applies:

| Failure | Error | Log event |
|---|---|---|
| A throttle: `TooManyRequestsException` or `LimitExceededException` | `RateLimited` | |
| Credentials that AWS refuses: the AWS error code `UnrecognizedClientException`, `InvalidClientTokenId`, `SignatureDoesNotMatch`, `InvalidSignatureException`, `IncompleteSignature`, `MissingAuthenticationToken`, `MissingAuthenticationTokenException`, `ExpiredToken`, or `ExpiredTokenException` | `Unauthenticated` | 2101, Critical |
| No credentials from the credential source of the AWS SDK: an `AmazonClientException`, for example `ProfileNotFoundException`, or `ProcessAWSCredentialException`, `FederatedAuthenticationFailureException`, or `FederatedAuthenticationCancelledException` | `CredentialsUnavailable` | 2102, Critical |
| An account that cannot send: `SendingPausedException`, `AccountSuspendedException`, or each other AWS error with the status 401 or 403, for example a missing permission | `Unavailable` | 2100, Critical |
| No network, or an AWS error with the status 500 or more | `Unavailable` | |
| A refused email: `MessageRejectedException`, `BadRequestException`, `MailFromDomainNotVerifiedException`, or `NotFoundException` | `Rejected` | |
| Each other exception | `Exception` | |

The reason of the events 2100 and 2101 is the AWS error code, and the reason of the event 2102 is the name of the exception type. The message of an error is `Amazon SES:` and the name of the exception type, because the text of an SES exception can contain an address or the name of a profile. An error has the wait that SES asked for in its response as `RetryAfter`. The health check uses the same mapping, and gives `Unavailable` when sending is disabled for the account. The errors of the credentials and of the account are transient, so the messages stay pending and the channel goes down after `ErrorThreshold` errors, until the health check passes.

The client of `UseAmazonSes` gets its credentials from the default credential chain of the AWS SDK, for example from the environment variables, a profile, or the role of the container or the instance. With no credentials, no request reaches AWS. A host that registers its own `IAmazonSimpleEmailServiceV2` with its own credential provider adds a classifier for the exceptions of that provider, because the built-in mapping cannot tell them from an error of SES.

## Version history

### 0.20.0 (2026-12-05)

- Breaking: credentials that AWS refuses give `Errors.Unauthenticated` (D440) and the Critical record 2101 with the error code of AWS, in place of `Errors.Unavailable` and the record 2100 (D446, D450). The codes are `UnrecognizedClientException`, `InvalidClientTokenId`, `SignatureDoesNotMatch`, `InvalidSignatureException`, `IncompleteSignature`, `MissingAuthenticationToken`, `MissingAuthenticationTokenException`, `ExpiredToken`, and `ExpiredTokenException`. The type is transient, so the messages stay pending, and the channel goes down after `ErrorThreshold` errors, as before. The public API does not change.
- Breaking: an AWS error with the status 401, for example `NotAuthorized`, gives the error of the account: the Critical record 2100 with the error code of AWS, and `Errors.Unavailable`, as a 403 does (D447). Before, it gave `Errors.Exception` and no record.
- Breaking: a credential source of the AWS SDK that gives no credentials gives `Errors.CredentialsUnavailable` (D440) and the Critical record 2102 with the name of the exception type, in place of `Errors.Exception` and no record (D449, D450). This is each `AmazonClientException`, for example the default credential chain with no credentials or a missing profile (`ProfileNotFoundException`), and `ProcessAWSCredentialException`, `FederatedAuthenticationFailureException`, and `FederatedAuthenticationCancelledException`. No request reaches AWS. The message of the error and of the record never holds the text of the exception, because it names profiles and files of the machine.

### 0.19.0 (2026-12-04)

- The package sets `IsAotCompatible` (D399). So the trim and AOT analyzers check its code in each build, and each warning is an error. A host can publish the package trimmed or with native AOT. The API does not change. The rule `MaxLength(100)` of `SenderName` suppresses the trim warning IL2026 of the attribute, because the source-generated validator checks the rule with no reflection. A name of more than 100 characters still fails the startup validation.

### 0.16.1 (2026-12-03)

- A 403 of SES gives the error of the account: the Critical record 2100 with the error code of AWS, for example `AccessDeniedException`, and `Errors.Unavailable`, so the channel goes down until the health check passes (G-3). Before, a 403 gave `Errors.Exception`. The README names the IAM actions `ses:SendEmail` and `ses:GetAccount`: with no `ses:GetAccount`, the health check fails, and the channel stays down.
- The SES client that the setup registers sets `MaxErrorRetry` to 0, so the AWS SDK makes no retry (G-12). Before, a retry of the SDK after a timeout could send an email that SES accepted a second time. The outbox still tries a failed send again.
- The client builds the sender address of the options at the first email, and then keeps it (G-17). Before, it built the address for each email.

### 0.16.0 (2026-12-02)

- Breaking: `AmazonSesOptionsValidator` is internal, because only `UseAmazonSes` builds it (D380). The setup validates the options at the start, as before.
- Breaking: A `SenderName` with a control character fails the startup validation, because it can start another header. A sender name with one of the characters `,;<>()[]:`, a double quote, or a backslash is sent in double quotes (D385).
- The client reads the name and the address of each `EmailAddress` of an email with no new parse (D389).
- The texts of the errors, the exceptions, and the options and setup failures state the rule that a value breaks, or the cause of the failure (D397). They give the data to find and fix the fault, for example the limit and the actual length, or the id of the message. The error codes do not change.

### 0.13.0 (2026-12-02)

- The client sends each address of the list `EmailMessage.To`, and the addresses of `EmailMessage.ReplyTo` as `ReplyToAddresses` (D353).
- Each address of an email, and the sender address of the email, can be `Name <address>`. A display name with letters outside 7-bit ASCII goes to SES in the encoded-word syntax of RFC 2047, and a domain with such letters in Punycode (D355). Before, only the sender name of the options was encoded.

### 0.8.0 (2026-11-26)

- Breaking: the constant `AmazonSesOptions.SectionName` is removed. `AmazonSesOptions.SectionKey` is `AmazonSes`, the key of the section under the root of `AddMsgHatch`, by default `MsgHatch:AmazonSes`. The section follows the root of `AddMsgHatch`, which the parameter `configSectionPath` of `MsgHatch.Domain` 0.8.0 sets. A host with the default root changes no setting. The error of a missing region names the bound section.

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.6.0 (2026-11-25)

- Breaking: the package id is `MsgHatch.Channels.Email.AmazonSes`, not `MsgHatch.Email.AmazonSES`. Each namespace starts with `MsgHatch.Channels.Email.AmazonSes`, not `MsgHatch.Email.AmazonSES`. The class names and the setup methods do not change, so a host changes only its package reference and its `using` directives.

### 0.2.1 (2026-11-24)

- The package depends on the latest stable version of `AWSSDK.SimpleEmailV2` within the major 4 at the time of the pack, not on 4.0.106.7. The API does not change.

### 0.1.0 (2026-11-22)

- The first version: the Amazon SES email client with `UseAmazonSes`. A throttle error of SES gives a rate limit error with the wait that SES asks for.
