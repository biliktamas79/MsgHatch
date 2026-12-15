using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace MsgHatch.Tests.Shared;

/// <summary>
/// The README check of D311. Each C# block of a package README equals a region <c>readme:name</c> of a test file, each
/// other checked block equals the file <c>Readme/name.language</c>, and each options table names each settable property
/// of its options class. The regions and the files come from the unit and the integration test project of the package
/// together, so a snippet of a step that needs a server stays in the integration project (D330). A region or a file in
/// both projects fails.
/// </summary>
internal static partial class ReadmeCheck
{
    private const string _projectDirectoryKey = "MsgHatch.TestProjectDirectory";
    private static readonly string[] _checkedLanguages = ["csharp", "json", "razor"];
    private static readonly string[] _testLevels = [".Tests.Unit", ".Tests.Integration"];

    /// <summary>A fenced block of a README that follows a snippet marker, or no marker when the name is null.</summary>
    public sealed record Block(string? Name, string Language, string Content);

    /// <summary>A source file of a non-C# snippet, for example <c>Readme/options.json</c>.</summary>
    public sealed record SnippetFile(string Language, string Content);

    /// <summary>Asserts that each snippet of the README of the package equals its source in a test project of the package.</summary>
    public static void AssertSnippets()
    {
        var projects = TestProjectsOfThePackage();
        Assert.Empty(FindSnippetFailures(File.ReadAllText(ReadmePath(TestProjectDirectory())), ReadRegions(projects), ReadSnippetFiles(projects)));
    }

    /// <summary>
    /// Asserts that each snippet of the root <c>README.md</c> of the repository equals its region in a test project of the
    /// package. A region that the root README does not name is no failure.
    /// </summary>
    public static void AssertRootSnippets()
    {
        var readme = File.ReadAllText(Path.Combine(TestProjectDirectory(), "..", "..", "README.md"));
        HashSet<string> names = [.. ReadBlocks(readme).Where(static block => block.Name is not null).Select(static block => block.Name!)];
        var regions = new Dictionary<string, string>(ReadRegions(TestProjectsOfThePackage()).Where(region => names.Contains(region.Key)), StringComparer.Ordinal);
        Assert.Empty(FindSnippetFailures(readme, regions, new Dictionary<string, SnippetFile>(StringComparer.Ordinal)));
    }

    /// <summary>Asserts that the README has one options table for each given type, and each table names each option.</summary>
    public static void AssertOptionsTables(params Type[] optionsTypes) =>
        Assert.Empty(FindOptionsFailures(File.ReadAllText(ReadmePath(TestProjectDirectory())), optionsTypes));

    /// <summary>The tags of the package, from the element <c>PackageTags</c> of its project file, in their order.</summary>
    public static string[] PackageTags()
    {
        var project = Path.TrimEndingDirectorySeparator(TestProjectDirectory());
        var package = TestLevelSuffixRegex().Replace(Path.GetFileName(project), string.Empty);
        return XDocument.Load(Path.Combine(project, "..", "..", "src", package, package + ".csproj")).Descendants("PackageTags").Single().Value.Split(';');
    }

    /// <summary>The text of the file <c>Readme/name.extension</c> of a test project of the package.</summary>
    public static string ReadSnippetFile(string fileName) =>
        File.ReadAllText(
            TestProjectsOfThePackage().Select(project => Path.Combine(project, "Readme", fileName)).FirstOrDefault(File.Exists)
            ?? Path.Combine(TestProjectDirectory(), "Readme", fileName));

    /// <summary>
    /// The settings of the JSON file <c>Readme/name.json</c> of the test project as configuration keys, for example
    /// <c>MsgHatch:Sqlite:ConnectionString</c>, with the index of an array item as a key part.
    /// </summary>
    public static Dictionary<string, string?> ReadSettings(string fileName)
    {
        using var document = JsonDocument.Parse(ReadSnippetFile(fileName));
        var settings = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        AddSettings(document.RootElement, prefix: null, settings);
        return settings;
    }

