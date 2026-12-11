using System.ComponentModel.DataAnnotations;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Domain.Persistence;

/// <summary>The tenants of the configuration, which <c>UseConfiguredTenants</c> selects as the tenant source (D392).</summary>
public sealed class ConfiguredTenantOptions : IValidatableObject
{
    /// <summary>
    /// The key of the section under the root of <c>AddMsgHatch</c> (D329): <c>{root}:Tenants</c>, by default
    /// <c>MsgHatch:Tenants</c>.
    /// </summary>
    public const string SectionKey = "Tenants";

    /// <summary>
    /// The ids of the tenants, in the order of the turns of the dispatch composites. Each id is a valid
    /// <see cref="TenantId"/>, and is in the list one time with the ordinal comparison. An empty list is valid.
    /// </summary>
    public IList<string> Ids { get; } = [];

    /// <inheritdoc />
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        var firstIndexOf = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var index = 0; index < Ids.Count; index++)
        {
            var id = TenantId.Create(Ids[index]);
            if (id.IsFailure)
            {
                yield return new ValidationResult(
                    $"Ids must have only valid tenant ids. The id at the index {index} breaks this rule: {id.Failure!.Message}", [nameof(Ids)]);
            }
            else if (!firstIndexOf.TryAdd(id.Value.Value, index))
            {
                yield return new ValidationResult(
                    $"Ids must have each tenant id one time, with the ordinal comparison. The id at the index {index} is also at the index {firstIndexOf[id.Value.Value]}.",
                    [nameof(Ids)]);
            }
        }
    }
}
