namespace MsgHatch;

/// <summary>
/// The texts of <c>RequiresUnreferencedCode</c> and <c>RequiresDynamicCode</c> of the setup methods of the packages that a
/// dependency blocks from AOT (D400). Each text names the dependency and the cause. The 4 EF Core store packages, the
/// MongoDB store package, and the Liquid package compile this file. The 5 subscription stores read it through the internals
/// of their base package.
/// </summary>
internal static class NotTrimSafe
{
    public const string EntityFrameworkCore = "EF Core is not trim-safe, so the EF Core stores of MsgHatch do not support trimming or native AOT (D400).";

    public const string MongoDb = "The MongoDB driver is not trim-safe, so the MongoDB stores of MsgHatch do not support trimming or native AOT (D400).";

    public const string Fluid = "The Liquid engine Fluid is not trim-safe, so the Liquid templates of MsgHatch do not support trimming or native AOT (D400).";
}
