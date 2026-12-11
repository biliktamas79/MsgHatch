using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;

namespace MsgHatch.Data.FileSystem;

/// <summary>
/// The JSON of a state row file and of a registry entry file with the version of its format (D376): the object of the
/// row or the entry with the first property <c>schemaVersion</c>. A file with no version is version 1. A newer version
/// gives <see cref="MsgHatch.Domain.Failures.FailureTypes.UnsupportedVersion"/> through <see cref="FileFailures"/>, so an older
/// instance never writes its format over a newer file.
/// </summary>
internal static class VersionedFile
{
    private const string _schemaVersion = "schemaVersion";
    private const int _currentSchemaVersion = 1;

    public static byte[] Write<T>(T value, JsonTypeInfo<T> json)
    {
        var file = JsonSerializer.SerializeToNode(value, json)!.AsObject();
        file.Insert(0, _schemaVersion, _currentSchemaVersion);
        return Encoding.UTF8.GetBytes(file.ToJsonString());
    }

    /// <exception cref="JsonException">The file holds no JSON object, or a version that is not a number.</exception>
    /// <exception cref="InvalidDataException">The version of the file is newer than the code.</exception>
    public static T Read<T>(Stream stream, JsonTypeInfo<T> json, string root, string path) => FileFailures.ReadJson(root, path, () =>
    {
        var file = JsonNode.Parse(stream) as JsonObject ?? throw new JsonException("The file must hold a JSON object.");
        var version = VersionOf(file);
        return version > _currentSchemaVersion
            ? throw new InvalidDataException(string.Create(
                CultureInfo.InvariantCulture,
                $"The schema version of the file {FileFailures.FileOf(root, path)} must be at most {_currentSchemaVersion}, the version of this code. It is {version}. Update the MsgHatch packages to the version that wrote the file."))
            : ReadParsedObject(file, json);
    });

    /// <summary>
    /// Reads the object that the parse of the file gave. The position of a JSON error of this read counts in the parsed object,
    /// not in the file, so the message of the file gets only the type name (D529).
    /// </summary>
    private static T ReadParsedObject<T>(JsonObject file, JsonTypeInfo<T> json)
    {
        try
        {
            return file.Deserialize(json)!;
        }
        catch (JsonException exception)
        {
            StoreErrorTexts.MarkAsOfAParsedPart(exception);
            throw;
        }
    }

    private static int VersionOf(JsonObject file) => file[_schemaVersion] switch
    {
        null => 1,
        JsonValue value when value.TryGetValue(out int version) => version,
        _ => throw new JsonException($"The {_schemaVersion} of the file must be a whole number."),
    };
}
