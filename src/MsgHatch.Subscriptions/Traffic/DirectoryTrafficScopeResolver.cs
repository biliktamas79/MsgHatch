using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Routing;
using MsgHatch.Domain.Traffic;

namespace MsgHatch.Subscriptions.Traffic;

/// <summary>
/// The companies of the tries for the traffic monitoring (D345, D555): the id of a company target, the id of an address
/// target, which the subscription router gives the id of the owner company or an empty id (D352), and the company of a
/// user target from <see cref="UserProfile.Company"/> of the recipient directory of the tenant. It reads the users of the
/// targets of one call that it does not keep with one <see cref="IRecipientDirectory.GetUsersAsync"/>. It keeps the
/// company of a user that the directory found for <see cref="KeepTime"/>, and at most <see cref="MaxUsers"/> users, so a
/// change of the company shows after that time, and the memory does not grow with the users (C-13). A user that the
/// directory does not find, and a directory error, keep nothing, so the next closed second asks again. A directory error
/// gives no company for the users of the call and one Warning.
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

    public async ValueTask<IReadOnlyList<string?>> CompaniesOfAsync(TenantKey tenant, IReadOnlyList<DeliveryTarget> targets, CancellationToken ct)
    {
        var companies = new string?[targets.Count];
        List<UserId> toRead = [];
        HashSet<string> asked = new(StringComparer.Ordinal);
        for (var index = 0; index < targets.Count; index++)
        {
            var target = targets[index];
            if (target.Kind != DeliveryTargetKind.User)
            {
                companies[index] = OwnCompanyOf(target);
            }
            else if (TryKept(tenant, target.Id, out var kept))
            {
                companies[index] = kept;
            }
            else if (asked.Add(target.Id) && UserId.Create(target.Id) is { IsFailure: false } user)
            {
                toRead.Add(user.Value);
            }
        }

        if (toRead.Count > 0 && await ReadUsersAsync(tenant, toRead, ct) is { } read)
        {
            AddReadCompanies(tenant, targets, companies, read);
        }

        return companies;
    }

    /// <summary>The id of a company target, and the id of an address target of a company. A tenant target has no company.</summary>
    private static string? OwnCompanyOf(DeliveryTarget target) => target.Kind switch
    {
        DeliveryTargetKind.Company => target.Id,
        DeliveryTargetKind.Addresses => target.Id.Length == 0 ? null : target.Id,
        _ => null,
    };

    private bool TryKept(TenantKey tenant, string user, out string? company)
    {
        var kept = _userCompanies.TryGetValue((tenant, user), out var known) && known.KeptUntil > time.GetUtcNow();
        company = kept ? known.Company : null;
        return kept;
    }

    /// <summary>Keeps the company of each user that the directory found, and gives it to each target of that user.</summary>
    private void AddReadCompanies(TenantKey tenant, IReadOnlyList<DeliveryTarget> targets, string?[] companies, IReadOnlyList<UserProfile> read)
    {
        var byUser = new Dictionary<string, string?>(read.Count, StringComparer.Ordinal);
        foreach (var profile in read)
        {
            var company = profile.Company?.Value;
            byUser[profile.Id.Value] = company;
            Keep(tenant, profile.Id.Value, company);
        }

        for (var index = 0; index < targets.Count; index++)
        {
            if (targets[index].Kind == DeliveryTargetKind.User && byUser.TryGetValue(targets[index].Id, out var company))
            {
                companies[index] = company;
            }
        }
    }

    private void Keep(TenantKey tenant, string user, string? company)
    {
        if (_userCompanies.Count >= MaxUsers)
        {
            _userCompanies.Clear();
        }

        _userCompanies[(tenant, user)] = new KnownCompany(company, time.GetUtcNow() + KeepTime);
    }

    /// <summary>Reads the profiles of the users, or gives null for an error, which it logs. A host with no directory gives an empty list.</summary>
    private async ValueTask<IReadOnlyList<UserProfile>?> ReadUsersAsync(TenantKey tenant, List<UserId> users, CancellationToken ct)
    {
        var userId = users.Count == 1 ? users[0].Value : null;
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            if (scope.ServiceProvider.GetKeyedService<IRecipientDirectory>(tenant) is not { } directory)
            {
                return [];
            }

            var profiles = await directory.GetUsersAsync(users, ct);
            if (!profiles.IsFailure)
            {
                return profiles.Value;
            }

            logger.TrafficCompanyLookupFailed(users.Count, userId, tenant.Tenant?.Value, profiles.Failure.Type.Code, profiles.Failure.Type.Name, exception: null);
            return null;
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            logger.TrafficCompanyLookupFailed(users.Count, userId, tenant.Tenant?.Value, FailureTypes.Exception.Code, FailureTypes.Exception.Name, exception);
            return null;
        }
    }

    private readonly record struct KnownCompany(string? Company, DateTimeOffset KeptUntil);
}