    private static void AddSettings(JsonElement element, string? prefix, Dictionary<string, string?> settings)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var property in element.EnumerateObject())
                {
                    AddSettings(property.Value, prefix is null ? property.Name : $"{prefix}:{property.Name}", settings);
                }

                break;
            case JsonValueKind.Array:
                var index = 0;
                foreach (var item in element.EnumerateArray())
                {
                    AddSettings(item, $"{prefix}:{index++}", settings);
                }

                break;
            case JsonValueKind.Null:
                settings[prefix!] = null;
                break;
            default:
                settings[prefix!] = element.ValueKind == JsonValueKind.String ? element.GetString() : element.GetRawText();
                break;
        }
    }

    /// <summary>The failures of the snippets of a README against the regions and the snippet files of its tests.</summary>
    public static IReadOnlyList<string> FindSnippetFailures(
        string readme, IReadOnlyDictionary<string, string> regions, IReadOnlyDictionary<string, SnippetFile> files)
    {
        var blocks = ReadBlocks(readme);
        var failures = new List<string>();
        foreach (var block in blocks.Where(b => b.Name is null && _checkedLanguages.Contains(b.Language)))
        {
            failures.Add($"A {block.Language} block has no snippet marker: {FirstLine(block.Content)}");
        }

        foreach (var block in blocks.Where(b => b.Name is not null))
        {
            failures.AddRange(CompareWithSource(block, regions, files));
        }

        var named = blocks.Where(b => b.Name is not null).ToLookup(b => b.Name!, StringComparer.Ordinal);
        failures.AddRange(regions.Keys
            .Where(name => !named[name].Any(b => b.Language == "csharp"))
            .Select(name => $"The region readme:{name} has no snippet."));
        failures.AddRange(files
            .Where(file => !named[file.Key].Any(b => b.Language == file.Value.Language))
            .Select(file => $"The file Readme/{file.Key}.{ExtensionOf(file.Value.Language)} has no snippet."));
        return failures;
    }

    /// <summary>The failures of the options tables of a README against the settable properties of the options types.</summary>
    public static IReadOnlyList<string> FindOptionsFailures(string readme, IReadOnlyCollection<Type> optionsTypes)
    {
        var tables = ReadOptionsTables(readme);
        var failures = new List<string>();
        foreach (var type in optionsTypes)
        {
            if (!tables.TryGetValue(type.Name, out var rows))
            {
                failures.Add($"The README has no options table of {type.Name}.");
                continue;
            }

            var options = SettablePropertyNames(type);
            failures.AddRange(options.Except(rows, StringComparer.Ordinal).Select(name => $"The table of {type.Name} has no row {name}."));
            failures.AddRange(rows.Except(options, StringComparer.Ordinal).Select(name => $"The table of {type.Name} names {name}, which is no option."));
        }

        failures.AddRange(tables.Keys
            .Where(name => optionsTypes.All(type => type.Name != name))
            .Select(name => $"The options table of {name} has no options type in the test."));
        return failures;
    }

    private static readonly string[] _packageHeadings = ["Install", "Quick start", "Links"];

    /// <summary>The names of the projects under <c>src</c> that have a README, for example <c>MsgHatch.Templates</c>.</summary>
    public static string[] SourceReadmeNames() =>
        [.. Directory.EnumerateDirectories(SourceDirectory())
            .Where(folder => File.Exists(Path.Combine(folder, "README.md")))
            .Select(folder => Path.GetFileName(folder))
            .Order(StringComparer.Ordinal)];

    /// <summary>The text of the README of a project under <c>src</c>.</summary>
    public static string ReadSourceReadme(string project) => File.ReadAllText(Path.Combine(SourceDirectory(), project, "README.md"));

    /// <summary>Whether the project under <c>src</c> is a NuGet package, so its README has the structure of a package README.</summary>
    public static bool IsPackage(string project) =>
        !XDocument.Load(Path.Combine(SourceDirectory(), project, project + ".csproj")).Descendants("IsPackable").Any(element => element.Value == "false");

    /// <summary>
    /// The failures of the structure of a README under <c>src</c>: a decision id, a review id, a section <c>Version history</c>, and for a
    /// package the headings <c>Install</c>, <c>Quick start</c>, and <c>Links</c> in this order, with <c>Links</c> as the last heading. A
    /// review id has 1 or 2 capital letters, a dash, and a number, so <c>UTF-8</c> and <c>SHA-256</c> are no review ids (D603).
    /// </summary>
    public static IReadOnlyList<string> FindStructureFailures(string readme, bool isPackage)
    {
        var text = Normalize(readme);
        var failures = new List<string>();
        failures.AddRange(DecisionIdRegex().Matches(text).Select(match => $"The README has the decision id {match.Value}."));
        failures.AddRange(ReviewIdRegex().Matches(text).Select(match => $"The README has the review id {match.Value}."));
        var headings = ReadHeadings(text);
        if (headings.Contains("Version history", StringComparer.Ordinal))
        {
            failures.Add("The README has a section Version history.");
        }

        if (isPackage)
        {
            int[] positions = [.. _packageHeadings.Select(heading => headings.IndexOf(heading))];
            if (positions.Contains(-1) || !positions.SequenceEqual(positions.Order()))
            {
                failures.Add("The README must have the headings Install, Quick start, and Links in this order.");
            }
            else if (positions[^1] != headings.Count - 1)
            {
                failures.Add("The heading Links must be the last heading of the README.");
            }
        }

        return failures;
    }

    private static List<string> ReadHeadings(string text)
    {
        var headings = new List<string>();
        var inCode = false;
        foreach (var line in text.Split('\n'))
        {
            if (line.StartsWith("```", StringComparison.Ordinal))
            {
                inCode = !inCode;
            }
            else if (!inCode && line.StartsWith("## ", StringComparison.Ordinal))
            {
                headings.Add(line[3..].Trim());
            }
        }

        return headings;
    }

    private static string SourceDirectory() => Path.GetFullPath(Path.Combine(TestProjectDirectory(), "..", "..", "src"));

    private static IEnumerable<string> CompareWithSource(
        Block block, IReadOnlyDictionary<string, string> regions, IReadOnlyDictionary<string, SnippetFile> files)
    {
        string? source = block.Language == "csharp"
            ? regions.GetValueOrDefault(block.Name!)
            : files.TryGetValue(block.Name!, out var file) && file.Language == block.Language ? file.Content : null;
        if (source is null)
        {
            yield return $"The snippet {block.Name} ({block.Language}) has no source.";
        }
        else if (Normalize(source) != Normalize(block.Content))
        {
            yield return $"The snippet {block.Name} differs from its source.\nREADME:\n{Normalize(block.Content)}\nSource:\n{Normalize(source)}";
        }
    }

    private static List<Block> ReadBlocks(string readme)
    {
        var text = Normalize(readme);
        return [.. FencedBlockRegex().Matches(text).Select(match => new Block(
            match.Groups["name"].Success ? match.Groups["name"].Value : null,
            match.Groups["language"].Value,
            match.Groups["content"].Value))];
    }

    private static Dictionary<string, HashSet<string>> ReadOptionsTables(string readme)
    {
        var tables = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        var lines = Normalize(readme).Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var marker = OptionsMarkerRegex().Match(lines[i]);
            if (!marker.Success)
            {
                continue;
            }

            var rows = lines.Skip(i + 1).SkipWhile(string.IsNullOrWhiteSpace).TakeWhile(line => line.StartsWith('|')).Skip(2);
            tables[marker.Groups["type"].Value] = [.. rows.Select(row => row.Split('|')[1].Trim().Trim('`'))];
        }

        return tables;
    }

    private static HashSet<string> SettablePropertyNames(Type type) =>
        [.. type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(property => property.SetMethod?.IsPublic == true || IsBindableCollection(property))
            .Select(property => property.Name)];

    private static bool IsBindableCollection(PropertyInfo property) =>
        property.GetMethod?.IsPublic == true
        && property.PropertyType != typeof(string)
        && typeof(System.Collections.IEnumerable).IsAssignableFrom(property.PropertyType);

    private static Dictionary<string, string> ReadRegions(IEnumerable<string> projects)
    {
        var regions = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var file in projects.SelectMany(static project => SourceFiles(project, "*.cs")))
        {
            foreach (Match match in RegionRegex().Matches(Normalize(File.ReadAllText(file))))
            {
                if (!regions.TryAdd(match.Groups["name"].Value, Dedent(match.Groups["content"].Value)))
                {
                    Assert.Fail($"The region readme:{match.Groups["name"].Value} is in the test projects of the package two times.");
                }
            }
        }

        return regions;
    }

    private static Dictionary<string, SnippetFile> ReadSnippetFiles(IEnumerable<string> projects)
    {
        var files = new Dictionary<string, SnippetFile>(StringComparer.Ordinal);
        foreach (var file in projects.Select(static project => Path.Combine(project, "Readme")).Where(Directory.Exists).SelectMany(Directory.GetFiles))
        {
            var language = LanguageOf(Path.GetExtension(file));
            if (!files.TryAdd(Path.GetFileNameWithoutExtension(file), new SnippetFile(language, File.ReadAllText(file))))
            {
                Assert.Fail($"The file Readme/{Path.GetFileName(file)} is in the test projects of the package two times.");
            }
        }

        return files;
    }

    /// <summary>This test project and the other test project of its package, the unit or the integration one, when it exists.</summary>
    private static string[] TestProjectsOfThePackage()
    {
        var project = Path.TrimEndingDirectorySeparator(TestProjectDirectory());
        var package = TestLevelSuffixRegex().Replace(Path.GetFileName(project), string.Empty);
        var folder = Path.GetDirectoryName(project)!;
        return
        [
            project,
            .. _testLevels
                .Select(level => Path.Combine(folder, package + level))
                .Where(other => !string.Equals(other, project, StringComparison.OrdinalIgnoreCase) && Directory.Exists(other)),
        ];
    }

    private static IEnumerable<string> SourceFiles(string project, string pattern) =>
        Directory.EnumerateFiles(project, pattern, SearchOption.AllDirectories)
            .Where(file => !Path.GetRelativePath(project, file).Split(Path.DirectorySeparatorChar).Any(part => part is "bin" or "obj"));

    private static string TestProjectDirectory() =>
        typeof(ReadmeCheck).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .Single(attribute => attribute.Key == _projectDirectoryKey).Value!;

    private static string ReadmePath(string project)
    {
        var testProject = Path.GetFileName(project.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        var package = TestLevelSuffixRegex().Replace(testProject, string.Empty);
        return Path.Combine(project, "..", "..", "src", package, "README.md");
    }

    private static string Dedent(string text)
    {
        var lines = text.Split('\n');
        var indent = lines.Where(line => line.Trim().Length > 0).Select(line => line.Length - line.TrimStart().Length).DefaultIfEmpty(0).Min();
        return string.Join('\n', lines.Select(line => line.Length >= indent ? line[indent..] : line.TrimStart()));
    }

    private static string Normalize(string text) =>
        string.Join('\n', text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n').Select(line => line.TrimEnd())).Trim('\n');

    private static string FirstLine(string text) => Normalize(text).Split('\n')[0];

    private static string LanguageOf(string extension) => extension.TrimStart('.') switch
    {
        "cs" => "csharp",
        var other => other,
    };

    private static string ExtensionOf(string language) => language == "csharp" ? "cs" : language;

    [GeneratedRegex(@"(?:^\[//\]: \# \(snippet: (?<name>[\w.-]+)\)\n+)?^```(?<language>\w+)\n(?<content>.*?)\n```$", RegexOptions.Singleline | RegexOptions.Multiline)]
    private static partial Regex FencedBlockRegex();

    [GeneratedRegex(@"^\[//\]: \# \(options: (?<type>\w+)\)$")]
    private static partial Regex OptionsMarkerRegex();

    [GeneratedRegex(@"^[ \t]*#region readme:(?<name>[\w.-]+)[ \t]*\n(?<content>.*?)\n[ \t]*#endregion", RegexOptions.Singleline | RegexOptions.Multiline)]
    private static partial Regex RegionRegex();

    [GeneratedRegex(@"\bD\d{1,3}\b")]
    private static partial Regex DecisionIdRegex();

    [GeneratedRegex(@"\b[A-Z]{1,2}-\d+\b")]
    private static partial Regex ReviewIdRegex();

    [GeneratedRegex(@"\.Tests\.(Unit|Integration)$")]
    private static partial Regex TestLevelSuffixRegex();
}
