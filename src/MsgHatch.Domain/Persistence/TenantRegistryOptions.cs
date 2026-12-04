using System.ComponentModel.DataAnnotations;
using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Options;

namespace MsgHatch.Domain.Persistence;

/// <summary>The settings of the cache of the stored tenants of <c>UseStoredTenants</c> (D412).</summary>
public sealed class TenantRegistryOptions
{
    /// <summary>
    /// The key of the section under the root of <c>AddMsgHatch</c> (D329): <c>{root}:TenantRegistry</c>, by default
    /// <c>MsgHatch:TenantRegistry</c>.
    /// </summary>
    public const string SectionKey = "TenantRegistry";

    /// <summary>
    /// The age after which the cache reads the list of the tenants again, from 1 second to 1 hour. The default is 30 seconds.
    /// A delete of another process is visible after it. A new tenant counts at once, because a tenant that the cache does not
    /// have makes a lookup in the store.
    /// </summary>
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "The source-generated validator checks this rule with its own copy of the attribute, with no reflection.")]
    [Range(typeof(TimeSpan), "00:00:01", "01:00:00", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true)]
    public TimeSpan RefreshInterval { get; set; } = TimeSpan.FromSeconds(30);
}

/// <summary>The source-generated validator of <see cref="TenantRegistryOptions"/> (D64).</summary>
[OptionsValidator]
internal sealed partial class TenantRegistryOptionsValidator : IValidateOptions<TenantRegistryOptions>;
