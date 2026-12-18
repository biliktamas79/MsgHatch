using System.Text.Json.Nodes;

namespace MsgHatch.Data.FileSystem.Tests.Unit.TestTypes;

/// <summary>Shared by the file store tests: a new temporary root folder, and the message files under it.</summary>
public static class StoreFolders
{
    /// <summary>A new temporary root folder, which exists, because a file store never creates its root folder.</summary>
    public static string New() => Directory.CreateDirectory(Missing()).FullName;

    /// <summary>A new path of a root folder that does not exist, for example a volume that is not mounted.</summary>
    public static string Missing() => Path.Combine(Path.GetTempPath(), "msghatch-tests", Guid.NewGuid().ToString("N"));

    /// <summary>The message files of one store, in its folder and in its test folder, in the order of their names.</summary>
    public static IEnumerable<string> MessageFiles(string rootPath, string store) =>
        new[] { Path.Combine(rootPath, store), Path.Combine(rootPath, "test", store) }
            .Where(Directory.Exists)
            .SelectMany(static folder => Directory.EnumerateFiles(folder, "*.json", SearchOption.AllDirectories))
            .Where(static path => Path.GetFileName(path) != "down.json")
            .OrderBy(Path.GetFileName, StringComparer.Ordinal);

    /// <summary>Opens the message file of an id for a read, with the sharing of <paramref name="share"/>, as another process holds it.</summary>
    public static FileStream HoldMessageFile(string rootPath, string store, Guid id, FileShare share) =>
        new(
            MessageFiles(rootPath, store).Single(path => path.Contains(id.ToString("D"), StringComparison.Ordinal)),
            FileMode.Open, FileAccess.Read, share);

    /// <summary>Removes one member of the object <c>delivery</c> from the JSON of a message file.</summary>
    public static void RemoveDeliveryMember(string path, string member)
    {
        var root = JsonNode.Parse(File.ReadAllText(path))!;
        root["delivery"]!.AsObject().Remove(member);
        File.WriteAllText(path, root.ToJsonString());
    }

    /// <summary>The folder of a file, relative to the root folder, for example <c>inbox/pending</c>.</summary>
    public static string RelativeFolderOf(string rootPath, string path) => Path.GetRelativePath(rootPath, Path.GetDirectoryName(path)!);

    /// <summary>Deletes the root folder with its files, also a file in its place, and creates it again empty.</summary>
    public static void Reset(string rootPath)
    {
        Delete(rootPath);
        Directory.CreateDirectory(rootPath);
    }

    public static void Delete(string rootPath)
    {
        if (Directory.Exists(rootPath))
        {
            Directory.Delete(rootPath, recursive: true);
        }

        if (File.Exists(rootPath))
        {
            File.Delete(rootPath);
        }
    }

    /// <summary>Puts a file where the root folder of a store must be, so that each folder operation of the store fails.</summary>
    public static void BlockWithAFile(string rootPath)
    {
        Delete(rootPath);
        Directory.CreateDirectory(Path.GetDirectoryName(rootPath)!);
        File.WriteAllText(rootPath, "not a folder");
    }
}
