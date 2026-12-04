using System.ComponentModel.DataAnnotations;
using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Options;

namespace MsgHatch.Domain.Caching;

/// <summary>The settings of the cache of the stored tenants (D412).</summary>
public sealed class TenantCacheOptions
{
    /// <summary>
    /// The key of the section under the root of <c>AddMsgHatch</c> (D329): <c>{root}:TenantCache</c>, by default
    /// <c>MsgHatch:TenantCache</c>.
    /// </summary>
    public const string SectionKey = "TenantCache";

    /// <summary>
    /// The time that the cache keeps the list of the tenants, from 1 second to 1 hour. The default is 30 seconds. A change
    /// in another process with no shared cache counts after it.
    /// </summary>
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "The source-generated validator checks this rule with its own copy of the attribute, with no reflection.")]
    [Range(typeof(TimeSpan), "00:00:01", "01:00:00", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true)]
    public TimeSpan Expiration { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>The start of the cache key, so that the entry does not collide with other entries of a shared cache.</summary>
    [Required]
    [RegularExpression("^[A-Za-z0-9:_-]+$")]
    public string KeyPrefix { get; set; } = "msghatch:tenants";
}

/// <summary>The source-generated validator of <see cref="TenantCacheOptions"/> (D64).</summary>
[OptionsValidator]
internal sealed partial class TenantCacheOptionsValidator : IValidateOptions<TenantCacheOptions>;
