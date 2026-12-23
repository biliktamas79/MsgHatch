using System.Buffers;
using System.Globalization;
using System.Security.Cryptography;
using MsgHatch.Domain.Attachments;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;

namespace MsgHatch;

/// <summary>
/// The key of an attachment file (D605): <c>{yyyy-MM-dd}/{tenant folder}/{sha256}</c>, with the UTC day of the received
/// message, <c>no-tenant</c> or <c>tenants/{tenant name}</c> with the escape of <see cref="FileNames"/>, and the SHA-256
/// of the content in small hex letters. The key of a static version (D615) is
/// <c>static/{store}/{company folder?}/{language}.{name}/{n}</c>, with <c>shared</c> or <c>tenants/{tenant name}</c> as the
/// store. A read accepts only these patterns, with each segment checked, so a changed row cannot point outside the root of
/// a store. Each package with an attachment store compiles this file.
/// </summary>
internal static class AttachmentKeys
{
    public const string DayFormat = "yyyy-MM-dd";

    private const string _noTenant = "no-tenant";

    private const string _tenants = "tenants";

    private const string _static = "static";

    private const string _shared = "shared";

    private const int _hashLength = 64;

    private const int _maxVersionLength = 9;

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
            [_static, _shared, var source, var version] => IsSource(source) && IsVersion(version),
            [_static, _shared, var company, var source, var version] => IsEscapedName(company) && IsSource(source) && IsVersion(version),
            [_static, _tenants, var tenant, var source, var version] => IsEscapedName(tenant) && IsSource(source) && IsVersion(version),
            [_static, _tenants, var tenant, var company, var source, var version] =>
                IsEscapedName(tenant) && IsEscapedName(company) && IsSource(source) && IsVersion(version),
            _ => false,
        };
    }

    /// <summary>
    /// The folder <c>static/{store}/{company folder?}/{language}.{name}</c> of the versions of a source (D615), or null for a
    /// source with an empty language, an empty company, or a name that breaks the rule of the static files.
    /// </summary>
    public static string? StaticFolderOf(AttachmentSource source) =>
        string.IsNullOrEmpty(source.Language) || source.Company is { Length: 0 } || !StaticFileNames.IsValid(source.Name)
            ? null
            : $"{_static}/{StoreFolderOf(source.Tenant)}/{CompanyFolderOf(source.Company)}{FileNames.Escape(source.Language)}.{source.Name}";

    /// <summary>The key of a version of the folder of a source.</summary>
    public static string StaticKeyOf(string folder, int version) => $"{folder}/{version.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>The number of the file name of a version: ASCII digits that start with 1 to 9, or null for another name, for example <c>03</c>.</summary>
    public static int? VersionOf(string name) =>
        name.Length is > 0 and <= _maxVersionLength && name[0] != '0' && !name.AsSpan().ContainsAnyExceptInRange('0', '9')
            ? int.Parse(name, CultureInfo.InvariantCulture)
            : null;

    /// <summary>The error of a source of a static file that breaks a rule. It does not name the file, because a list of the templates can render a payload value into a name.</summary>
    public static Failure SourceError() => new(
        FailureTypes.ValidationFailed,
        "A static attachment source must have a language that is not empty, a company that is null or not empty, and a name of small ASCII letters, digits, -, and _, with one . before an extension of small ASCII letters and digits. The source breaks this rule.");

    /// <summary>The start of the UTC day of a day folder name, or null for another name.</summary>
    public static DateTime? DayStartOf(string name) =>
        name.Length == DayFormat.Length
        && DateTime.TryParseExact(
            name, DayFormat, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var day)
            ? day
            : null;

    /// <summary>True when a day ends at or before the cutoff, so a purge deletes its files (D608).</summary>
    public static bool EndsAtOrBefore(DateTime dayStartUtc, DateTime cutoffUtc) => cutoffUtc - dayStartUtc >= TimeSpan.FromDays(1);

    /// <summary>The error of a key of another pattern. It does not name the key, because the key can come from a changed row.</summary>
    public static Failure KeyError() => new(
        FailureTypes.ValidationFailed,
        "An attachment key must have the pattern {yyyy-MM-dd}/no-tenant/{sha256}, {yyyy-MM-dd}/tenants/{tenant folder}/{sha256}, or static/{store}/{company folder?}/{language}.{name}/{version}, with the SHA-256 in 64 small hex letters and the version as a number from 1 with no 0 in front. The key has another pattern.");

    /// <summary>The error of a key with no file, for example a file that a purge deleted.</summary>
    public static Failure NotFoundError(string key) => new(FailureTypes.NotFound, $"The attachment store has no file with the key {key}.");

    private static string DayOf(DateTime createdAtUtc) => createdAtUtc.ToString(DayFormat, CultureInfo.InvariantCulture);

    private static string TenantFolderOf(TenantId? tenant) => tenant is { } value ? $"{_tenants}/{FileNames.Escape(value.Value)}" : _noTenant;

    private static string StoreFolderOf(TenantId? tenant) => tenant is { } value ? $"{_tenants}/{FileNames.Escape(value.Value)}" : _shared;

    private static string CompanyFolderOf(string? company) => company is null ? string.Empty : $"{FileNames.Escape(company)}/";

    private static bool IsSource(string segment) =>
        segment.IndexOf('.', StringComparison.Ordinal) is > 0 and var dot && IsEscapedName(segment[..dot]) && StaticFileNames.IsValid(segment[(dot + 1)..]);

    private static bool IsVersion(string segment) => VersionOf(segment) is not null;

    private static bool IsDay(string segment) => DayStartOf(segment) is not null;

    private static bool IsHash(string segment) => segment.Length == _hashLength && !segment.AsSpan().ContainsAnyExcept(_lowerHex);

    /// <summary>True for a name of <see cref="FileNames.Escape"/>, whose only capital letter is the <c>E</c> of <c>%2E</c>, the escape of a dot.</summary>
    private static bool IsEscapedName(string segment) =>
        segment.Length > 0 && !segment.Replace("%2E", string.Empty, StringComparison.Ordinal).AsSpan().ContainsAnyExcept(_escapedName);
}
