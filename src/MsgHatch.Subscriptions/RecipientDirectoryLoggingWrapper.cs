using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Subscriptions;

/// <summary>
/// The logging wrapper of the recipient directory (section 4.15). It logs the tenant of its key, the company id of a call
/// (D37), and counts, and never a language or an address of a profile.
/// </summary>
internal sealed class RecipientDirectoryLoggingWrapper(
    IRecipientDirectory inner, TenantKey key, ILogger<RecipientDirectoryLoggingWrapper> logger, TimeProvider time)
    : IRecipientDirectory
{
    private string? Tenant => key.Tenant?.Value;

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<IReadOnlyList<UserProfile>>> GetUsersAsync(IReadOnlyList<UserId> users, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.GetUsersAsync(users, ct);
        var elapsedMs = time.GetElapsedTime(started).TotalMilliseconds;
        if (result.IsFailure)
        {
            var level = FailureLogLevels.For(result.Failure);
            logger.GetUsersFailed(
                level, users.Count, Tenant, elapsedMs, result.Failure.Type.Code,
                result.Failure.Type.Name, result.Failure.Message);
        }
        else
        {
            logger.GetUsersSucceeded(result.Value.Count, users.Count, Tenant, elapsedMs);
        }

        return result;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<IReadOnlyList<UserProfile>>> GetCompanyUsersAsync(CompanyId company, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.GetCompanyUsersAsync(company, ct);
        var elapsedMs = time.GetElapsedTime(started).TotalMilliseconds;
        if (result.IsFailure)
        {
            var level = FailureLogLevels.For(result.Failure);
            logger.GetCompanyUsersFailed(
                level, company.Value, Tenant, elapsedMs, result.Failure.Type.Code, result.Failure.Type.Name, result.Failure.Message);
        }
        else
        {
            logger.GetCompanyUsersSucceeded(result.Value.Count, company.Value, Tenant, elapsedMs);
        }

        return result;
    }

    /// <summary>Logs the count of the companies, and the company id of a read of one company (section 4.16).</summary>
    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<IReadOnlyList<CompanyProfile>>> GetCompaniesAsync(IReadOnlyList<CompanyId> companies, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.GetCompaniesAsync(companies, ct);
        var elapsedMs = time.GetElapsedTime(started).TotalMilliseconds;
        var companyId = companies.Count == 1 ? companies[0].Value : null;
        if (result.IsFailure)
        {
            var level = FailureLogLevels.For(result.Failure);
            logger.GetCompaniesFailed(
                level, companies.Count, companyId, Tenant, elapsedMs, result.Failure.Type.Code, result.Failure.Type.Name, result.Failure.Message);
        }
        else
        {
            logger.GetCompaniesSucceeded(result.Value.Count, companies.Count, companyId, Tenant, elapsedMs);
        }

        return result;
    }
}
