using MsgHatch.Domain.Dispatch;

namespace MsgHatch.Dispatch.NamedPipes;

/// <summary>
/// The pipe of each topic (D192). On Linux, the pipe is a socket in the folder of the user of <c>XDG_RUNTIME_DIR</c>,
/// which only the user can write, so another local user cannot take the name first (D385). With no such folder, and on
/// Windows and macOS, the pipe name has no folder.
/// </summary>
internal static class PipeNames
{
    public static string Of(string prefix, DispatchTopic topic) =>
        RuntimeFolderOfTheUser() is { } folder ? Path.Combine(folder, NameOf(prefix, topic)) : NameOf(prefix, topic);

    // On Linux and macOS, .NET makes the pipe of a name the Unix domain socket {temp folder}CoreFxPipe_{name}, and uses
    // a rooted name as the path of the socket (checked facts of phase 21 and phase 64 in the roadmap).
    public static string UnixSocketPathOf(string pipeName) =>
        Path.IsPathRooted(pipeName) ? pipeName : Path.Combine(Path.GetTempPath(), "CoreFxPipe_" + pipeName);

    private static string NameOf(string prefix, DispatchTopic topic) => $"{prefix}.{topic.Name.Replace(':', '.')}";

    // The XDG Base Directory Specification: a folder of the user with the mode 0700, and a path that is not absolute is not valid.
    private static string? RuntimeFolderOfTheUser() =>
        OperatingSystem.IsLinux() && Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR") is { } folder && Path.IsPathRooted(folder)
            ? folder
            : null;
}
