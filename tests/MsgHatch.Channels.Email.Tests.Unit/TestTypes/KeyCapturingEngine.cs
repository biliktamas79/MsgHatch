using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Templates;
using MsgHatch.Templates.Tests.Unit.TestTypes;

namespace MsgHatch.Channels.Email.Tests.Unit.TestTypes;

/// <summary>An engine of another type, which keeps its tenant key, for the registration with another engine. It finds no template.</summary>
public sealed class KeyCapturingEngine(TenantKey key) : ITemplateEngine<OrderEmail>
{
    public TenantKey Key { get; } = key;

    public ValueTask<FailureOr<ITemplate<OrderEmail>>> PrepareAsync(TemplateRequest request, CancellationToken ct) =>
        ValueTask.FromResult<FailureOr<ITemplate<OrderEmail>>>(new Failure(FailureTypes.NotFound));

    public ValueTask<FailureOr<IReadOnlyList<TemplateIssue>>> CheckAsync(TemplateLookup lookup, string text, CancellationToken ct) =>
        ValueTask.FromResult(FailureOr<IReadOnlyList<TemplateIssue>>.ForValue([]));

    public ValueTask<FailureOr<string>> RenderAsync(TemplateLookup lookup, string text, OrderEmail payload, CancellationToken ct) =>
        ValueTask.FromResult<FailureOr<string>>(new Failure(FailureTypes.NotFound));
}
