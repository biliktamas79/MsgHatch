namespace MsgHatch.Channels.Email.DependencyInjection;

/// <summary>
/// The attachments of one email registration (D607), from the parameter <c>attachments</c> of <c>AsEmail</c>. A
/// registration with attachments needs an attachment store and an <c>Expiry</c> of its retry options (D609).
/// </summary>
/// <typeparam name="TPayload">The payload type of the registration.</typeparam>
public sealed class EmailAttachmentBuilder<TPayload>
{
    private readonly List<Func<TPayload, IReadOnlyList<EmailAttachmentSource>?>> _selectors = [];
    private readonly List<RenderedAttachment> _rendered = [];
    private bool _static;

    internal EmailAttachmentBuilder()
    {
    }

    internal IReadOnlyList<Func<TPayload, IReadOnlyList<EmailAttachmentSource>?>> Selectors => _selectors;

    internal IReadOnlyList<RenderedAttachment> Rendered => _rendered;

    internal bool HasStaticAttachments => _static;

    internal bool HasAttachments => _selectors.Count > 0 || _rendered.Count > 0 || _static;

    /// <summary>
    /// Selects the files of the host for the email of a payload (D607). The payload loader loads them with the payload of
    /// each route, so one source that the payloads of all routes share gets one save.
    /// </summary>
    /// <param name="selector">The files of a payload, or null for none.</param>
    /// <returns>This builder.</returns>
    public EmailAttachmentBuilder<TPayload> WithAttachments(Func<TPayload, IReadOnlyList<EmailAttachmentSource>?> selector)
    {
        ArgumentNullException.ThrowIfNull(selector);
        _selectors.Add(selector);
        return this;
    }

    /// <summary>
    /// Declares an optional <c>PlainText</c> part of the template, which the composer renders in the language and the scope
    /// of the html body and attaches as UTF-8 bytes (D607). A missing template of the part gives no attachment.
    /// </summary>
    /// <param name="part">
    /// The name of the part, ASCII letters, digits, and <c>_</c>, which starts with a letter. Not <c>subject</c>, <c>body</c>,
    /// or <c>attachments</c>, the part of <see cref="WithStaticAttachments"/>.
    /// </param>
    /// <param name="fileName">The file name that the email shows.</param>
    /// <param name="contentType">The content type, for example <c>text/calendar</c>.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentException">The part is a part of the email or a second rendered part of the same name, or the file name or the content type breaks its rule.</exception>
    public EmailAttachmentBuilder<TPayload> WithRenderedAttachment(string part, string fileName, string contentType)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(part);
        if (part is EmailChannel.SubjectPart or EmailChannel.BodyPart or EmailChannel.AttachmentsPart || _rendered.Exists(rendered => rendered.Part == part))
        {
            throw new ArgumentException(
                $"A rendered attachment needs a part of its own, not subject, body, attachments, or the part of another rendered attachment. The part is {part}.",
                nameof(part));
        }

        if (!EmailAttachmentRules.IsFileName(fileName))
        {
            throw new ArgumentException(EmailAttachmentRules.FileNameRule, nameof(fileName));
        }

        if (!EmailAttachmentRules.IsContentType(contentType))
        {
            throw new ArgumentException($"{EmailAttachmentRules.ContentTypeRule} It is {contentType}.", nameof(contentType));
        }

        _rendered.Add(new RenderedAttachment(part, fileName, contentType));
        return this;
    }

    /// <summary>
    /// Declares the optional <c>PlainText</c> part <c>attachments</c> of the template, with one name of a static file of the
    /// template folders on each line, for example <c>terms.pdf</c> (D614). The composer renders the part for each route, in
    /// the language and the scope of the html body, and attaches each file that the template selector finds there for the
    /// name, with the content type of its extension. A missing template of the part gives no static file, and a name that
    /// breaks the rule of the names or that no store has fails the route.
    /// </summary>
    /// <returns>This builder.</returns>
    public EmailAttachmentBuilder<TPayload> WithStaticAttachments()
    {
        _static = true;
        return this;
    }
}

/// <summary>A rendered attachment: its template part, its file name, and its content type.</summary>
internal readonly record struct RenderedAttachment(string Part, string FileName, string ContentType);
