using Amazon.Runtime;

namespace MsgHatch;

/// <summary>
/// The failures of the AWS credentials (D446, D449). The AWS SDK keeps the code of a refused credential in the base
/// exception of the service, with no type of its own, so only the AWS error code tells them apart. The list has the
/// forms of the query protocol and of the JSON protocol of each code. The SNS client and the SES client compile this
/// file.
/// </summary>
internal static class AwsCredentialFailures
{
    /// <summary>Whether AWS refused the credentials of the request: an unknown key, a wrong signature, or an expired token.</summary>
    public static bool IsRefused(AmazonServiceException exception) => exception.ErrorCode is
        "UnrecognizedClientException" or "InvalidClientTokenId" or "SignatureDoesNotMatch" or "InvalidSignatureException"
        or "IncompleteSignature" or "MissingAuthenticationToken" or "MissingAuthenticationTokenException" or "ExpiredToken"
        or "ExpiredTokenException";

    /// <summary>
    /// Whether the credential source of the AWS SDK gave no credentials, before a request: for example the default
    /// credential chain that finds none, a missing profile, or a failed credential process. An answer of AWS is an
    /// <see cref="AmazonServiceException"/>, which is not an <see cref="AmazonClientException"/>.
    /// </summary>
    public static bool IsSourceFailure(Exception exception) => exception is AmazonClientException or ProcessAWSCredentialException
        or FederatedAuthenticationFailureException or FederatedAuthenticationCancelledException;
}
