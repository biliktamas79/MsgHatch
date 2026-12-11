using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;

namespace MsgHatch.Domain.Persistence;

/// <summary>
/// The stateless rules of a tenant entry (D391, D394), with the lengths of the registry entries (D171). A rule that fails
/// gives <see cref="FailureTypes.ValidationFailed"/>. The rules need no store, so a client runs them before a call (D234).
/// </summary>
public static class TenantEntryRules
{
    private const int _maxDisplayNameLength = 200;
    private const int _maxDescriptionLength = 2000;
    private const int _maxLimit = 500;

    /// <summary>
    /// Checks the tenant, which is not <c>default(TenantId)</c> (D385), the display name, which is null or has 1 to 200
    /// characters that are not only white space, the description, which is null or has 1 to 2,000 such characters, and the
    /// revision, which is 0 or more.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <returns>Null for a valid entry, or the error of the first rule that fails.</returns>
    /// <exception cref="ArgumentNullException">The entry is null.</exception>
    public static Failure? Check(TenantEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return Check(entry.Tenant)
            ?? CheckText(entry.DisplayName, nameof(TenantEntry.DisplayName), _maxDisplayNameLength)
            ?? CheckText(entry.Description, nameof(TenantEntry.Description), _maxDescriptionLength)
            ?? (entry.Revision < 0 ? Invalid($"Revision must be the expected revision, 0 or more. It is {entry.Revision}.") : null);
    }

    /// <summary>Checks that a tenant id is not <c>default(TenantId)</c> (D385).</summary>
    /// <param name="tenant">The tenant.</param>
    /// <returns>Null for a valid id, or <see cref="FailureTypes.ValidationFailed"/>.</returns>
    public static Failure? Check(TenantId tenant) =>
        tenant.Value is null ? Invalid("The tenant must not be default(TenantId) (D385). Make the id with TenantId.Create.") : null;

    /// <summary>
    /// Checks a query of the tenants: the limit is 1 to 500, and the cursor is null or not <c>default(TenantId)</c> (D377,
    /// D385).
    /// </summary>
    /// <param name="query">The query.</param>
    /// <returns>Null for a valid query, or the error of the first rule that fails.</returns>
    /// <exception cref="ArgumentNullException">The query is null.</exception>
    public static Failure? Check(TenantQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return query.Limit is < 1 or > _maxLimit ? Invalid($"The limit must be 1 to {_maxLimit}. It is {query.Limit}.")
            : query.After is { Value: null } ? Invalid("After must be null or a tenant id that is not default(TenantId) (D385). Make the id with TenantId.Create.")
            : null;
    }

    /// <summary>
    /// Checks a change of the tenants: the tenants belong to the whole system, so only the commands of
    /// <see cref="TenantKey.None"/> change them (D394).
    /// </summary>
    /// <param name="key">The tenant key of the commands.</param>
    /// <returns>Null for <see cref="TenantKey.None"/>, or <see cref="FailureTypes.Rejected"/>.</returns>
    public static Failure? CheckChange(TenantKey key) =>
        key.Tenant is { } tenant
            ? new Failure(FailureTypes.Rejected, $"The tenants belong to the whole system, so only the commands of TenantKey.None change them (D394). These commands have the tenant {tenant.Value}.")
            : null;

    private static Failure? CheckText(string? text, string name, int maxLength) =>
        text is null ? null
        : string.IsNullOrWhiteSpace(text) ? Invalid($"{name} must be null or have a character that is not white space. It has only white space.")
        : text.Length > maxLength ? Invalid($"{name} must have at most {maxLength} characters. It has {text.Length}.")
        : null;

    private static Failure Invalid(string message) => new(FailureTypes.ValidationFailed, message);
}
