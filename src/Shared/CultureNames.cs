using System.Globalization;

namespace MsgHatch;

/// <summary>
/// The one rule of a known language (D576): the name has no underscore, and is the name of a predefined culture,
/// spelled as the culture spells it. .NET finds a culture with no regard to case, but the stores and the template
/// selector compare a language ordinally, so <c>HU</c> and <c>hu-hu</c> are not known. In ICU mode, .NET also finds
/// the form of ICU <c>en_US</c>, and names its culture <c>en_us</c>, so the rule refuses an underscore.
/// <c>MsgHatch</c>, <c>MsgHatch.Subscriptions</c>, <c>MsgHatch.Templates</c>, and <c>MsgHatch.Channels.Email</c>
/// compile this file.
/// </summary>
internal static class CultureNames
{
    /// <summary>
    /// Gives true when the name is not empty, has no underscore, and equals the name of its predefined culture with an
    /// ordinal comparison.
    /// </summary>
    public static bool IsKnown(string name) => CultureOf(name) is not null;

    /// <summary>
    /// Gives the predefined culture of a known language, or null when the name is empty, has an underscore, or does not
    /// equal the name of its culture with an ordinal comparison. The empty name is the name of the invariant culture,
    /// which no template has. It looks the culture up one time.
    /// </summary>
    public static CultureInfo? CultureOf(string name)
        => name.Length > 0 && !name.Contains('_') && Look(name) is { } culture && culture.Name == name ? culture : null;

    /// <summary>
    /// Gives the name of the predefined culture when it differs from the name only in its spelling, or null when the
    /// name is exact or is not a culture. It looks the culture up one time, with each underscore of the name as a
    /// hyphen, so <c>en_US</c> gives <c>en-US</c>.
    /// </summary>
    public static string? OtherSpellingOf(string name) =>
        Look(name.Replace('_', '-')) is { } culture && !string.Equals(culture.Name, name, StringComparison.Ordinal) ? culture.Name : null;

    private static CultureInfo? Look(string name)
    {
        try
        {
            return CultureInfo.GetCultureInfo(name, predefinedOnly: true);
        }
        catch (CultureNotFoundException)
        {
            return null;
        }
    }
}
