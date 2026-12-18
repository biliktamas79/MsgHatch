using System.Collections.Frozen;
using MsgHatch.Domain.Attachments;
using MsgHatch.Domain.Failures;
using MsgHatch.Templates;

namespace MsgHatch.Channels.Email;

/// <summary>
/// The static attachments of the composer (D614, D615). The list part <c>attachments</c> renders for each route, with one
/// name of a static file on each line. The composer finds each file with the template selector in the language and the
/// scope of the html body, and saves it as a static version of the attachment store, one time for each compose call, so the
/// routes of one call share one source and one save.
/// </summary>
internal sealed partial class EmailComposer<TEvent, TPayload>
{
    private const string _staticNameRule =
        "must name a static file: small ASCII letters, digits, -, and _, and one . before an extension of small ASCII letters and digits. Its name breaks this rule.";

    private const string _staticFileMissing =
        "names a static file that no template store has in a folder Attachments, in this language or in the default language. Add the file, or change the line.";

    /// <summary>
    /// Adds the static files of the rendered list of a route to the sources. The spaces at the ends of a line go away, an
    /// empty line is skipped, and a second line with the same name adds nothing. An error names the line and the language,
    /// never the name, because a list of Liquid can render a payload value into a name.
    /// </summary>
    /// <returns>Null, or the error that fails the route.</returns>
    private static async ValueTask<Failure?> AddStaticFilesAsync(
        EmailAttachmentSetup<TPayload> setup, ComposeContext context, EmailTemplate template, TPayload payload, List<EmailAttachmentSource> sources,
        CancellationToken ct)
    {
        if (template.StaticList is not { } list)
        {
            return null;
        }

        var text = await list.RenderAsync(payload, template.Culture, ct);
        if (text.IsFailure)
        {
            return text.Failure;
        }

        var html = template.Html.Lookup;
        var lines = text.Value.ReplaceLineEndings("\n").Split('\n');
        var names = new HashSet<string>(StringComparer.Ordinal);
        for (var index = 0; index < lines.Length; index++)
        {
            var name = lines[index].Trim();
            if (name.Length == 0 || !names.Add(name))
            {
                continue;
            }

            if (!TemplateAttachments.IsValidName(name))
            {
                return StaticListError(index + 1, html, _staticNameRule);
            }

            var source = await StaticSourceAsync(setup, context, html, name, ct);
            if (source.IsFailure)
            {
                return source.Failure.Type == FailureTypes.NotFound ? StaticListError(index + 1, html, _staticFileMissing) : source.Failure;
            }

            sources.Add(source.Value);
        }

        return null;
    }

    /// <summary>
    /// The source of a static file: the source of the same language, scope, and name in this compose call, or the file that
    /// the selector finds, saved as a static version of the store, the company, and the language that gave it, with its key
    /// for the call.
    /// </summary>
    private static async ValueTask<FailureOr<EmailAttachmentSource>> StaticSourceAsync(
        EmailAttachmentSetup<TPayload> setup, ComposeContext context, TemplateLookup html, string name, CancellationToken ct)
    {
        var key = (html.Language, html.Scope, name);
        if (context.StaticFiles!.TryGetValue(key, out var cached))
        {
            return cached;
        }

        var match = await setup.Files!.FindFileAsync(new TemplateRequest(TemplateAttachments.Type, html.Language, html.Scope, name, TemplatePartKind.File), ct);
        if (match.IsFailure)
        {
            return match.Failure;
        }

        var found = match.Value;
        var origin = new AttachmentSource(found.FromTenantStore ? context.Message.Tenant : null, found.Lookup.Scope, found.Lookup.Language, name);
        var saved = await setup.Store.SaveStaticAsync(origin, found.File.Content, ct);
        if (saved.IsFailure)
        {
            return saved.Failure;
        }

        var source = new EmailAttachmentSource { FileName = name, ContentType = StaticContentTypes.Of(name), Content = found.File.Content };
        context.StaticFiles[key] = source;
        context.Keys![source] = saved.Value;
        return source;
    }

    private static Failure StaticListError(int line, TemplateLookup html, string rule) =>
        new(FailureTypes.TemplateInvalid, $"Line {line} of the part {EmailChannel.AttachmentsPart} of {html.Type.Name} in the language {html.Language} {rule}");
}

/// <summary>The content type of a static file from its extension: a fixed table of common types, or <c>application/octet-stream</c> (D614).</summary>
internal static class StaticContentTypes
{
    private const string _unknown = "application/octet-stream";

    private static readonly FrozenDictionary<string, string> _types = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["pdf"] = "application/pdf",
        ["txt"] = "text/plain",
        ["csv"] = "text/csv",
        ["ics"] = "text/calendar",
        ["html"] = "text/html",
        ["png"] = "image/png",
        ["jpg"] = "image/jpeg",
        ["jpeg"] = "image/jpeg",
        ["gif"] = "image/gif",
        ["zip"] = "application/zip",
        ["docx"] = "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        ["xlsx"] = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>Gives the content type of a valid name of a static file, which has one <c>.</c> before its extension.</summary>
    public static string Of(string name) => _types.GetValueOrDefault(name[(name.IndexOf('.', StringComparison.Ordinal) + 1)..], _unknown);
}
