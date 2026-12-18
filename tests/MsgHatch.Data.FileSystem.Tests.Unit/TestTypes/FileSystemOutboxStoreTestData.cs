using System.Text.Json;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Persistence;
using MsgHatch.Tests.Unit.Contracts;
using MsgHatch.Tests.Unit.TestTypes;

namespace MsgHatch.Data.FileSystem.Tests.Unit.TestTypes;

/// <summary>
/// The test data of the file outbox store: it reads the message files in the order of their names, and the property
/// <c>tries</c> of a file in the format of section 4.5. A reset empties the root folder, and a dispose deletes it.
/// </summary>
public sealed class FileSystemOutboxStoreTestData(FileSystemOutboxStore store) : IOutboxStoreTestData, IAsyncDisposable
{
    private readonly MsgHatchJson _json = new(TestContentTypes.ARegistry());

    public ValueTask ResetAsync(CancellationToken ct)
    {
        StoreFolders.Reset(store.RootPath);
        return ValueTask.CompletedTask;
    }

    public ValueTask DisposeAsync()
    {
        StoreFolders.Delete(store.RootPath);
        return ValueTask.CompletedTask;
    }

    public ValueTask<IReadOnlyList<OutgoingMessage>> GetStoredAsync(CancellationToken ct) =>
        ValueTask.FromResult<IReadOnlyList<OutgoingMessage>>(
            [.. StoreFolders.MessageFiles(store.RootPath, "outbox").Select(path => _json.DeserializeOutgoing(File.ReadAllBytes(path)).Value)]);

    public ValueTask<IReadOnlyList<PublishTry>> GetTriesAsync(Guid outgoingMessageId, CancellationToken ct)
    {
        var path = StoreFolders.MessageFiles(store.RootPath, "outbox")
            .Single(path => path.EndsWith($"_{outgoingMessageId:D}.json", StringComparison.Ordinal));
        using var file = JsonDocument.Parse(File.ReadAllBytes(path));
        return ValueTask.FromResult<IReadOnlyList<PublishTry>>(
            [.. file.RootElement.GetProperty("tries").EnumerateArray().Select(element => TryOf(outgoingMessageId, element))]);
    }

    private static PublishTry TryOf(Guid outgoingMessageId, JsonElement element) =>
        new()
        {
            OutgoingMessageId = outgoingMessageId,
            TryNumber = element.GetProperty("tryNumber").GetInt32(),
            StartedAtUtc = element.GetProperty("startedAtUtc").GetDateTime(),
            FinishedAtUtc = element.GetProperty("finishedAtUtc").GetDateTime(),
            Outcome = Enum.Parse<PublishOutcome>(element.GetProperty("outcome").GetString()!),
            ProviderMessageId = element.GetProperty("providerMessageId").GetString(),
            ErrorCode = element.GetProperty("errorCode").ValueKind == JsonValueKind.Null ? null : element.GetProperty("errorCode").GetInt32(),
            ErrorName = element.GetProperty("errorName").GetString(),
            ErrorMessage = element.GetProperty("errorMessage").GetString(),
        };
}
