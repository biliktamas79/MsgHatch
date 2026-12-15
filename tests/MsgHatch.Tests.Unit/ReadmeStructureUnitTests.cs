using MsgHatch.Tests.Shared;

namespace MsgHatch.Tests.Unit;

/// <summary>The README of each project under <c>src</c> has one structure, and no decision id or review id.</summary>
public sealed class ReadmeStructureUnitTests
{
    public static TheoryData<string> Readmes => [.. ReadmeCheck.SourceReadmeNames()];

    [Theory]
    [MemberData(nameof(Readmes))]
    public void Readme_OfAProject_HasNoDecisionOrReviewIdAndTheStructureOfItsKind(string project) =>
        Assert.Empty(ReadmeCheck.FindStructureFailures(ReadmeCheck.ReadSourceReadme(project), ReadmeCheck.IsPackage(project)));
}
