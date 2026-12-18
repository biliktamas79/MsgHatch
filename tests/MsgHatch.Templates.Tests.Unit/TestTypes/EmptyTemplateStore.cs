using MsgHatch.Domain.Failures;
using MsgHatch.Templates;

namespace MsgHatch.Templates.Tests.Unit.TestTypes;

/// <summary>A shared template store with no template, for the tests of the generic setup method.</summary>
public sealed class EmptyTemplateStore : ITemplateStore
{
    public ValueTask<FailureOr<TemplateSource?>> FindAsync(TemplateLookup lookup, CancellationToken ct) =>
        ValueTask.FromResult(FailureOr<TemplateSource?>.ForValue(null));

    public ValueTask<FailureOr<TemplateFile?>> FindFileAsync(TemplateLookup lookup, CancellationToken ct) =>
        ValueTask.FromResult(FailureOr<TemplateFile?>.ForValue(null));
}
