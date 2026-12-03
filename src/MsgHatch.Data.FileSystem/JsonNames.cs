using System.Text.Json;
using MsgHatch.Domain.Failures;

namespace MsgHatch.Data.FileSystem;

/// <summary>
/// Reads a name id, for example a channel, from a JSON string. A null or invalid name is invalid JSON, so the file
/// boundary gives <c>Errors.SerializationFailed</c> for it, with a text that names the id type and the broken rule.
/// </summary>
internal static class JsonNames
{
    public static T Read<T>(string? name, string idType, Func<string?, ErrorOr<T>> create)
    {
        var id = create(name);
        return id.IsError ? throw new JsonException($"A {idType} in the file is not valid. {id.Error!.Message}") : id.Value;
    }
}
