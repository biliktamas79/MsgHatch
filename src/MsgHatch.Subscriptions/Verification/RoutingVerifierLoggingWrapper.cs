using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Subscriptions.Verification;

/// <summary>
/// The logging wrapper of the routing verifier (section 4.15). It logs the tenant of its key, the message type of the request
/// (D37), and the counts of the report, and never a row, the list of the test users, or an address.
/// </summary>
internal sealed class RoutingVerifierLoggingWrapper(
    IRoutingVerifier inner, TenantKey key, ILogger<RoutingVerifierLoggingWrapper> logger, TimeProvider time)
    : DisposeForwarding(inner), IRoutingVerifier
{
    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<RoutingVerificationReport>> VerifyAsync(RoutingVerificationRequest request, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.VerifyAsync(request, ct);
        var elapsedMs = time.GetElapsedTime(started).TotalMilliseconds;
        if (result.IsFailure)
        {
            var level = FailureLogLevels.For(result.Failure);
            logger.VerifyFailed(
                level, request.Type?.Name, key.Tenant?.Value, elapsedMs, result.Failure.Type.Code, result.Failure.Type.Name, result.Failure.Message);
        }
        else
        {
            var report = result.Value;
            logger.VerifySucceeded(
                report.Checks.Count, request.Type?.Name, report.Passed, report.Failed, report.Skipped, key.Tenant?.Value, elapsedMs);
        }

        return result;
    }
}
