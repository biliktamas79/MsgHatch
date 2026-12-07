namespace MsgHatch.Data.FileSystem.Tests.Unit.TestTypes;

/// <summary>
/// Shared by the file store tests: the id marker of an add that a stop of the process cut (D519). The marker holds 2 lines
/// with <c>\n</c> after each: the path of the temporary file and the path of the message file, relative to the folder of the
/// add, with <c>/</c> between their parts.
/// </summary>
public static class StoppedAdds
{
    /// <summary>The lines of a marker whose temporary file and message file do not exist.</summary>
    public const string GoneAdd = "pending/0f8e7d6c5b4a39281706f5e4d3c2b1a0.tmp\npending/20300101000000000_0000000001_gone.json\n";

    /// <summary>
    /// Gives a stored message the state of an add that stopped before the rename: the message file is a temporary file
    /// again, and the marker has the 2 paths.
    /// </summary>
    public static void StopBeforeTheRename(string folder, string marker, string messageFile)
    {
        var temporary = TemporaryFileOf(messageFile);
        File.Move(messageFile, temporary);
        WriteMarker(marker, LinesOf(folder, temporary, messageFile));
    }

    /// <summary>Gives a stored message the state of an add that stopped after the rename: the marker still has the 2 paths.</summary>
    public static void StopAfterTheRename(string folder, string marker, string messageFile) =>
        WriteMarker(marker, LinesOf(folder, TemporaryFileOf(messageFile), messageFile));

    /// <summary>
    /// Writes the temporary file <c>{path}.tmp</c>, and a marker with the lines <c>{path}.tmp</c> and <c>{path}.json</c>
    /// with no change, also for a path that is not inside the folder.
    /// </summary>
    public static StoppedAdd StopAnAddAt(string folder, string marker, string path)
    {
        var stopped = new StoppedAdd(
            Path.GetFullPath(Path.Combine(folder, $"{path}.tmp")), Path.GetFullPath(Path.Combine(folder, $"{path}.json")));
        Directory.CreateDirectory(Path.GetDirectoryName(stopped.Temporary)!);
        File.WriteAllText(stopped.Temporary, "{}");
        WriteMarker(marker, $"{path}.tmp\n{path}.json\n");
        return stopped;
    }

    /// <summary>
    /// Holds the lock file of the take-overs in the folder of a marker, as another caller that takes a marker over (D535). The
    /// stream is the lock, so its dispose releases it.
    /// </summary>
    public static FileStream HoldTheTakeOverLock(string marker) =>
        new(Path.Combine(Path.GetDirectoryName(marker)!, "takeover.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);

    public static void WriteMarker(string marker, string lines)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(marker)!);
        File.WriteAllText(marker, lines);
    }

    private static string TemporaryFileOf(string messageFile) => Path.Combine(Path.GetDirectoryName(messageFile)!, $"{Guid.NewGuid():N}.tmp");

    private static string LinesOf(string folder, string temporary, string messageFile) =>
        $"{RelativeOf(folder, temporary)}\n{RelativeOf(folder, messageFile)}\n";

    private static string RelativeOf(string folder, string path) => Path.GetRelativePath(folder, path).Replace(Path.DirectorySeparatorChar, '/');
}

/// <summary>The full paths of the temporary file and the message file of a stopped add.</summary>
public sealed record StoppedAdd(string Temporary, string Message);
