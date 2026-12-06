using System.Globalization;

namespace MsgHatch.Tests.Shared;

/// <summary>
/// The culture of the thread for a test of a text that must have the invariant culture: the call runs in the given culture,
/// and the culture of before comes back after the call.
/// </summary>
internal static class TestCultures
{
    /// <summary>A culture whose minus sign is U+2212, so a negative number in this culture differs from the invariant text.</summary>
    public static CultureInfo WithAnotherMinusSign() => new(string.Empty) { NumberFormat = { NegativeSign = "−" } };

    public static T WithCurrentCulture<T>(CultureInfo culture, Func<T> action)
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = culture;
        try
        {
            return action();
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }
}
