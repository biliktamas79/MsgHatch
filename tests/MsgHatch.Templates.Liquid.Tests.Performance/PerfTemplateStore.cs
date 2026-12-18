using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Templates;

namespace MsgHatch.Templates.Liquid.Tests.Performance;

/// <summary>
/// The template store of the Liquid benchmarks, with the texts of the email benchmarks in Liquid syntax. It gives one
/// fixed subject, one fixed html body, a subject that renders the partial <c>Items</c>, and that partial, so each lookup
/// after the first is a hit of the parsed template cache. The subject with the partial renders the same text as the
/// subject. With <see cref="NewVersions"/>, it gives a new version of the part for each lookup, from versions that it
/// made before the measurement, so each lookup is a miss and the store allocates nothing. It has no text body.
/// </summary>
public sealed class PerfTemplateStore : ITemplateStore
{
    public static readonly MessageType Type = new("Perf");

    /// <summary>The part name of the subject that renders the partial <c>Items</c>.</summary>
    public const string SubjectWithPartial = "subjectWithPartial";

    private const string _partialName = "Items";

    private static readonly string[] _texts =
    [
        "Order {{ Name }}: {{ Count }} items",
        "<p>Hello {{ Name }},</p><p>Your order has {{ Count }} items for {{ Amount }} EUR.</p>",
        "Order {{ Name }}: {% render 'Items' %}",
    ];

    private static readonly ValueTask<FailureOr<TemplateSource?>> _partial = ValueTask.FromResult(FailureOr<TemplateSource?>.ForValue(
        new TemplateSource(new TemplateKey($"perf:partial:{_partialName}", 1), "{{ Count }} items")));

    private static readonly ValueTask<FailureOr<TemplateSource?>> _missing = ValueTask.FromResult(FailureOr<TemplateSource?>.ForValue(null));

    private readonly ValueTask<FailureOr<TemplateSource?>>[][] _sources;
    private int _next;

    private PerfTemplateStore(int versions, string id)
    {
        _sources = [.. Enumerable.Range(1, versions).Select(version => (ValueTask<FailureOr<TemplateSource?>>[])
            [.. _texts.Select((text, part) => ValueTask.FromResult(FailureOr<TemplateSource?>.ForValue(
                new TemplateSource(new TemplateKey($"{id}:{part}", version), text))))])];
    }

    /// <summary>A store with one template, which never changes.</summary>
    public static PerfTemplateStore OneVersion() => new(1, "perf:fixed");

    /// <summary>A store that gives a new version for each of the next <paramref name="lookups"/> lookups.</summary>
    public static PerfTemplateStore NewVersions(int lookups) => new(lookups, $"perf:changing:{Guid.NewGuid():N}");

    public ValueTask<FailureOr<TemplateFile?>> FindFileAsync(TemplateLookup lookup, CancellationToken ct) =>
        ValueTask.FromResult(FailureOr<TemplateFile?>.ForValue(null));

    public ValueTask<FailureOr<TemplateSource?>> FindAsync(TemplateLookup lookup, CancellationToken ct)
    {
        if (lookup.Type == TemplatePartials.Type)
        {
            return lookup.Part == _partialName ? _partial : _missing;
        }

        var part = lookup.Part switch
        {
            "subject" => 0,
            SubjectWithPartial => 2,
            _ => lookup.Kind == TemplatePartKind.Html ? 1 : -1,
        };
        if (part < 0)
        {
            return _missing;
        }

        return _sources.Length == 1 ? _sources[0][part] : _sources[_next++ % _sources.Length][part];
    }
}
