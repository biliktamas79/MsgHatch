using System.Buffers;
using System.Globalization;
using System.Security.Cryptography;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;

namespace MsgHatch;

/// <summary>
/// The key of an attachment file (D605): <c>{yyyy-MM-dd}/{tenant folder}/{sha256}</c>, with the UTC day of the received
/// message, <c>no-tenant</c> or <c>tenants/{tenant name}</c> with the escape of <see cref="FileNames"/>, and the SHA-256
/// of the content in small hex letters. A read accepts only this pattern, with each segment checked, so a changed row
/// cannot point outside the root of a store. Each package with an attachment store compiles this file.
/// </summary>
internal static class AttachmentKeys
{
    public const string DayFormat = "yyyy-MM-dd";

    private const string _noTenant = "no-tenant";

    private const string _tenants = "tenants";

    private const int _hashLength = 64;

    private static readonly SearchValues<char> _lowerHex = SearchValues.Create("0123456789abcdef");

    private static readonly SearchValues<char> _escapedName = SearchValues.Create("abcdefghijklmnopqrstuvwxyz0123456789-_~%^");

    /// <summary>The key of a content, saved for a received message of a day and a tenant.</summary>
    public static string KeyOf(DateTime createdAtUtc, TenantId? tenant, ReadOnlySpan<byte> content) =>
        $"{DayOf(createdAtUtc)}/{TenantFolderOf(tenant)}/{Convert.ToHexStringLower(SHA256.HashData(content))}";

    /// <summary>True for a key of the pattern of D605.</summary>
    public static bool IsValid(string? key)
    {
        if (key is null)
        {
            return false;
        }

        var segments = key.Split('/');
        return segments switch
        {
            [var day, _noTenant, var hash] => IsDay(day) && IsHash(hash),
            [var day, _tenants, var tenant, var hash] => IsDay(day) && IsEscapedName(tenant) && IsHash(hash),
            _ => false,
        };
    }

    /// <summary>The start of the UTC day of a day folder name, or null for another name.</summary>
    public static DateTime? DayStartOf(string name) =>
        name.Length == DayFormat.Length
        && DateTime.TryParseExact(
            name, DayFormat, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var day)
            ? day
            : null;

    /// <summary>True when a day ends at or before the cutoff, so a purge deletes its files (D608).</summary>
    public static bool EndsAtOrBefore(DateTime dayStartUtc, DateTime cutoffUtc) => dayStartUtc.AddDays(1) <= cutoffUtc;

    /// <summary>The error of a key of another pattern. It does not name the key, because the key can come from a changed row.</summary>
    public static Failure KeyError() => new(
        FailureTypes.ValidationFailed,
        "An attachment key must have the pattern {yyyy-MM-dd}/no-tenant/{sha256} or {yyyy-MM-dd}/tenants/{tenant folder}/{sha256}, with the SHA-256 in 64 small hex letters. The key has another pattern.");

    /// <summary>The error of a key with no file, for example a file that a purge deleted.</summary>
    public static Failure NotFoundError(string key) => new(FailureTypes.NotFound, $"The attachment store has no file with the key {key}.");

    private static string DayOf(DateTime createdAtUtc) => createdAtUtc.ToString(DayFormat, CultureInfo.InvariantCulture);

    private static string TenantFolderOf(TenantId? tenant) => tenant is { } value ? $"{_tenants}/{FileNames.Escape(value.Value)}" : _noTenant;

    private static bool IsDay(string segment) => DayStartOf(segment) is not null;

    private static bool IsHash(string segment) => segment.Length == _hashLength && !segment.AsSpan().ContainsAnyExcept(_lowerHex);

    private static bool IsEscapedName(string segment) => segment.Length > 0 && !segment.AsSpan().ContainsAnyExcept(_escapedName);
}
