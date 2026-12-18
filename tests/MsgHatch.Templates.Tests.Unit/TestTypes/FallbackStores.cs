using System.Text;
using MsgHatch.Domain.Failures;
using MsgHatch.Templates;
using NSubstitute;

namespace MsgHatch.Templates.Tests.Unit.TestTypes;

/// <summary>
/// Shared by the fallback tests of D123: a substitute for the tenant template store and one for the shared template
/// store. Each one gives a text and a file for each seeded lookup <c>{store}:{language}:{scope}</c>, for each part, with the
/// lookup as the text and as the id of the file, and records each lookup in the same form.
/// </summary>
public sealed class FallbackStores
{
    private readonly HashSet<string> _seeded;

    public FallbackStores(IEnumerable<string> seeded)
    {
        _seeded = [.. seeded];
        Tenant = StoreNamed("tenant");
        Shared = StoreNamed("shared");
    }

    public ITemplateStore Tenant { get; }

    public ITemplateStore Shared { get; }

    public List<string> Lookups { get; } = [];

    public Failure? TenantError { get; set; }

    private ITemplateStore StoreNamed(string name)
    {
        var store = Substitute.For<ITemplateStore>();
        store.FindAsync(default, default).ReturnsForAnyArgs(call =>
        {
            var lookup = call.ArgAt<TemplateLookup>(0);
            var text = $"{name}:{lookup.Language}:{lookup.Scope}";
            Lookups.Add(text);
            return ValueTask.FromResult<FailureOr<TemplateSource?>>(name == "tenant" && TenantError is not null ? TenantError : ResultOf(text));
        });
        store.FindFileAsync(default, default).ReturnsForAnyArgs(call =>
        {
            var lookup = call.ArgAt<TemplateLookup>(0);
            var text = $"{name}:{lookup.Language}:{lookup.Scope}";
            Lookups.Add(text);
            return ValueTask.FromResult<FailureOr<TemplateFile?>>(name == "tenant" && TenantError is not null ? TenantError : FileOf(text));
        });
        return store;
    }

    private FailureOr<TemplateFile?> FileOf(string text) =>
        FailureOr<TemplateFile?>.ForValue(_seeded.Contains(text) ? new TemplateFile(new TemplateKey(text, 0), Encoding.UTF8.GetBytes(text)) : null);

    private FailureOr<TemplateSource?> ResultOf(string text) =>
        FailureOr<TemplateSource?>.ForValue(
            _seeded.Contains(text)
                ? PlaceholderTemplateTestData.ASource(text)
                : null);
}
