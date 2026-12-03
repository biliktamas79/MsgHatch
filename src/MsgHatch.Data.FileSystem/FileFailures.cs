using System.Text.Json;
using MsgHatch.Domain.Failures;

namespace MsgHatch.Data.FileSystem;

/// <summary>
/// The boundary of the file operations of the stores: a store returns an <see cref="Error"/>, and does not throw. A file
/// system failure gives <see cref="Errors.Unavailable"/>, and a file that a person changed into invalid JSON gives
/// <see cref="Errors.SerializationFailed"/>. A file of a newer format version gives <see cref="Errors.UnsupportedVersion"/> (D376).
/// A name of more than 255 characters gives <see cref="Errors.ValidationFailed"/>, because a retry cannot store it (D385).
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
        if (path.Split(_separators).Any(static name => name.Length > _maxNameLength))
        {
            throw new PathTooLongException($"A file or folder name of the store has more than {_maxNameLength} characters.");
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

    private static Error? ErrorOf(Exception exception) => exception switch
    {
        PathTooLongException => new Error(Errors.ValidationFailed, exception.Message, exception),
        IOException or UnauthorizedAccessException => new Error(Errors.Unavailable, exception.Message, exception),
        JsonException => new Error(Errors.SerializationFailed, exception.Message, exception),
        InvalidDataException => new Error(Errors.UnsupportedVersion, exception.Message, exception),
        _ => null,
    };
}
