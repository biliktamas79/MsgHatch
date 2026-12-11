using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Routing;
using MsgHatch.Domain.Traffic;

namespace MsgHatch.Subscriptions.Traffic;

/// <summary>
/// The company of a try for the traffic monitoring (D345): the id of a company target, the id of an address target, which
/// the subscription router gives the id of the owner company or an empty id (D352), and the company of a user target from
/// <see cref="UserProfile.Company"/> of the recipient directory of the tenant. It keeps the company of a user that the
/// directory found for <see cref="KeepTime"/>, and at most <see cref="MaxUsers"/> users, so a change of the company shows
/// after that time, and the memory does not grow with the users (C-13). A user that the directory does not find, and a
/// directory error, keep nothing, so the next closed second asks again. A directory error gives no company and one Warning.
/// </summary>
internal sealed class DirectoryTrafficScopeResolver(
    IServiceScopeFactory scopes, TimeProvider time, ILogger<DirectoryTrafficScopeResolver> logger) : ITrafficScopeResolver
{
    /// <summary>The time for which the resolver keeps the company of a user.</summary>
    public static readonly TimeSpan KeepTime = TimeSpan.FromMinutes(10);

    /// <summary>The most users whose company the resolver keeps.</summary>
    public const int MaxUsers = 10_000;

    // ponytail: at the limit the resolver forgets each user, and reads the active users again; an eviction of the oldest user if that matters
    private readonly ConcurrentDictionary<(TenantKey Tenant, string User), KnownCompany> _userCompanies = new();

    public async ValueTask<string?> CompanyOfAsync(TenantKey tenant, DeliveryTarget target, CancellationToken ct) => target.Kind switch
    {
        DeliveryTargetKind.Company => target.Id,
        DeliveryTargetKind.Addresses => target.Id.Length == 0 ? null : target.Id,
        DeliveryTargetKind.User => await UserCompanyAsync(tenant, target.Id, ct),
        _ => null,
    };

    private async ValueTask<string?> UserCompanyAsync(TenantKey tenant, string user, CancellationToken ct)
    {
        if (_userCompanies.TryGetValue((tenant, user), out var known) && known.KeptUntil > time.GetUtcNow())
        {
            return known.Company;
        }

        var id = UserId.Create(user);
        if (id.IsFailure)
        {
            return null;
        }

        var profiles = await ReadUserAsync(tenant, id.Value, ct);
        if (profiles is not [var profile, ..])
        {
            return null;
        }

        var company = profile.Company?.Value;
        Keep(tenant, user, company);
        return company;
    }

    private void Keep(TenantKey tenant, string user, string? company)
    {
        if (_userCompanies.Count >= MaxUsers)
        {
            _userCompanies.Clear();
        }

        _userCompanies[(tenant, user)] = new KnownCompany(company, time.GetUtcNow() + KeepTime);
    }

    /// <summary>Reads the profile of a user, or gives null for an error, which it logs. A host with no directory gives an empty list.</summary>
    private async ValueTask<IReadOnlyList<UserProfile>?> ReadUserAsync(TenantKey tenant, UserId user, CancellationToken ct)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            if (scope.ServiceProvider.GetKeyedService<IRecipientDirectory>(tenant) is not { } directory)
            {
                return [];
            }

            var profiles = await directory.GetUsersAsync([user], ct);
            if (!profiles.IsFailure)
            {
                return profiles.Value;
            }

            logger.TrafficCompanyLookupFailed(user.Value, tenant.Tenant?.Value, profiles.Failure.Type.Code, profiles.Failure.Type.Name, exception: null);
            return null;
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            logger.TrafficCompanyLookupFailed(user.Value, tenant.Tenant?.Value, FailureTypes.Exception.Code, FailureTypes.Exception.Name, exception);
            return null;
        }
    }

    private readonly record struct KnownCompany(string? Company, DateTimeOffset KeptUntil);
}
