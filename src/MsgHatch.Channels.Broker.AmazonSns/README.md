# MsgHatch.Channels.Broker.AmazonSns

The Amazon SNS client of the [MsgHatch](https://github.com/biliktamas79/MsgHatch) broker channel. The package implements `IBrokerClient` of `MsgHatch.Channels.Broker` with the SNS API of the AWS SDK. Each broker message goes to a standard SNS topic.

A receipt means that SNS accepted the message for the topic. SNS delivers to each subscription later, and a subscription that cannot receive loses the message. SNS sends at most 10 message attributes to an SQS subscription with raw message delivery, so the client refuses a message with more than 10 headers.

## Install

```shell
dotnet add package MsgHatch.Channels.Broker.AmazonSns
```

## Quick start

[//]: # (snippet: setup)
```csharp
services.AddMsgHatch()
    .UseAmazonSnsBroker();
```

`UseAmazonSnsBroker` selects the SNS client and the broker transport. It registers an `IAmazonSimpleNotificationService` client for the region of the options when the host has not registered one, so the AWS SDK gives the credentials. That client has `MaxErrorRetry` 0, so the AWS SDK makes no retry. The outbox tries a failed publish again with its own delays, and records each try. It binds `AmazonSnsOptions` from the section `AmazonSns` under the root of `AddMsgHatch`, by default `MsgHatch:AmazonSns`, and validates them at the start of the host. A value from code wins over the configuration:

[//]: # (snippet: setup-code)
```csharp
services.AddMsgHatch()
    .UseAmazonSnsBroker(o => o.Region = "eu-central-1");
```

## Errors

The client returns a `Failure` for each failure, and does not throw. A content type with no topic in `Topics` and no `DefaultTopicArn` gives `NotFound`, and more than 10 headers, or a header name or value that SNS does not accept, give `ValidationFailed`, with no call. A cancelled token gives `OperationCancelled`. Then the classifiers of the host decide, which `AddExceptionClassifier<AmazonSnsBrokerClient, TClassifier>()` adds. Then the built-in mapping applies:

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

## Links

- [MsgHatch on GitHub](https://github.com/biliktamas79/MsgHatch)
- [Design](https://github.com/biliktamas79/MsgHatch/blob/main/docs/design.md)
- [MsgHatch.Channels.Broker](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Channels.Broker)
- [MsgHatch.Channels.Broker.Wolverine](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Channels.Broker.Wolverine)
