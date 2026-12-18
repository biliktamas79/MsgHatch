using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Templates;

namespace MsgHatch.Templates.Tests.Unit.TestTypes;

/// <summary>A template store that keeps its tenant key, for the tests of the generic setup methods. It finds no template.</summary>
public sealed class KeyCapturingTemplateStore(TenantKey key) : ITemplateStore
{
    public TenantKey Key { get; } = key;

    public ValueTask<FailureOr<TemplateFile?>> FindFileAsync(TemplateLookup lookup, CancellationToken ct) =>
        ValueTask.FromResult(FailureOr<TemplateFile?>.ForValue(null));

    public ValueTask<FailureOr<TemplateSource?>> FindAsync(TemplateLookup lookup, CancellationToken ct) =>
        ValueTask.FromResult(FailureOr<TemplateSource?>.ForValue(null));
}
