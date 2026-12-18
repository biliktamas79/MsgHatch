namespace MsgHatch.Data.FileSystem.Tests.Unit.TestTypes;

/// <summary>A new temporary root folder of a file attachment store, which a dispose deletes with its files.</summary>
public sealed class AttachmentFolder : IAsyncDisposable
{
    public string RootPath { get; } = Directory.CreateDirectory(StoreFolders.New()).FullName;

    /// <summary>The paths of the files under the root, relative to the root with <c>/</c>, in the order of their names.</summary>
    public IReadOnlyList<string> Files() =>
        Directory.Exists(RootPath)
            ? [.. Directory.EnumerateFiles(RootPath, "*", SearchOption.AllDirectories)
                .Select(path => Path.GetRelativePath(RootPath, path).Replace(Path.DirectorySeparatorChar, '/'))
                .Order(StringComparer.Ordinal)]
            : [];

    public ValueTask DisposeAsync()
    {
        StoreFolders.Delete(RootPath);
        return ValueTask.CompletedTask;
    }
}
