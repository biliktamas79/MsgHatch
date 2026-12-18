using System.Globalization;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Pipeline;
using MsgHatch.Domain.Routing;
using MsgHatch.Templates;

namespace MsgHatch.Channels.Email;

/// <summary>
/// The composer of an email registration (section 4.8, step 4, D215). It loads the payloads of all routes with one
/// call, prepares the parts <c>subject</c>, <c>body</c> (html), and <c>body</c> (text) one time for each language and
/// template scope, and renders one email for each route. The text body is optional. An email goes to the address of the
/// route and then to the <c>To</c> list of the settings, with the <c>Cc</c> and <c>Bcc</c> lists of the settings, the
/// <c>ReplyTo</c> of the settings or else of the sender options, and the <c>From</c> of the sender options (D351, D354). A
/// route with an address that breaks a rule of D355 fails alone. The composer reads the address of a route and the
/// addresses of the sender options as <see cref="EmailAddress"/> values (D389). A composer is a tenant service (D126), so it gets the
/// loader and the engine of its key. A registration with attachments also gives the files of the host and the rendered parts
/// of each route, saved in the attachment store (D607).
/// </summary>
/// <typeparam name="TEvent">The type of the domain event.</typeparam>
/// <typeparam name="TPayload">The type of the template payload.</typeparam>
/// <param name="loader">The payload loader of the registration.</param>
/// <param name="engine">The template engine of the payload type.</param>
/// <param name="sender">
/// The sender options of the registration, or null for no sender and no Reply-To of the options. Their validation runs
/// before the composer, so an address in them that is not valid throws <see cref="ArgumentException"/>.
/// </param>
/// <param name="attachments">The attachments of the registration, or null for a registration with no attachment.</param>
internal sealed partial class EmailComposer<TEvent, TPayload>(
    IPayloadLoader<TEvent, TPayload> loader, ITemplateEngine<TPayload> engine, EmailSenderOptions? sender = null,
    EmailAttachmentSetup<TPayload>? attachments = null)
    : IEnvelopeComposer<TEvent, EmailMessage>
{
    private const string _subjectPart = EmailChannel.SubjectPart;
    private const string _bodyPart = EmailChannel.BodyPart;
    private readonly EmailAddress? _from = SenderAddressOf(sender?.From);
    private readonly EmailAddress[]? _replyTo = SenderAddressOf(sender?.ReplyTo) is { } replyTo ? [replyTo] : null;

    /// <inheritdoc/>
    public async ValueTask<FailureOr<IReadOnlyList<FailureOr<EmailMessage>>>> ComposeAsync(
        ReceivedMessage<TEvent> message, ReadOnlyMemory<MessageRoute> routes, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(message);
        var payloads = await loader.LoadAsync(message, routes, ct);
        if (payloads.IsFailure)
        {
            return payloads.Failure;
        }

        if (payloads.Value.Count != routes.Length)
        {
            return new Failure(
                FailureTypes.ValidationFailed,
                $"The payload loader must give one payload for each route. It gave {payloads.Value.Count} payloads for {routes.Length} routes.");
        }

        var emails = new FailureOr<EmailMessage>[routes.Length];
        var context = new ComposeContext(
            message,
            attachments is null ? null : new Dictionary<EmailAttachmentSource, string>(ReferenceEqualityComparer.Instance),
            attachments is { Builder.HasStaticAttachments: true } ? [] : null);
        foreach (var group in RouteGrouping.ByLanguageAndScope(routes))
        {
            await ComposeGroupAsync(context, group, payloads.Value, emails, ct);
        }

        return FailureOr<IReadOnlyList<FailureOr<EmailMessage>>>.ForValue(emails);
    }

    private async ValueTask ComposeGroupAsync(
        ComposeContext context, RouteGroup<(string Language, string? TemplateScope)> group, IReadOnlyList<TPayload> payloads,
        FailureOr<EmailMessage>[] emails, CancellationToken ct)
    {
        var template = await PrepareAsync(context.Message.Type, group.Key.Language, group.Key.TemplateScope, ct);
        for (var index = 0; index < group.Routes.Length; index++)
        {
            var position = group.Positions.Span[index];
            var route = group.Routes.Span[index];
            emails[position] = template.IsFailure
                ? template.Failure
                : await RenderAsync(context, template.Value, route, payloads[position], ct);
        }
    }

    private async ValueTask<FailureOr<EmailTemplate>> PrepareAsync(MessageType type, string language, string? scope, CancellationToken ct)
    {
        var culture = CultureOf(language);
        if (culture is null)
        {
            return new Failure(
                FailureTypes.ValidationFailed,
                language.Length == 0
                    ? "The language of a route must be the name of a known culture, for example en or hu-HU. It is empty. A directory gives null for no language."
                : CultureNames.OtherSpellingOf(language) is { } spelling
                    ? $"The language {language} must be spelled as the name of its culture: {spelling}."
                    : $"The language of a route must be the name of a known culture, for example en or hu-HU. The language {language} is not.");
        }

        var subject = await engine.PrepareAsync(new TemplateRequest(type, language, scope, _subjectPart, TemplatePartKind.PlainText), ct);
        if (subject.IsFailure)
        {
            return subject.Failure;
        }

        var html = await engine.PrepareAsync(new TemplateRequest(type, language, scope, _bodyPart, TemplatePartKind.Html), ct);
        if (html.IsFailure)
        {
            return html.Failure;
        }

        var text = await engine.PrepareAsync(TextBodyLike(html.Value.Lookup), ct);
        if (text.IsFailure && text.Failure.Type != FailureTypes.NotFound)
        {
            return text.Failure;
        }

        var rendered = attachments is null
            ? FailureOr<ITemplate<TPayload>?[]?>.ForValue(null)
            : await PrepareRenderedAttachmentsAsync(attachments, html.Value.Lookup, ct);
        if (rendered.IsFailure)
        {
            return rendered.Failure;
        }

        var staticList = attachments is { Builder.HasStaticAttachments: true }
            ? await PrepareOptionalPartAsync(EmailChannel.AttachmentsPart, html.Value.Lookup, ct)
            : FailureOr<ITemplate<TPayload>?>.ForValue(null);
        if (staticList.IsFailure)
        {
            return staticList.Failure;
        }

        return new EmailTemplate(subject.Value, html.Value, text.IsFailure ? null : text.Value, culture, rendered.Value, staticList.Value);
    }

    /// <summary>The optional text body in the language and scope where the html body was found, so no email mixes two languages (D214).</summary>
    private static TemplateRequest TextBodyLike(TemplateLookup html) =>
        new(html.Type, html.Language, html.Scope, _bodyPart, TemplatePartKind.PlainText, Optional: true);

    private async ValueTask<FailureOr<EmailMessage>> RenderAsync(
        ComposeContext context, EmailTemplate template, MessageRoute route, TPayload payload, CancellationToken ct)
    {
        var addresses = AddressesOf(route);
        if (addresses.IsFailure)
        {
            return addresses.Failure;
        }

        if (payload is null)
        {
            return new Failure(
                FailureTypes.ValidationFailed, $"The payload loader must give a payload for each route. It gave null for the route to {TargetOf(route.Target)}.");
        }

        var subject = await template.Subject.RenderAsync(payload, template.Culture, ct);
        if (subject.IsFailure)
        {
            return subject.Failure;
        }

        var html = route.Settings is EmailChannelSettings { Format: EmailFormat.PlainText }
            ? FailureOr<string?>.ForValue(null)
            : await RenderPartAsync(template.Html, payload, template.Culture, ct);
        if (html.IsFailure)
        {
            return html.Failure;
        }

        var text = await RenderPartAsync(template.Text, payload, template.Culture, ct);
        if (text.IsFailure)
        {
            return text.Failure;
        }

        var files = attachments is null
            ? FailureOr<IReadOnlyList<EmailAttachment>?>.ForValue(null)
            : await AttachmentsOfAsync(attachments, context, template, route, payload, ct);
        if (files.IsFailure)
        {
            return files.Failure;
        }

        return html.Value is null && text.Value is null
            ? new Failure(
                FailureTypes.TemplateInvalid,
                $"An email of the format PlainText must have a text body. The templates of {template.Html.Lookup.Type.Name} have no PlainText part {_bodyPart} in the language {template.Html.Lookup.Language}. Add it, or use the format Html.")
            : new EmailMessage
            {
                To = addresses.Value.To,
                Subject = OneLine(subject.Value),
                HtmlBody = html.Value,
                TextBody = text.Value,
                From = _from,
                Cc = addresses.Value.Cc,
                Bcc = addresses.Value.Bcc,
                ReplyTo = addresses.Value.ReplyTo,
                Attachments = files.Value,
            };
    }

    /// <summary>
    /// The subject on one line, so the final line break that an editor adds to a subject file, or a line break of a
    /// payload value, adds no line to the header of the email (G-1 of D385).
    /// </summary>
    private static string OneLine(string subject) => subject.ReplaceLineEndings(" ").Trim();

    private FailureOr<EmailAddressLists> AddressesOf(MessageRoute route)
    {
        var settings = route.Settings as EmailChannelSettings;
        IReadOnlyList<EmailAddress> to = settings?.To ?? [];
        if (!string.IsNullOrWhiteSpace(route.Address))
        {
            var routeAddress = EmailAddresses.RouteAddressOf(route.Address);
            if (routeAddress.IsFailure)
            {
                return WithTheSource(routeAddress.Failure, route);
            }

            to = [routeAddress.Value, .. to];
        }

        if (to.Count == 0)
        {
            return new Failure(
                FailureTypes.ValidationFailed,
                $"An email must have at least one To address. The route to {TargetOf(route.Target)} has no address, and its settings have no To address.");
        }

        var lists = new EmailAddressLists(to, NullIfEmpty(settings?.Cc), NullIfEmpty(settings?.Bcc), NullIfEmpty(settings?.ReplyTo) ?? _replyTo);
        return EmailAddresses.Check(lists.To, lists.Cc, lists.Bcc, lists.ReplyTo) is { } invalid ? WithTheSource(invalid, route) : lists;
    }

    private static Failure WithTheSource(Failure invalid, MessageRoute route) => invalid with { Message = $"{invalid.Message} {SourceOfTheAddresses(route)}" };

    private static EmailAddress? SenderAddressOf(string? text)
    {
        if (text is null)
        {
            return null;
        }

        var address = EmailAddress.Create(text);
        return address.IsFailure
            ? throw new ArgumentException(
                $"Each address of EmailSenderOptions must be valid, because their validation runs before the composer. {address.Failure.Message}", nameof(text))
            : address.Value;
    }

    private static string SourceOfTheAddresses(MessageRoute route) =>
        string.IsNullOrWhiteSpace(route.Address)
            ? $"The addresses come from the email settings of the route to {TargetOf(route.Target)}."
            : $"Address 1 of To is the address of {TargetOf(route.Target)}, and the other addresses come from the email settings of the route.";

    internal static string TargetOf(DeliveryTarget target) => target.Kind switch
    {
        DeliveryTargetKind.User => $"user {target.Id}",
        DeliveryTargetKind.Company => $"company {target.Id}",
        DeliveryTargetKind.Tenant => "the tenant",
        _ when target.Id.Length == 0 => "the address lists",
        _ => $"the address lists {target.Id}",
    };

    private static IReadOnlyList<EmailAddress>? NullIfEmpty(IReadOnlyList<EmailAddress>? addresses) => addresses is { Count: > 0 } ? addresses : null;

    private static async ValueTask<FailureOr<string?>> RenderPartAsync(
        ITemplate<TPayload>? template, TPayload payload, CultureInfo culture, CancellationToken ct)
    {
        if (template is null)
        {
            return FailureOr<string?>.ForValue(null);
        }

        var rendered = await template.RenderAsync(payload, culture, ct);
        return rendered.IsFailure ? rendered.Failure : FailureOr<string?>.ForValue(rendered.Value);
    }

    /// <summary>The culture of a known language (D576), or null.</summary>
    private static CultureInfo? CultureOf(string language) => CultureNames.CultureOf(language);

    /// <summary>The address lists of the email of one route.</summary>
    private readonly record struct EmailAddressLists(
        IReadOnlyList<EmailAddress> To, IReadOnlyList<EmailAddress>? Cc, IReadOnlyList<EmailAddress>? Bcc, IReadOnlyList<EmailAddress>? ReplyTo);

    /// <summary>
    /// The prepared parts of the emails of one group of routes, the culture of their language, the prepared rendered
    /// attachments, with null for a part with no template, or null for a registration with no rendered attachment, and the
    /// prepared list of the static attachments, or null for no list.
    /// </summary>
    private readonly record struct EmailTemplate(
        ITemplate<TPayload> Subject, ITemplate<TPayload> Html, ITemplate<TPayload>? Text, CultureInfo Culture,
        ITemplate<TPayload>?[]? RenderedAttachments, ITemplate<TPayload>? StaticList);

    /// <summary>
    /// The received message of one compose call, the key of each saved source of the call by reference, or null with no
    /// attachment, and the source of each static file of the call by its language, scope, and name, or null with no static attachments.
    /// </summary>
    private readonly record struct ComposeContext(
        ReceivedMessage<TEvent> Message, Dictionary<EmailAttachmentSource, string>? Keys,
        Dictionary<(string Language, string? Scope, string Name), EmailAttachmentSource>? StaticFiles);
}
