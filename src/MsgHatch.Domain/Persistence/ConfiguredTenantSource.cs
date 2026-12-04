using Microsoft.Extensions.Options;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Domain.Persistence;

/// <summary>
/// The tenant source of the configuration (D392), which <c>UseConfiguredTenants</c> selects. It gives the ids in the order
/// of the configuration, and makes its list and its set again when the options change, so a reload of the configuration
/// needs no restart. A reload with ids that are not valid gives <see cref="Errors.ValidationFailed"/> until a valid reload.
/// </summary>
internal sealed class ConfiguredTenantSource(IOptionsMonitor<ConfiguredTenantOptions> options) : ITenantSource
{
    private Snapshot? _snapshot;

    public ValueTask<ErrorOr<IReadOnlyList<TenantId>>> GetTenantsAsync(CancellationToken ct)
    {
        var snapshot = Current();
        return ValueTask.FromResult(
            snapshot.IsError ? ErrorOr<IReadOnlyList<TenantId>>.ForError(snapshot.Error!) : ErrorOr<IReadOnlyList<TenantId>>.ForValue(snapshot.Value.Ids));
    }

    public ValueTask<ErrorOr<bool>> ContainsAsync(TenantId tenant, CancellationToken ct)
    {
        var snapshot = Current();
        return ValueTask.FromResult(snapshot.IsError ? ErrorOr<bool>.ForError(snapshot.Error!) : ErrorOr<bool>.ForValue(snapshot.Value.Set.Contains(tenant)));
    }

    private ErrorOr<Snapshot> Current()
    {
        ConfiguredTenantOptions current;
        try
        {
            current = options.CurrentValue;
        }
        catch (OptionsValidationException exception)
        {
            return new Error(Errors.ValidationFailed, $"The configured tenants are not valid, so the tenant source has no list (D392). {exception.Message}");
        }

        var snapshot = Volatile.Read(ref _snapshot);
        if (snapshot is null || !ReferenceEquals(snapshot.Options, current))
        {
            snapshot = Snapshot.Of(current);
            Volatile.Write(ref _snapshot, snapshot);
        }

        return snapshot;
    }

    private sealed record Snapshot(ConfiguredTenantOptions Options, IReadOnlyList<TenantId> Ids, HashSet<TenantId> Set)
    {
        public static Snapshot Of(ConfiguredTenantOptions options)
        {
            TenantId[] ids = [.. options.Ids.Select(static id => new TenantId(id))];
            return new Snapshot(options, ids, [.. ids]);
        }
    }
}
