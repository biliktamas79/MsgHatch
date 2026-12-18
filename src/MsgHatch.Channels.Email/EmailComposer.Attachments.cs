using System.Text;
using MsgHatch.Channels.Email.DependencyInjection;
using MsgHatch.Domain.Attachments;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Routing;
using MsgHatch.Templates;

namespace MsgHatch.Channels.Email;

/// <summary>
/// The attachments of the composer (D606, D607, D610). The composer prepares each rendered part with the other parts, in
/// the language and the scope of the html body. For each route, it takes the files of the selectors and the rendered parts,
/// checks the limits, and saves each file with the day and the tenant of the received message, before the pipeline stores the
/// outgoing messages. A route that breaks a rule fails alone.
/// </summary>
// ponytail: a preview writes the files of its emails, and the purge deletes them by age; a write step before the add if previews write too many files
internal sealed partial class EmailComposer<TEvent, TPayload>
{
    private async ValueTask<FailureOr<ITemplate<TPayload>?[]?>> PrepareRenderedAttachmentsAsync(
        EmailAttachmentSetup<TPayload> setup, TemplateLookup html, CancellationToken ct)
    {
        var parts = setup.Builder.Rendered;
        var templates = new ITemplate<TPayload>?[parts.Count];
        for (var index = 0; index < parts.Count; index++)
        {
            var template = await PrepareOptionalPartAsync(parts[index].Part, html, ct);
            if (template.IsFailure)
            {
                return template.Failure;
            }

            templates[index] = template.Value;
        }

        return templates;
    }

    /// <summary>An optional <c>PlainText</c> part in the language and the scope of the html body, or null when it has no template.</summary>
    private async ValueTask<FailureOr<ITemplate<TPayload>?>> PrepareOptionalPartAsync(string part, TemplateLookup html, CancellationToken ct)
    {
        var template = await engine.PrepareAsync(new TemplateRequest(html.Type, html.Language, html.Scope, part, TemplatePartKind.PlainText, Optional: true), ct);
        return template.IsFailure && template.Failure.Type != FailureTypes.NotFound ? template.Failure
            : FailureOr<ITemplate<TPayload>?>.ForValue(template.IsFailure ? null : template.Value);
    }

    private static async ValueTask<FailureOr<IReadOnlyList<EmailAttachment>?>> AttachmentsOfAsync(
        EmailAttachmentSetup<TPayload> setup, ComposeContext context, EmailTemplate template, MessageRoute route, TPayload payload, CancellationToken ct)
    {
        var sources = await SourcesOfAsync(setup, context, template, payload, ct);
        if (sources.IsFailure)
        {
            return sources.Failure;
        }

        if (sources.Value.Count == 0)
        {
            return FailureOr<IReadOnlyList<EmailAttachment>?>.ForValue(null);
        }

        if (LimitError(setup.Limits, sources.Value, route) is { } invalid)
        {
            return invalid;
        }

        var files = new EmailAttachment[sources.Value.Count];
        for (var index = 0; index < files.Length; index++)
        {
            var source = sources.Value[index];
            var key = await KeyOfAsync(setup.Store, context, source, ct);
            if (key.IsFailure)
            {
                return key.Failure;
            }

            files[index] = new EmailAttachment { FileName = source.FileName, ContentType = source.ContentType, Length = source.Content.Length, Key = key.Value };
        }

        return files;
    }

    /// <summary>
    /// The files of the selectors in their order, then the rendered parts that have a template, as UTF-8 bytes, and then the
    /// static files of the list part in the order of their lines.
    /// </summary>
    private static async ValueTask<FailureOr<List<EmailAttachmentSource>>> SourcesOfAsync(
        EmailAttachmentSetup<TPayload> setup, ComposeContext context, EmailTemplate template, TPayload payload, CancellationToken ct)
    {
        var builder = setup.Builder;
        var sources = new List<EmailAttachmentSource>();
        foreach (var selector in builder.Selectors)
        {
            if (selector(payload) is { } selected)
            {
                sources.AddRange(selected);
            }
        }

        for (var index = 0; index < builder.Rendered.Count; index++)
        {
            if (template.RenderedAttachments?[index] is not { } part)
            {
                continue;
            }

            var text = await part.RenderAsync(payload, template.Culture, ct);
            if (text.IsFailure)
            {
                return text.Failure;
            }

            var rendered = builder.Rendered[index];
            sources.Add(new EmailAttachmentSource { FileName = rendered.FileName, ContentType = rendered.ContentType, Content = Encoding.UTF8.GetBytes(text.Value) });
        }

        return await AddStaticFilesAsync(setup, context, template, payload, sources, ct) is { } failure ? failure : sources;
    }

    /// <summary>The first rule of D610 that the files of a route break, or null. The text names a file by its position, never by its name.</summary>
    private static Failure? LimitError(EmailAttachmentOptions limits, List<EmailAttachmentSource> sources, MessageRoute route)
    {
        if (sources.Count > limits.MaxCount)
        {
            return Invalid(
                $"An email can have at most {limits.MaxCount} attachments, the MaxCount of EmailAttachmentOptions. The email of the route to {TargetOf(route.Target)} has {sources.Count}.");
        }

        var total = 0L;
        for (var index = 0; index < sources.Count; index++)
        {
            var source = sources[index];
            if (source is null)
            {
                return Invalid($"A selector of WithAttachments must give no null file. {PositionOf(index, route)} is null.");
            }

            if (!EmailAttachmentRules.IsFileName(source.FileName))
            {
                return Invalid($"{EmailAttachmentRules.FileNameRule} {PositionOf(index, route)} has another name.");
            }

            if (!EmailAttachmentRules.IsContentType(source.ContentType))
            {
                return Invalid($"{EmailAttachmentRules.ContentTypeRule} {PositionOf(index, route)} has another content type.");
            }

            total += source.Content.Length;
        }

        return total > limits.MaxTotalBytes
            ? Invalid(
                $"The attachments of an email can have at most {limits.MaxTotalBytes} bytes, the MaxTotalBytes of EmailAttachmentOptions. The attachments of the email of the route to {TargetOf(route.Target)} have {total} bytes.")
            : null;
    }

    /// <summary>The key of a source: the key of the same source object in this compose call, or the key of a new save (D607).</summary>
    private static async ValueTask<FailureOr<string>> KeyOfAsync(
        IAttachmentStore store, ComposeContext context, EmailAttachmentSource source, CancellationToken ct)
    {
        if (context.Keys!.TryGetValue(source, out var key))
        {
            return key;
        }

        var saved = await store.SaveAsync(context.Message.Delivery.CreatedAtUtc, context.Message.Tenant, source.Content, ct);
        if (saved.IsSuccess)
        {
            context.Keys[source] = saved.Value;
        }

        return saved;
    }

    private static string PositionOf(int index, MessageRoute route) => $"Attachment {index + 1} of the email of the route to {TargetOf(route.Target)}";

    private static Failure Invalid(string message) => new(FailureTypes.ValidationFailed, message);
}

/// <summary>
/// The attachments of an email registration: the builder of <c>AsEmail</c>, the attachment store, the limits (D610), and the
/// template selector of the static files of the tenant key, or null for a registration with no static attachments (D614).
/// </summary>
internal sealed record EmailAttachmentSetup<TPayload>(
    EmailAttachmentBuilder<TPayload> Builder, IAttachmentStore Store, EmailAttachmentOptions Limits, TemplateSelector? Files);
