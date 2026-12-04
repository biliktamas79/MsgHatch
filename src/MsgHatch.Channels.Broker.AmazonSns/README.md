# MsgHatch.Channels.Broker.AmazonSns

The Amazon SNS client of the [MsgHatch](https://github.com/biliktamas79/MsgHatch) broker channel. The package implements `IBrokerClient` of `MsgHatch.Channels.Broker` with the SNS API of the AWS SDK. Each broker message goes to a standard SNS topic.

A receipt means that SNS accepted the message for the topic. SNS delivers to each subscription later, and a subscription that cannot receive loses the message. SNS sends at most 10 message attributes to an SQS subscription with raw message delivery, so the client refuses a message with more than 10 headers.

## Install

```shell
dotnet add package MsgHatch.Channels.Broker.AmazonSns
```

## Setup

[//]: # (snippet: setup)
```csharp
services.AddMsgHatch()
    .UseAmazonSnsBroker();
```

`UseAmazonSnsBroker` selects the SNS client and the broker transport. It registers an `IAmazonSimpleNotificationService` client for the region of the options when the host has not registered one, so the AWS SDK gives the credentials. That client has `MaxErrorRetry` 0, so the AWS SDK makes no retry. The outbox tries a failed publish again with its own delays, and records each try (D414). It binds `AmazonSnsOptions` from the section `AmazonSns` under the root of `AddMsgHatch`, by default `MsgHatch:AmazonSns`, and validates them at the start of the host. A value from code wins over the configuration:

[//]: # (snippet: setup-code)
```csharp
services.AddMsgHatch()
    .UseAmazonSnsBroker(o => o.Region = "eu-central-1");
```

## Options

[//]: # (options: AmazonSnsOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `Region` | `string?` | the region of the AWS SDK configuration | An AWS region, for example `eu-west-1`. |
| `DefaultTopicArn` | `string?` | none | The topic of each broker registration with no topic in `Topics`. A standard topic, not FIFO. |
| `Topics` | `Dictionary<string, string>` | empty | The topic ARN of each broker registration, with the name of the registration as the key: `OrderShipped` for the content type `Broker:OrderShipped`. Each ARN is a standard topic. |

[//]: # (snippet: options)
```json
{
  "MsgHatch": {
    "AmazonSns": {
      "Region": "eu-west-1",
      "DefaultTopicArn": "arn:aws:sns:eu-west-1:123456789012:shop-events",
      "Topics": {
        "OrderShipped": "arn:aws:sns:eu-west-1:123456789012:shop-orders"
      }
    }
  }
}
```

## Errors

The client returns an `Error` for each failure, and does not throw. A content type with no topic in `Topics` and no `DefaultTopicArn` gives `NotFound`, and more than 10 headers, or a header name or value that SNS does not accept, give `ValidationFailed`, with no call. A cancelled token gives `OperationCancelled`. Then the classifiers of the host decide, which `AddExceptionClassifier<AmazonSnsBrokerClient, TClassifier>()` adds. Then the built-in mapping applies:

| Failure | Error | Log event |
|---|---|---|
| A throttle: `ThrottledException`, `KMSThrottlingException`, the AWS error code `Throttled`, `Throttling`, or `KMSThrottling`, or the status 429 | `RateLimited` | |
| Credentials that AWS refuses: `InvalidSecurityException`, or the AWS error code `InvalidClientTokenId`, `UnrecognizedClientException`, `SignatureDoesNotMatch`, `InvalidSignatureException`, `IncompleteSignature`, `MissingAuthenticationToken`, `MissingAuthenticationTokenException`, `ExpiredToken`, or `ExpiredTokenException` | `Unauthenticated` | 2311, Critical |
| No credentials from the credential source of the AWS SDK: an `AmazonClientException`, for example `ProfileNotFoundException`, or `ProcessAWSCredentialException`, `FederatedAuthenticationFailureException`, or `FederatedAuthenticationCancelledException` | `CredentialsUnavailable` | 2312, Critical |
| A topic, a permission, or a KMS key that an administrator must fix: `NotFoundException`, `AuthorizationErrorException`, `KMSAccessDeniedException`, `KMSDisabledException`, `KMSInvalidStateException`, `KMSNotFoundException`, `KMSOptInRequiredException`, or each other AWS error with the status 401 or 403, for example `AccessDenied` | `Unavailable` | 2310, Critical |
| A message that SNS refuses: `InvalidParameterException` or `InvalidParameterValueException`, or a payload that the JSON serializer cannot write | `Rejected` | |
| No network, `InternalErrorException`, or an AWS error with the status 500 or more | `Unavailable` | |
| Each other exception | `Exception` | |

The reason of the event 2311 is the AWS error code, and the reason of the event 2312 is the name of the exception type. The reason of the event 2310 is the name of the exception type, or the AWS error code of an error with no type of its own. The message of an error is `Amazon SNS:` and the name of the exception type, because the text of an SNS exception can contain a header value or the name of a profile. An error has the wait of the header `x-amz-retry-after` in milliseconds, or else of the header `Retry-After` in seconds, as `RetryAfter`. The health check calls `GetTopicAttributes` for each configured topic, with the same mapping, and gives the first error. The errors of the credentials and of the topics are transient, so the messages stay pending and the channel goes down after `ErrorThreshold` errors, until the health check passes.

The client of `UseAmazonSnsBroker` gets its credentials from the default credential chain of the AWS SDK, for example from the environment variables, a profile, or the role of the container or the instance. With no credentials, no request reaches AWS. A host that registers its own `IAmazonSimpleNotificationService` with its own credential provider adds a classifier for the exceptions of that provider, because the built-in mapping cannot tell them from an error of SNS.

## Version history

### 0.20.0 (2026-12-05)

- Breaking: credentials that AWS refuses give `Errors.Unauthenticated` (D440) and the Critical record 2311 with the error code of AWS, in place of `Errors.Exception` and no record (D446, D450). The codes are `InvalidClientTokenId`, `UnrecognizedClientException`, `SignatureDoesNotMatch`, `InvalidSignatureException`, `IncompleteSignature`, `MissingAuthenticationToken`, `MissingAuthenticationTokenException`, `ExpiredToken`, and `ExpiredTokenException`, and the exception `InvalidSecurityException`. The type is transient, so the messages stay pending, and the channel goes down after `ErrorThreshold` errors (D86). The public API does not change.
- Breaking: each other AWS error with the status 401 or 403, for example `AccessDenied`, `AccessDeniedException`, `NotAuthorized`, or `OptInRequired`, gives `Errors.Unavailable` and the Critical record 2310, as a missing topic and `AuthorizationErrorException` do (D447). The reason of the record is the AWS error code. Before, these errors gave `Errors.Exception` and no record.
- Breaking: a credential source of the AWS SDK that gives no credentials gives `Errors.CredentialsUnavailable` (D440) and the Critical record 2312 with the name of the exception type, in place of `Errors.Exception` and no record (D449, D450). This is each `AmazonClientException`, for example the default credential chain with no credentials or a missing profile (`ProfileNotFoundException`), and `ProcessAWSCredentialException`, `FederatedAuthenticationFailureException`, and `FederatedAuthenticationCancelledException`. No request reaches AWS. The message of the error and of the record never holds the text of the exception, because it names profiles and files of the machine.

### 0.19.0 (2026-12-04)

- The package sets `IsAotCompatible` (D399). So the trim and AOT analyzers check its code in each build, and each warning is an error. A host can publish the package trimmed or with native AOT. The API does not change.

### 0.17.2 (2026-12-04)

- The SNS client that the setup registers sets `MaxErrorRetry` to 0, so the AWS SDK makes no retry, as the SES client does (D414). Before, the SDK default was 2, so one try of the outbox sent up to 3 requests. A retry of the SDK after a timeout could publish a message a second time, the history showed one try, and the down state of the channel came later. A client that the host registers keeps its own settings.

### 0.16.1 (2026-12-03)

- A payload that the serializer cannot write, with a `JsonException` or a `NotSupportedException`, gives `Errors.Rejected`, as on Wolverine, so the dispatcher does not try it again (G-8). Before, it gave `Errors.Exception`.

### 0.16.0 (2026-12-02)

- Breaking: `AmazonSnsOptionsValidator` is internal, because only `UseAmazonSnsBroker` builds it (D380). The setup validates the options at the start, as before.
- The texts of the errors, the exceptions, and the options and setup failures state the rule that a value breaks, or the cause of the failure (D397). They give the data to find and fix the fault, for example the limit and the actual length, or the id of the message. The error codes do not change.

### 0.8.0 (2026-11-26)

- Breaking: the constant `AmazonSnsOptions.SectionName` is removed. `AmazonSnsOptions.SectionKey` is `AmazonSns`, the key of the section under the root of `AddMsgHatch`, by default `MsgHatch:AmazonSns`. The section follows the root of `AddMsgHatch`, which the parameter `configSectionPath` of `MsgHatch.Domain` 0.8.0 sets. A host with the default root changes no setting. The error of a missing region names the bound section.

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.6.0 (2026-11-25)

- Breaking: the package id is `MsgHatch.Channels.Broker.AmazonSns`, not `MsgHatch.Broker.AmazonSns`. Each namespace starts with `MsgHatch.Channels.Broker.AmazonSns`, not `MsgHatch.Broker.AmazonSns`. The class names and the setup methods do not change, so a host changes only its package reference and its `using` directives.

### 0.2.1 (2026-11-24)

- The package depends on the latest stable version of `AWSSDK.SimpleNotificationService` within the major 4 at the time of the pack, not on 4.0.100.22. The API does not change.

### 0.1.0 (2026-11-22)

- The first version: the Amazon SNS broker client with `UseAmazonSnsBroker`, a topic for each registration or one default topic, and a rate limit error with the wait that SNS asks for.
