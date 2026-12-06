namespace MsgHatch.Tests.Shared;

/// <summary>
/// The rows of the escape of the Windows device names in the file names (D481, D493): each id of the 24 names and its
/// escaped name, and 5 ids that keep the name of before. The test projects of the packages that compile
/// <c>src/Shared/FileNames.cs</c> compile this file.
/// </summary>
internal static class DeviceNameRows
{
    public static TheoryData<string, string> EscapedNames => new()
    {
        { "con", "%63on" },
        { "prn", "%70rn" },
        { "aux", "%61ux" },
        { "nul", "%6^eul" },
        { "com0", "%63om0" },
        { "com1", "%63om1" },
        { "com2", "%63om2" },
        { "com3", "%63om3" },
        { "com4", "%63om4" },
        { "com5", "%63om5" },
        { "com6", "%63om6" },
        { "com7", "%63om7" },
        { "com8", "%63om8" },
        { "com9", "%63om9" },
        { "lpt0", "%6^cpt0" },
        { "lpt1", "%6^cpt1" },
        { "lpt2", "%6^cpt2" },
        { "lpt3", "%6^cpt3" },
        { "lpt4", "%6^cpt4" },
        { "lpt5", "%6^cpt5" },
        { "lpt6", "%6^cpt6" },
        { "lpt7", "%6^cpt7" },
        { "lpt8", "%6^cpt8" },
        { "lpt9", "%6^cpt9" },
        { "CON", "^c^o^n" },
        { "con.x", "con%2Ex" },
        { "console", "console" },
        { "com10", "com10" },
        { "%63on", "%2563on" },
    };

    /// <summary>The 24 device names, for a test that reads a name back into its id.</summary>
    public static TheoryData<string> DeviceNames => new()
    {
        "con", "prn", "aux", "nul",
        "com0", "com1", "com2", "com3", "com4", "com5", "com6", "com7", "com8", "com9",
        "lpt0", "lpt1", "lpt2", "lpt3", "lpt4", "lpt5", "lpt6", "lpt7", "lpt8", "lpt9",
    };
}
