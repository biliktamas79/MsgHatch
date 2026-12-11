using System.Text;
using System.Text.Json;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Persistence;
using MsgHatch.Tests.Unit.Contracts;
using MsgHatch.Tests.Unit.TestTypes;
using static MsgHatch.Data.EFCore.Tests.Unit.TestTypes.SqliteTestDatabase;

namespace MsgHatch.Data.EFCore.Tests.Unit.TestTypes;

/// <summary>
/// The test data of the EF Core outbox store on SQLite: it reads the rows in the order of their insert as the document
/// that <see cref="MsgHatchJson"/> reads, and the column <c>Tries</c> in the format of section 4.5. A reset makes a new
/// file with the tables. The disposal deletes the file.
/// </summary>
public sealed class EntityFrameworkOutboxStoreTestData(SqliteTestDatabase database) : IOutboxStoreTestData, IAsyncDisposable
{
    private static readonly string _documents = $"""
        SELECT json_object(
            'schemaVersion', SchemaVersion,
            'delivery', json_object(
                'id', Id, 'status', Status, 'tryCount', TryCount, 'maxTryCount', MaxTryCount, 'createdAtUtc', {IsoTime("CreatedAtUtc")},
                'lastTryAtUtc', {IsoTime("LastTryAtUtc")}, 'nextTryAtUtc', {IsoTime("NextTryAtUtc")},
                'leaseUntilUtc', {IsoTime("LeaseUntilUtc")}, 'expiresAtUtc', {IsoTime("ExpiresAtUtc")}, 'lastError', LastError, 'claimCount', ClaimCount),
            'sourceMessageId', SourceMessageId, 'tenant', NULLIF(TenantId, ''), 'type', MessageType, 'channel', Channel,
            'target', json_object('kind', TargetKind, 'id', TargetId), 'contentType', ContentType,
            'contentVersion', ContentVersion, 'flags', Flags, 'traceParent', TraceParent, 'trace', json(Trace),
            'envelope', json(Content))
        FROM Outbox ORDER BY Sequence
        """;

    private readonly MsgHatchJson _json = new(TestContentTypes.ARegistry());

    public ValueTask ResetAsync(CancellationToken ct) => database.ResetAsync(database.Contexts, ct);

    public ValueTask DisposeAsync()
    {
        database.Dispose();
        return ValueTask.CompletedTask;
    }

    public ValueTask<IReadOnlyList<OutgoingMessage>> GetStoredAsync(CancellationToken ct) =>
        ValueTask.FromResult<IReadOnlyList<OutgoingMessage>>(
            [.. database.Rows(_documents).Select(row => _json.DeserializeOutgoing(Encoding.UTF8.GetBytes(row[0]!)).Value)]);

    public ValueTask<IReadOnlyList<PublishTry>> GetTriesAsync(Guid outgoingMessageId, CancellationToken ct)
    {
        using var array = JsonDocument.Parse(Assert.Single(database.Rows($"SELECT Tries FROM Outbox WHERE Id = '{outgoingMessageId:D}'"))[0]!);
        return ValueTask.FromResult<IReadOnlyList<PublishTry>>([.. array.RootElement.EnumerateArray().Select(element => TryOf(outgoingMessageId, element))]);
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
