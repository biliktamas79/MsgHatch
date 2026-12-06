using System.Text.Json;
using MsgHatch.Domain.Failures;

namespace MsgHatch.Data.FileSystem;

/// <summary>
/// The boundary of the file operations of the stores: a store returns an <see cref="Error"/>, and does not throw. A file
/// system failure gives <see cref="Errors.Unavailable"/>, and a file that a person changed into invalid JSON gives
/// <see cref="Errors.SerializationFailed"/>. A file of a newer format version gives <see cref="Errors.UnsupportedVersion"/> (D376).
/// A name of more than 255 characters gives <see cref="Errors.ValidationFailed"/>, because a retry cannot store it (D385).
/// The error of a file that a store cannot read names the file by its name, with no folder path, so that a person can find
/// it (D397, D490). The message of each error of an exception holds the name of the exception type and its
/// <see cref="Exception.HResult"/>, never the text of the exception (D490). A fixed sentence of the cause comes first for a
/// refused access, a failed file operation, and a name that is too long (D496). An <see cref="InvalidDataException"/> keeps
/// its message, because the library throws it with its own text.
/// </summary>
internal static class FileFailures
{
    private const int _maxNameLength = 255;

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

    public static Error? Run(Func<Error?> operation)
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

    public static ErrorOr<T> Run<T>(Func<ErrorOr<T>> operation)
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
    public static ErrorOr<T> InFile<T>(this ErrorOr<T> read, string path) => read.IsError ? InFile(read.Error!, path) : read;

    /// <summary>Names the file in the error of a read of the file, and gives the fix for a file with invalid JSON or an invalid value.</summary>
    public static Error InFile(Error error, string path) => error with
    {
        Message = error.Exception is JsonException or ArgumentException
            ? InvalidJson(path, error.Message)
            : $"The file store cannot read the file {Path.GetFileName(path)}. {error.Message}",
    };

    /// <summary>Runs a read of the JSON of a file, and names the file in a <see cref="JsonException"/> of the read.</summary>
    /// <exception cref="JsonException">The file holds invalid JSON.</exception>
    public static T ReadJson<T>(string path, Func<T> read)
    {
        try
        {
            return read();
        }
        catch (JsonException exception)
        {
            throw new JsonException(
                InvalidJson(path, exception.Message), exception.Path, exception.LineNumber, exception.BytePositionInLine, exception);
        }
    }

    private static string InvalidJson(string path, string? reason) =>
        $"The file store cannot read the JSON of the file {Path.GetFileName(path)}. Correct the file, or move it out of the folder of the store. {reason}";

    private static Error? ErrorOf(Exception exception) => exception switch
    {
        PathTooLongException => new Error(
            Errors.ValidationFailed,
            $"A file or folder name of the file store must have at most {_maxNameLength} characters, the limit of NTFS, ext4, and APFS. "
            + $"The name comes from an id, so use a shorter id (D385). {StoreErrorTexts.WithHResult(exception)}",
            exception),
        UnauthorizedAccessException => new Error(
            Errors.Unavailable,
            $"The user of the process must have read and write access to the folder of the file store. {StoreErrorTexts.WithHResult(exception)}",
            exception),
        IOException => new Error(Errors.Unavailable, $"A file operation of the file store failed. {StoreErrorTexts.WithHResult(exception)}", exception),
        JsonException json => new Error(Errors.SerializationFailed, StoreErrorTexts.OfJson(json), exception),
        InvalidDataException => new Error(Errors.UnsupportedVersion, exception.Message, exception),
        _ => null,
    };
}
