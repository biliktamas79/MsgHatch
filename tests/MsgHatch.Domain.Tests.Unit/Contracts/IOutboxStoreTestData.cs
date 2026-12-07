using MsgHatch.Domain.Delivery;

namespace MsgHatch.Domain.Tests.Unit.Contracts;

/// <summary>
/// What the outbox store interfaces cannot do: reset the storage, and read the stored state back. Test data that owns its
/// storage implements <see cref="IAsyncDisposable"/>, and the contract class disposes it at the end of a test in place of
/// the last reset.
/// </summary>
public interface IOutboxStoreTestData
{
    ValueTask ResetAsync(CancellationToken ct);

    ValueTask<IReadOnlyList<OutgoingMessage>> GetStoredAsync(CancellationToken ct);

    ValueTask<IReadOnlyList<PublishTry>> GetTriesAsync(Guid outgoingMessageId, CancellationToken ct);
}
