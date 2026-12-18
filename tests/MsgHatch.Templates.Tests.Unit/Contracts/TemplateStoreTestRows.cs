namespace MsgHatch.Templates.Tests.Unit.Contracts;

/// <summary>The rows of the data-driven tests of <see cref="TemplateStoreTestsBase{TStore}"/>. A generic class has no static members (CA1000).</summary>
public static class TemplateStoreTestRows
{
    /// <summary>
    /// The scope folders of D199 and D201 that each store has. The folder that contains the root folder of a file store
    /// has a template of <c>TestEvent</c>. A scope with a dash differs between the stores, so each store tests it.
    /// </summary>
    public static TheoryData<string, string, string?> ScopeFolderRows => new()
    {
        { "letters", "acme", "Acme order {{OrderNumber}}" },
        { "digits", "42", "Company 42 order {{OrderNumber}}" },
        { "a leading underscore", "_42", null },
        { "the parent folder", "..", null },
        { "a path to another folder", "acme/../42", null },
    };

    /// <summary>The static files of the folders <c>Attachments</c> of the scenario, with their content as Latin-1 text: a 0 byte and a 255 byte at the end.</summary>
    public static TheoryData<string, string, string?, string> FileRows => new()
    {
        { "the shared file", "en", null, "%PDF shared en\0\u00FF" },
        { "a language with a region", "hu-HU", null, "%PDF shared hu-HU\0\u00FF" },
        { "the folder of a company", "en", "acme", "%PDF acme en\0\u00FF" },
    };

    /// <summary>The lookups of a static file that no store of the scenario has. A store has no fallback, so a company with no file of its own gives null.</summary>
    public static TheoryData<string, string, string?, string> NoFileRows => new()
    {
        { "another language", "de", null, "terms.pdf" },
        { "a company with no file of its own", "en", "42", "terms.pdf" },
        { "another name", "en", null, "privacy.pdf" },
        { "a name with a capital letter", "en", null, "Terms.pdf" },
        { "a language with a path", "../Attachments/en", null, "terms.pdf" },
    };
}
