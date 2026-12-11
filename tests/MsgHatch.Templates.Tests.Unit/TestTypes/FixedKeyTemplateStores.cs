using MsgHatch.Domain.Failures;
using MsgHatch.Templates;
using NSubstitute;

namespace MsgHatch.Templates.Tests.Unit.TestTypes;

/// <summary>
/// A template store substitute that gives the source of each lookup of a dictionary, with its own key, or null. A test can
/// change a text with no new key, so the text shows whether a parse cache hit (D482, D491).
/// </summary>
public static class FixedKeyTemplateStores
{
    public static ITemplateStore With(Dictionary<TemplateLookup, TemplateSource> sources)
    {
        var store = Substitute.For<ITemplateStore>();
        store.FindAsync(default, default).ReturnsForAnyArgs(call =>
            ValueTask.FromResult(FailureOr<TemplateSource?>.ForValue(sources.GetValueOrDefault(call.ArgAt<TemplateLookup>(0)))));
        return store;
    }

    /// <summary>A key with a new id, so no other test has it.</summary>
    public static TemplateKey ANewKey() => new(Guid.NewGuid().ToString(), 1);
}
