using MsgHatch.Domain.Failures;

namespace MsgHatch.Data.FileSystem;

/// <summary>
/// The health check of a file store (D441): the root folder exists, and the process can create, read, and delete a probe
/// file in the folder of the store. The store creates its folder at its first write, so the check creates a missing
/// folder of the store too, and fails only for a missing root folder. The stores read only <c>*.json</c> files, so no
/// claim and no count reads a probe file.
/// </summary>
internal static class ProbeFile
{
    private static readonly byte[] _content = "probe"u8.ToArray();

    public static Failure? Check(string rootPath, string storeFolder) => FileFailures.Run(() =>
    {
        if (!Directory.Exists(rootPath))
        {
            return new Failure(FailureTypes.Unavailable, $"The root folder of the file store must exist. The folder {rootPath} does not exist. Create it, or correct RootPath of FileStoreOptions.");
        }

        Directory.CreateDirectory(storeFolder);
        var path = Path.Combine(storeFolder, $"{Guid.NewGuid():N}.probe");
        File.WriteAllBytes(path, _content);
        try
        {
            _ = File.ReadAllBytes(path);
            return null;
        }
        finally
        {
            File.Delete(path);
        }
    });
}
