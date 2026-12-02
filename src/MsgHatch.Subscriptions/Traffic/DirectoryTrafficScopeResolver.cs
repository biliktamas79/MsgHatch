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
/// <see cref="UserProfile.Company"/> of the recipient directory of the tenant. It reads each user one time, so the
/// directory gets one call for each user in the life of the process. A directory error gives no company and one
/// Warning, and the next closed second asks again.
/// </summary>
internal sealed class DirectoryTrafficScopeResolver(IServiceScopeFactory scopes, ILogger<DirectoryTrafficScopeResolver> logger) : ITrafficScopeResolver
{
    // ponytail: the company of each user stays in memory for the life of the process; drop the entry when a user changes its company if that matters
    private readonly ConcurrentDictionary<(TenantKey Tenant, string User), string?> _userCompanies = new();

    public async ValueTask<string?> CompanyOfAsync(TenantKey tenant, DeliveryTarget target, CancellationToken ct) => target.Kind switch
    {
        DeliveryTargetKind.Company => target.Id,
        DeliveryTargetKind.Addresses => target.Id.Length == 0 ? null : target.Id,
        DeliveryTargetKind.User => await UserCompanyAsync(tenant, target.Id, ct),
        _ => null,
    };

    private async ValueTask<string?> UserCompanyAsync(TenantKey tenant, string user, CancellationToken ct)
    {
        if (_userCompanies.TryGetValue((tenant, user), out var known))
        {
            return known;
        }

        var id = UserId.Create(user);
        if (id.IsError)
        {
            return null;
        }

        var profiles = await ReadUserAsync(tenant, id.Value, ct);
        if (profiles is null)
        {
            return null;
        }

        var company = profiles.Count > 0 ? profiles[0].Company?.Value : null;
        _userCompanies[(tenant, user)] = company;
        return company;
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
            if (!profiles.IsError)
            {
                return profiles.Value;
            }

            logger.TrafficCompanyLookupFailed(tenant.Tenant?.Value, profiles.Error.Type.Code, profiles.Error.Type.Name, exception: null);
            return null;
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            logger.TrafficCompanyLookupFailed(tenant.Tenant?.Value, Errors.Exception.Code, Errors.Exception.Name, exception);
            return null;
        }
    }
}
