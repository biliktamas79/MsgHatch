namespace MsgHatch;

/// <summary>
/// The texts of the enum values of the contracts on the admin pages (D549). A value that its enum does not define, for
/// example the value -1 of an unknown name in a response, shows as <see cref="Unknown"/>. The admin UI packages compile this
/// file.
/// </summary>
internal static class EnumTexts
{
    /// <summary>The text of a value that its enum does not define.</summary>
    public const string Unknown = "Unknown";

    /// <summary>Gives the name of a value, or <see cref="Unknown"/> for a value that its enum does not define.</summary>
    public static string TextOf<TEnum>(TEnum value)
        where TEnum : struct, Enum => IsUnknown(value) ? Unknown : value.ToString();

    /// <summary>Tells whether its enum does not define a value.</summary>
    public static bool IsUnknown<TEnum>(TEnum value)
        where TEnum : struct, Enum => !Enum.IsDefined(value);
}
