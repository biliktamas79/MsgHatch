using System.Reflection;
using MsgHatch.Domain.Failures;
using MsgHatch.Templates;
using MsgHatch.Templates.Tests.Unit.Contracts;
using MsgHatch.Templates.Tests.Unit.TestTypes;
using NSubstitute;

namespace MsgHatch.Templates.Tests.Unit;

public sealed class EmbeddedResourceTemplateStoreUnitTests()
    : TemplateStoreTestsBase<EmbeddedResourceTemplateStore>(
        new EmbeddedResourceTemplateStore(typeof(EmbeddedResourceTemplateStoreUnitTests).Assembly, EmbeddedTemplateFiles.Prefix),
        new EmbeddedTemplateFiles())
{
    public static TheoryData<string, Assembly?, string?> ConstructorRows => new()
    {
        { "no assembly", null, "Prefix" },
        { "a null prefix", typeof(EmbeddedResourceTemplateStoreUnitTests).Assembly, null },
        { "an empty prefix", typeof(EmbeddedResourceTemplateStoreUnitTests).Assembly, "" },
        { "a prefix of only spaces", typeof(EmbeddedResourceTemplateStoreUnitTests).Assembly, " " },
    };

    [Fact]
    public async Task FindAsync_ScopeWithADash_GivesNullBecauseMsBuildChangesTheDashInTheResourceName()
    {
        // Act
        var result = await Store.FindAsync(ALookup(scope: "acme-1"), Ct);

        // Assert
        Assert.Null(result.Value);
    }

    [Fact]
    public async Task FindAsync_EmbeddedTemplate_HasTheAssemblyAndTheResourceNameAsItsIdAndTheVersion0()
    {
        // Arrange
        var lookup = ALookup();

        // Act
        var result = await Store.FindAsync(lookup, Ct);

        // Assert
        Assert.Equal(
            new TemplateKey("MsgHatch.Templates.Tests.Unit:MsgHatch.Templates.Tests.Unit.TemplateFiles.TestEvent.en.subject.txt", 0),
            result.Value?.Key);
    }

    [Fact]
    public void RenderVersion_VersionOfAnEmbeddedTemplate_GivesBuiltIn()
    {
        // Act
        var text = new EmbeddedResourceTemplateStore(typeof(EmbeddedResourceTemplateStoreUnitTests).Assembly, "Prefix").RenderVersion(0);

        // Assert
        Assert.Equal("Built in", text);
    }

    [Fact]
    public async Task FindAsync_ResourceThatCannotBeRead_GivesUnavailable()
    {
        // Arrange
        var assembly = Substitute.For<Assembly>();
        assembly.GetManifestResourceNames().Returns(["Prefix.TestEvent.en.subject.txt"]);
        assembly.GetManifestResourceStream(Arg.Any<string>()).Returns(static _ => throw new IOException("The resource is locked."));
        var store = new EmbeddedResourceTemplateStore(assembly, "Prefix");

        // Act
        var result = await store.FindAsync(ALookup(), Ct);

        // Assert
        Assert.Equal(FailureTypes.Unavailable, result.Failure?.Type);
        assembly.Received(1).GetManifestResourceStream("Prefix.TestEvent.en.subject.txt");
    }

    [Fact]
    public async Task FindAsync_TwoLookupsOfAResourceThatIsMissing_ReadsNoResource_H7()
    {
        // Arrange
        var assembly = Substitute.For<Assembly>();
        assembly.GetManifestResourceNames().Returns(["Prefix.TestEvent.en.subject.txt"]);
        var store = new EmbeddedResourceTemplateStore(assembly, "Prefix");
        var lookup = ALookup(language: "hu");
        await store.FindAsync(lookup, Ct);

        // Act
        var result = await store.FindAsync(lookup, Ct);

        // Assert
        Assert.Null(result.Value);
        assembly.DidNotReceive().GetManifestResourceStream(Arg.Any<string>());
    }

    [Fact]
    public async Task FindAsync_TwoLookupsOfAResource_ReadsTheResourceOneTime_H7()
    {
        // Arrange
        var assembly = Substitute.For<Assembly>();
        assembly.GetManifestResourceNames().Returns(["Prefix.TestEvent.en.subject.txt"]);
        assembly.GetManifestResourceStream("Prefix.TestEvent.en.subject.txt").Returns(static _ => new MemoryStream("Order"u8.ToArray()));
        assembly.GetName().Returns(new AssemblyName("Resources"));
        var store = new EmbeddedResourceTemplateStore(assembly, "Prefix");
        await store.FindAsync(ALookup(), Ct);

        // Act
        var result = await store.FindAsync(ALookup(), Ct);

        // Assert
        Assert.Equal("Order", result.Value?.Text);
        assembly.Received(1).GetManifestResourceStream("Prefix.TestEvent.en.subject.txt");
    }

    [Theory]
    [MemberData(nameof(ConstructorRows))]
    public void Constructor_NoAssemblyOrNoPrefix_ThrowsArgumentException(string row, Assembly? assembly, string? prefix)
    {
        // Arrange
        var create = () => new EmbeddedResourceTemplateStore(assembly!, prefix!);

        // Act
        var exception = Record.Exception(create);

        // Assert
        Assert.Equal((row, true), (row, exception is ArgumentException));
    }

    [Fact]
    public async Task FindFileAsync_EmbeddedFile_HasTheAssemblyAndTheResourceNameAsItsIdAndTheVersion0()
    {
        // Act
        var result = await Store.FindFileAsync(AFileLookup(scope: "acme"), Ct);

        // Assert
        Assert.Equal(
            new TemplateKey("MsgHatch.Templates.Tests.Unit:MsgHatch.Templates.Tests.Unit.TemplateFiles.acme.Attachments.en.terms.pdf", 0),
            result.Value?.Key);
    }

    [Fact]
    public async Task FindFileAsync_ResourceThatCannotBeRead_GivesUnavailable()
    {
        // Arrange
        var assembly = Substitute.For<Assembly>();
        assembly.GetManifestResourceNames().Returns(["Prefix.Attachments.en.terms.pdf"]);
        assembly.GetManifestResourceStream(Arg.Any<string>()).Returns(static _ => throw new IOException("The resource is locked."));
        var store = new EmbeddedResourceTemplateStore(assembly, "Prefix");

        // Act
        var result = await store.FindFileAsync(AFileLookup(), Ct);

        // Assert
        Assert.Equal(FailureTypes.Unavailable, result.Failure?.Type);
        assembly.Received(1).GetManifestResourceStream("Prefix.Attachments.en.terms.pdf");
    }
}
