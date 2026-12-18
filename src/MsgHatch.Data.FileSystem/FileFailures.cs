using System.Text.Json;
using MsgHatch.Domain.Failures;

namespace MsgHatch.Data.FileSystem;

/// <summary>
/// The boundary of the file operations of the stores: a store returns a <see cref="Failure"/>, and does not throw. A file
/// system failure gives <see cref="FailureTypes.Unavailable"/>, and a file that a person changed into invalid JSON gives
/// <see cref="FailureTypes.SerializationFailed"/>. A file of a newer format version gives <see cref="FailureTypes.UnsupportedVersion"/> (D376).
/// A name of more than 255 characters gives <see cref="FailureTypes.ValidationFailed"/>, because a retry cannot store it (D385).
/// The error of a file that a store cannot read names the file by its path inside the store, the path relative to the root
/// folder of the store with <c>/</c> between its parts, so that a person can find it, and holds no folder of the machine
/// (D397, D499). A path that is not under the root folder gives only the file name. A file with invalid JSON gives one form
/// for each read: "The file store cannot read the JSON of the file {file}. Correct the file, or move it out of the folder of
/// the store.", and then the type and the position of the JSON error (D498). The message of each error of an exception holds
/// the name of the exception type and its <see cref="Exception.HResult"/>, never the text of the exception (D490). A fixed
/// sentence of the cause comes first for a refused access, a failed file operation, and a name that is too long. The sentence of
/// a name that is too long gives both fixes, a shorter id or a shorter root folder, because the operating system also throws
/// <see cref="PathTooLongException"/> for a whole path that is too long (D496). An <see cref="InvalidDataException"/> keeps
/// its message, because the library throws it with its own text.
/// </summary>
internal static class FileFailures
{
    private const int _maxNameLength = 255;

    private const string _messageOfTheFile = "MsgHatch.FileStore.MessageOfTheFile";

    private static readonly char[] _separators = [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar];

    /// <summary>
    /// Throws <see cref="PathTooLongException"/> when a file or folder name of the path has more than 255 characters, the
    /// limit of NTFS, ext4, and APFS. Windows gives no such exception for a long name, so a store checks a path before it
    /// writes a file of an id (D385).
    /// </summary>
    public static void ThrowIfANameIsTooLong(string path)
    {
        var longest = path.Split(_separators).Max(static name => name.Length);
        if (longest > _maxNameLength)
        {
            throw new PathTooLongException(
                $"A file or folder name of the store must have at most {_maxNameLength} characters, the limit of NTFS, ext4, and APFS. "
                + $"The longest name of the path has {longest} characters. The name comes from an id, so use a shorter id (D385).");
        }
    }

    /// <summary>
    /// Runs an operation of a store on its root folder. The root folder must exist, and a store never creates it, because a
    /// missing root folder is often a volume that is not mounted (D619). So each operation on a missing root gives
    /// <see cref="FailureTypes.Unavailable"/>, and a retry succeeds after the mount. A store creates each folder below the root.
    /// </summary>
    public static Failure? Run(string root, Func<Failure?> operation) => MissingRoot(root) ?? Run(operation);

    /// <summary>Runs an operation of a store on its root folder, with the rule of the other overload with a root.</summary>
    public static FailureOr<T> Run<T>(string root, Func<FailureOr<T>> operation) => MissingRoot(root) is { } missing ? missing : Run(operation);

    /// <summary>Gives <see cref="FailureTypes.Unavailable"/> when the root folder of a store does not exist, and null when it exists.</summary>
    public static Failure? MissingRoot(string root) =>
        Directory.Exists(root)
            ? null
            : new Failure(
                FailureTypes.Unavailable,
                "The root folder of the file store must exist, and the store never creates it, because a missing root folder is often a volume that is not mounted. Create the folder, mount the volume, or correct RootPath of the options of the store.");

    public static Failure? Run(Func<Failure?> operation)
    {
        try
        {
            return operation();
        }
        catch (Exception exception) when (ErrorOf(exception) is { } error)
        {
            return error;
        }
    }

    public static FailureOr<T> Run<T>(Func<FailureOr<T>> operation)
    {
        try
        {
            return operation();
        }
        catch (Exception exception) when (ErrorOf(exception) is { } error)
        {
            return error;
        }
    }

    /// <summary>Names the file in the error of a read of the file.</summary>
    public static FailureOr<T> InFile<T>(this FailureOr<T> read, string root, string path) => read.IsFailure ? InFile(read.Failure!, root, path) : read;

    /// <summary>Names the file in the error of a read of the file, and gives the fix for a file with invalid JSON or an invalid value.</summary>
    public static Failure InFile(Failure error, string root, string path) => error with
    {
        Message = error.Exception is JsonException or ArgumentException
            ? InvalidJson(root, path, error.Message)
            : $"The file store cannot read the file {FileOf(root, path)}. {error.Message}",
    };

    /// <summary>
    /// Runs a read of the JSON of a file. A <see cref="JsonException"/> of the read keeps the message of the file in its
    /// <see cref="Exception.Data"/>, and goes on to <see cref="Run{T}(Func{FailureOr{T}})"/>, so its error has the same sentence as an error of
    /// <see cref="InFile(Failure, string, string)"/> (D499, D503).
    /// </summary>
    /// <exception cref="JsonException">The file holds invalid JSON.</exception>
    public static T ReadJson<T>(string root, string path, Func<T> read)
    {
        try
        {
            return read();
        }
        catch (JsonException exception)
        {
            exception.Data[_messageOfTheFile] = InvalidJson(root, path, StoreErrorTexts.OfJson(exception));
            throw;
        }
    }

    /// <summary>
    /// The file of a message: the path inside the store, with <c>/</c> between its parts on each operating system, or the file
    /// name for a path that is not under the root folder (D499).
    /// </summary>
    public static string FileOf(string root, string path)
    {
        var relative = Path.GetRelativePath(root, path);
        return IsOutsideTheRoot(relative) ? Path.GetFileName(path) : relative.Replace(Path.DirectorySeparatorChar, '/');
    }

    private static bool IsOutsideTheRoot(string relative) =>
        Path.IsPathRooted(relative) || relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);

    private static string InvalidJson(string root, string path, string? reason) =>
        $"The file store cannot read the JSON of the file {FileOf(root, path)}. Correct the file, or move it out of the folder of the store. {reason}";

    private static Failure? ErrorOf(Exception exception) => exception switch
    {
        PathTooLongException => new Failure(
            FailureTypes.ValidationFailed,
            $"A file or folder name of the file store must have at most {_maxNameLength} characters, the limit of NTFS, ext4, and APFS, "
            + $"and the operating system also has a limit for the whole path. Use a shorter id or a shorter root folder (D385). {StoreErrorTexts.WithHResult(exception)}",
            exception),
        UnauthorizedAccessException => new Failure(
            FailureTypes.Unavailable,
            $"The user of the process must have read and write access to the folder of the file store. {StoreErrorTexts.WithHResult(exception)}",
            exception),
        IOException => new Failure(FailureTypes.Unavailable, $"A file operation of the file store failed. {StoreErrorTexts.WithHResult(exception)}", exception),
        JsonException json => new Failure(FailureTypes.SerializationFailed, json.Data[_messageOfTheFile] as string ?? StoreErrorTexts.OfJson(json), exception),
        InvalidDataException => new Failure(FailureTypes.UnsupportedVersion, exception.Message, exception),
        _ => null,
    };
}
