using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.Reflection;
using MsgHatch.Domain.Failures;

namespace MsgHatch.Templates;

/// <summary>
/// The template store of the embedded resources of an assembly (section 4.10). It reads the resources
/// <c>{prefix}.{file name}</c>, with the file names of <see cref="FileSystemTemplateStore"/>, and the template of a scope
/// as <c>{prefix}.{segment}.{file name}</c> with the segment of <see cref="ScopeFolders.SegmentOf"/>. These are the
/// names that MSBuild gives to the files of a folder and its scope folders. The template id is
/// <c>{assembly name}:{resource name}</c>, and the version is 0, because a resource does not change
/// while the process runs. So it caches each source that it finds for the life of the process. It keeps the names of the
/// resources, so a lookup of a template that is missing reads no resource, and the store keeps nothing for it (D385). It
/// is a shared template store only, because the resources are the same for all tenants.
/// </summary>
public sealed class EmbeddedResourceTemplateStore : ITemplateStore
{
    private readonly Assembly _assembly;
    private readonly string _prefix;
    private readonly FrozenSet<string> _names;
    private readonly ConcurrentDictionary<TemplateLookup, TemplateSource> _sources = new();

    /// <summary>Makes the store of the embedded resources of an assembly.</summary>
    /// <param name="assembly">The assembly with the resources.</param>
    /// <param name="prefix">The prefix of the resource names, for example <c>ExampleApp.Templates</c>.</param>
    public EmbeddedResourceTemplateStore(Assembly assembly, string prefix)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        ArgumentException.ThrowIfNullOrWhiteSpace(prefix);
        _assembly = assembly;
        _prefix = prefix;
        _names = assembly.GetManifestResourceNames().ToFrozenSet(StringComparer.Ordinal);
    }

    /// <summary>Gives the text of a version of an embedded template, which is always 0, because the build fixes the resources (D267).</summary>
    /// <param name="version">The version, which is 0.</param>
    /// <returns>The text <c>Built in</c>.</returns>
    public string RenderVersion(long version) => "Built in";

    /// <inheritdoc/>
    public ValueTask<FailureOr<TemplateSource?>> FindAsync(TemplateLookup lookup, CancellationToken ct)
    {
        try
        {
            return ValueTask.FromResult(FailureOr<TemplateSource?>.ForValue(_sources.TryGetValue(lookup, out var source) ? source : Read(lookup)));
        }
        catch (Exception exception) when (exception is IOException or BadImageFormatException)
        {
            return ValueTask.FromResult<FailureOr<TemplateSource?>>(new Failure(FailureTypes.Unavailable, exception.Message, exception));
        }
    }

    private TemplateSource? Read(TemplateLookup lookup)
    {
        var name = TemplateFiles.ResourceNameOf(_prefix, lookup);
        if (name is null || !_names.Contains(name))
        {
            return null;
        }

        using var stream = _assembly.GetManifestResourceStream(name);
        if (stream is null)
        {
            return null;
        }

        using var reader = new StreamReader(stream);
        return _sources.GetOrAdd(lookup, new TemplateSource(new TemplateKey($"{_assembly.GetName().Name}:{name}", 0), reader.ReadToEnd()));
    }
}
