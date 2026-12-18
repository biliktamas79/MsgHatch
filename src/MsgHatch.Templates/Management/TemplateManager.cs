using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Templates.DependencyInjection;

namespace MsgHatch.Templates.Management;

/// <summary>
/// The template manager of one tenant key (D222). It runs the rules of <see cref="TemplateLookupRules"/> first, then the
/// check of the language, and then the checks that need the store or the engines (D234). It checks the text of a save with
/// the engine of each payload type whose registration of the message type declares the part (D219, D220), and the text of
/// a partial with the Liquid engine (D365). A partial has no preview of its own, because no registration renders it alone.
/// </summary>
/// <param name="store">The template store of the key, or null when none is registered.</param>
/// <param name="setup">The registrations of the template engines.</param>
/// <param name="tenantServices">The service provider of the tenant services of the key, which gives the engines of the key.</param>
/// <param name="maxFileBytes">The limit of the bytes of a static file, from <see cref="TemplateFileOptions.MaxFileBytes"/>.</param>
internal sealed class TemplateManager(ITemplateStore? store, TemplateSetup setup, IServiceProvider tenantServices, int maxFileBytes)
    : ITemplateQueries, ITemplateCommands
{
    private const string _partialsEngineName = "liquid";

    public static TemplateManager For(IServiceProvider tenantServices, TenantKey key)
    {
        var services = tenantServices.GetRequiredService<IServiceProvider>();
        return new TemplateManager(
            key == TenantKey.None ? services.GetService<ITemplateStore>() : services.GetKeyedService<ITemplateStore>(key),
            services.GetRequiredService<TemplateSetup>(),
            tenantServices,
            services.GetRequiredService<IOptions<TemplateFileOptions>>().Value.MaxFileBytes);
    }

    public async ValueTask<FailureOr<IReadOnlyList<TemplateEntry>>> GetTemplatesAsync(TemplateQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var invalid = TemplateLookupRules.Check(query);
        if (invalid is not null)
        {
            return invalid;
        }

        var writer = Writer();
        if (writer.IsFailure)
        {
            return writer.Failure;
        }

        var entries = await writer.Value.ListAsync(query, ct);
        return entries.IsFailure ? entries : FailureOr<IReadOnlyList<TemplateEntry>>.ForValue([.. entries.Value.Select(WithVersionText)]);
    }

    public async ValueTask<FailureOr<TemplateSource>> GetTemplateAsync(TemplateLookup lookup, CancellationToken ct)
    {
        var invalid = LookupError(lookup);
        if (invalid is not null)
        {
            return invalid;
        }

        if (store is null)
        {
            return NoStore();
        }

        var source = await store.FindAsync(lookup, ct);
        if (source.IsFailure)
        {
            return source.Failure;
        }

        return source.Value is { } found
            ? found with { VersionText = store.RenderVersion(found.Key.Version) }
            : new Failure(FailureTypes.NotFound, $"No {lookup.Kind} {lookup.Part} template of {lookup.Type.Name} in the language {lookup.Language} exists in this store.");
    }

    public async ValueTask<FailureOr<TemplateFile>> GetTemplateFileAsync(TemplateLookup lookup, CancellationToken ct)
    {
        var invalid = FileLookupError(lookup);
        if (invalid is not null)
        {
            return invalid;
        }

        if (store is null)
        {
            return NoStore();
        }

        var file = await store.FindFileAsync(lookup, ct);
        return file.IsFailure ? file.Failure
            : file.Value is { } found ? found
            : new Failure(FailureTypes.NotFound, $"No static file {lookup.Part} in the language {lookup.Language} exists in this store.");
    }

    public ValueTask<FailureOr<IReadOnlyList<TemplatePartInfo>>> GetTemplatePartsAsync(MessageType? type, CancellationToken ct)
    {
        IReadOnlyList<TemplatePartInfo> parts =
        [
            .. setup.EngineSelections
                .Where(selection => type is null || selection.Type == type)
                .SelectMany(static selection => selection.Parts.Select(part => (selection.Type, Part: part, selection.EngineName, selection.PayloadType)))
                .GroupBy(static declared => (declared.Type, declared.Part))
                .Select(group => new TemplatePartInfo(
                    group.Key.Type,
                    group.Key.Part,
                    [.. group.Select(static declared => declared.EngineName).Distinct(StringComparer.Ordinal)],
                    group.Any(declared => setup.SampleOf(declared.Type, declared.PayloadType) is not null))),
        ];
        return ValueTask.FromResult(FailureOr<IReadOnlyList<TemplatePartInfo>>.ForValue(parts));
    }

    public async ValueTask<FailureOr<IReadOnlyList<TemplateIssue>>> CheckTemplateAsync(TemplateLookup lookup, string text, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(text);
        var invalid = TemplateLookupRules.Check(lookup) ?? TemplateLookupRules.CheckText(text) ?? LanguageError(lookup.Language);
        return invalid is not null ? invalid : await IssuesOfAsync(lookup, text, ct);
    }

    public async ValueTask<FailureOr<IReadOnlyList<TemplatePreview>>> PreviewTemplateAsync(TemplateLookup lookup, string text, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(text);
        var invalid = TemplateLookupRules.Check(lookup) ?? TemplateLookupRules.CheckText(text) ?? LanguageError(lookup.Language);
        if (invalid is not null)
        {
            return invalid;
        }

        var readers = RegistrationsThatRead(lookup);
        if (readers.IsFailure)
        {
            return readers.Failure;
        }

        List<TemplatePreview> previews = [];
        foreach (var reader in readers.Value)
        {
            if (setup.SampleOf(reader.Type, reader.PayloadType) is not { } sample)
            {
                continue;
            }

            var rendered = await reader.Render(tenantServices, lookup, text, sample, ct);
            if (rendered.IsFailure)
            {
                return rendered.Failure;
            }

            previews.Add(new TemplatePreview(reader.Registration, rendered.Value));
        }

        return previews;
    }

    public async ValueTask<FailureOr<TemplateEntry>> SaveTemplateAsync(TemplateLookup lookup, string text, long expectedVersion, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(text);
        var invalid = TemplateLookupRules.Check(lookup) ?? TemplateLookupRules.CheckText(text) ?? LanguageError(lookup.Language);
        if (invalid is not null)
        {
            return invalid;
        }

        var writer = Writer();
        if (writer.IsFailure)
        {
            return writer.Failure;
        }

        var issues = await IssuesOfAsync(lookup, text, ct);
        return issues.IsFailure ? issues.Failure
            : issues.Value.Count > 0 ? new Failure(FailureTypes.TemplateInvalid, issues.Value[0].Message)
            : WithVersionText(await writer.Value.SaveAsync(lookup, text, expectedVersion, ct));
    }

    public async ValueTask<Failure?> DeleteTemplateAsync(TemplateLookup lookup, CancellationToken ct)
    {
        var invalid = LookupError(lookup);
        if (invalid is not null)
        {
            return invalid;
        }

        var writer = Writer();
        return writer.IsFailure ? writer.Failure : await writer.Value.DeleteAsync(lookup, ct);
    }

    public async ValueTask<FailureOr<TemplateEntry>> SaveTemplateFileAsync(TemplateLookup lookup, ReadOnlyMemory<byte> content, long expectedVersion, CancellationToken ct)
    {
        var invalid = FileLookupError(lookup) ?? SizeError(content.Length);
        if (invalid is not null)
        {
            return invalid;
        }

        var writer = Writer();
        return writer.IsFailure ? writer.Failure : WithVersionText(await writer.Value.SaveFileAsync(lookup, content, expectedVersion, ct));
    }

    public async ValueTask<Failure?> DeleteTemplateFileAsync(TemplateLookup lookup, CancellationToken ct)
    {
        var invalid = FileLookupError(lookup);
        if (invalid is not null)
        {
            return invalid;
        }

        var writer = Writer();
        return writer.IsFailure ? writer.Failure : await writer.Value.DeleteFileAsync(lookup, ct);
    }

    private async ValueTask<FailureOr<IReadOnlyList<TemplateIssue>>> IssuesOfAsync(TemplateLookup lookup, string text, CancellationToken ct)
    {
        var readers = lookup.Type == TemplatePartials.Type ? RegistrationsThatReadPartials() : RegistrationsThatRead(lookup);
        if (readers.IsFailure)
        {
            return readers.Failure;
        }

        List<TemplateIssue> issues = [];
        foreach (var reader in readers.Value.DistinctBy(static selection => selection.PayloadType))
        {
            var checkedText = await reader.Check(tenantServices, lookup, text, ct);
            if (checkedText.IsFailure)
            {
                return checkedText.Failure;
            }

            issues.AddRange(checkedText.Value);
        }

        return issues;
    }

    private TemplateEntry WithVersionText(TemplateEntry entry) => entry with { VersionText = store?.RenderVersion(entry.Version) };

    private FailureOr<TemplateEntry> WithVersionText(FailureOr<TemplateEntry> saved) => saved.IsFailure ? saved : WithVersionText(saved.Value);

    private FailureOr<ITemplateWriter> Writer() =>
        store is null ? NoStore()
        : store is ITemplateWriter writer ? FailureOr<ITemplateWriter>.ForValue(writer)
        : Invalid(
            "The template store of this tenant must implement ITemplateWriter to list, save, or delete templates. It is read-only, for example an embedded template store. Select a store that writes, for example with UseFileTemplates or UseTenantFileTemplates.");

    private FailureOr<EngineSelection[]> RegistrationsThatRead(TemplateLookup lookup)
    {
        EngineSelection[] registrations = [.. setup.EngineSelections.Where(selection => selection.Type == lookup.Type)];
        if (registrations.Length == 0)
        {
            return new Failure(FailureTypes.NotFound, $"No registration renders the templates of the message type {lookup.Type.Name}.");
        }

        EngineSelection[] readers = [.. registrations.Where(selection => selection.Parts.Contains(new TemplatePart(lookup.Part, lookup.Kind)))];
        return readers.Length > 0 ? readers : Invalid($"No registration of {lookup.Type.Name} reads the {lookup.Kind} part {lookup.Part}.");
    }

    /// <summary>
    /// Gives the first registration of the Liquid engine, the one engine with partials (D365). Its check of a text is the
    /// same for each payload type, because a check has no payload.
    /// </summary>
    private FailureOr<EngineSelection[]> RegistrationsThatReadPartials()
    {
        EngineSelection[] readers = [.. setup.EngineSelections.Where(static selection => selection.EngineName == _partialsEngineName).Take(1)];
        return readers.Length > 0
            ? readers
            : new Failure(FailureTypes.NotFound, $"No registration renders the {TemplatePartials.Type.Name}, because no registration uses the Liquid engine.");
    }

    private static Failure? LookupError(TemplateLookup lookup) => TemplateLookupRules.Check(lookup) ?? LanguageError(lookup.Language);

    private static Failure? FileLookupError(TemplateLookup lookup) => TemplateLookupRules.CheckFile(lookup) ?? LanguageError(lookup.Language);

    private Failure? SizeError(int length) =>
        length > maxFileBytes
            ? Invalid($"A static file must have at most {maxFileBytes} bytes, the option MaxFileBytes of TemplateFileOptions. It has {length}.")
            : null;

    private static Failure? LanguageError(string? language) =>
        language is { Length: > 0 } && CultureNames.IsKnown(language)
            ? null
            : Invalid(
                language is not null && CultureNames.OtherSpellingOf(language) is { } spelling
                    ? $"The language {language} must be spelled as the name of its culture: {spelling}."
                    : $"The language must be the name of a known culture, for example en or hu-HU. The language {language} is not.");

    private static Failure NoStore() => new(
        FailureTypes.NotFound,
        "No template store is registered for this tenant. The key with no tenant uses the store of UseTemplateStore, UseEmbeddedTemplates, or UseFileTemplates, and a tenant uses the store of UseTenantTemplateStore or UseTenantFileTemplates.");

    private static Failure Invalid(string message) => new(FailureTypes.ValidationFailed, message);
}
