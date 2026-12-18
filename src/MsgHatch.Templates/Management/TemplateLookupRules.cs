using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Templates.Management;

/// <summary>
/// The rules of a template request that need no state (D234). Each implementation of <see cref="ITemplateQueries"/> and
/// <see cref="ITemplateCommands"/> runs them first, then the check of the language, which needs the culture data of the
/// machine, and then the checks that need the store or the engines. So each implementation gives the same first error for
/// an input.
/// </summary>
public static class TemplateLookupRules
{
    private const int _maxTextLength = 1_000_000;
    private const int _maxFolderNameLength = 255;

    /// <summary>
    /// Checks the lookup of a template text: the template scope is null or a valid <see cref="CompanyId"/> whose folder name
    /// has at most 255 characters, the part is a name of ASCII letters, digits, and <c>_</c> that starts with a letter, the
    /// language is not empty, and the kind is <see cref="TemplatePartKind.PlainText"/> or <see cref="TemplatePartKind.Html"/>.
    /// An HTTP route cannot hold an empty language (D246). The check of the culture of the language needs the culture data of
    /// the machine, so it is not a rule. A static file has its own rule, <see cref="CheckFile"/>.
    /// </summary>
    /// <param name="lookup">The lookup.</param>
    /// <returns>Null, or <see cref="FailureTypes.ValidationFailed"/> with the message of the first rule that the lookup breaks.</returns>
    public static Failure? Check(TemplateLookup lookup) =>
        ScopeError(lookup.Scope) ?? PartError(lookup.Part) ?? LanguageError(lookup.Language) ?? TextKindError(lookup.Kind);

    /// <summary>
    /// Checks the lookup of a static file (D613, D617): the template scope is null or a valid <see cref="CompanyId"/> whose
    /// folder name has at most 255 characters, the message type is <see cref="TemplateAttachments.Type"/>, the kind is
    /// <see cref="TemplatePartKind.File"/>, the part is a name of <see cref="TemplateAttachments.IsValidName"/>, and the
    /// language is not empty.
    /// </summary>
    /// <param name="lookup">The lookup.</param>
    /// <returns>Null, or <see cref="FailureTypes.ValidationFailed"/> with the message of the first rule that the lookup breaks.</returns>
    public static Failure? CheckFile(TemplateLookup lookup) =>
        ScopeError(lookup.Scope) ?? FileKindError(lookup) ?? FileNameError(lookup.Part) ?? LanguageError(lookup.Language);

    /// <summary>Checks the filters of a list: the template scope is null or a valid <see cref="CompanyId"/> whose folder name has at most 255 characters.</summary>
    /// <param name="query">The filters.</param>
    /// <returns>Null, or <see cref="FailureTypes.ValidationFailed"/>.</returns>
    /// <exception cref="ArgumentNullException">The query is null.</exception>
    public static Failure? Check(TemplateQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return ScopeError(query.Scope);
    }

    /// <summary>Checks the text of a save or of a check: it has at most 1,000,000 characters.</summary>
    /// <param name="text">The text.</param>
    /// <returns>Null, or <see cref="FailureTypes.ValidationFailed"/>.</returns>
    /// <exception cref="ArgumentNullException">The text is null.</exception>
    public static Failure? CheckText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.Length > _maxTextLength
            ? Invalid($"A template text must have at most {_maxTextLength} characters. It has {text.Length}.")
            : null;
    }

    /// <summary>Checks the size of a static file of a save (D617): it has at most <see cref="TemplateFileOptions.MaxFileBytes"/> bytes.</summary>
    /// <param name="length">The count of the bytes of the file.</param>
    /// <param name="maxFileBytes">The limit of the bytes of one static file, from <see cref="TemplateFileOptions.MaxFileBytes"/>.</param>
    /// <returns>Null, or <see cref="FailureTypes.ValidationFailed"/>.</returns>
    public static Failure? CheckFileSize(int length, int maxFileBytes) =>
        length > maxFileBytes
            ? Invalid($"A static file must have at most {maxFileBytes} bytes, the option MaxFileBytes of TemplateFileOptions. It has {length}.")
            : null;

    private static Failure? ScopeError(string? scope)
    {
        if (scope is null)
        {
            return null;
        }

        var company = CompanyId.Create(scope);
        if (company.IsFailure)
        {
            return company.Failure;
        }

        var folderLength = ScopeFolders.FolderOf(scope)!.Length;
        return folderLength > _maxFolderNameLength
            ? Invalid(
                $"The folder name of the template scope must have at most {_maxFolderNameLength} characters. The folder name of the company id has {folderLength}. Use a shorter company id.")
            : null;
    }

    private static Failure? PartError(string? part) =>
        TemplatePartNames.IsValid(part)
            ? null
            : Invalid($"The part {part} must start with an ASCII letter, and have only ASCII letters, digits, and _.");

    private static Failure? LanguageError(string? language) =>
        string.IsNullOrEmpty(language) ? Invalid("A template lookup must have a language, for example en or hu-HU. Its language is empty.") : null;

    private static Failure? TextKindError(TemplatePartKind kind) =>
        kind is TemplatePartKind.PlainText or TemplatePartKind.Html
            ? null
            : Invalid($"The kind of a template text must be PlainText or Html. It is {kind}. A static file of the kind File has its own methods, for example GetTemplateFileAsync.");

    private static Failure? FileKindError(TemplateLookup lookup) =>
        lookup.Type == TemplateAttachments.Type && lookup.Kind == TemplatePartKind.File
            ? null
            : Invalid($"A static file must have the message type {TemplateAttachments.Type.Name} and the kind File. It has the message type {lookup.Type.Name} and the kind {lookup.Kind}.");

    private static Failure? FileNameError(string? name) =>
        TemplateAttachments.IsValidName(name)
            ? null
            : Invalid(
                $"The name {name} of a static file must have small ASCII letters, digits, - and _, and one . before an extension of small ASCII letters and digits, for example terms-2030.pdf.");

    private static Failure Invalid(string message) => new(FailureTypes.ValidationFailed, message);
}
