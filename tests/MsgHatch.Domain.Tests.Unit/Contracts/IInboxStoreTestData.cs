using MsgHatch.Domain.Delivery;

namespace MsgHatch.Domain.Tests.Unit.Contracts;

/// <summary>
/// What the inbox store interfaces cannot do: reset the storage, and read the stored state back. Test data that owns its
/// storage implements <see cref="IAsyncDisposable"/>, and the contract class disposes it at the end of a test in place of
/// the last reset.
/// </summary>
public interface IInboxStoreTestData
{
    ValueTask ResetAsync(CancellationToken ct);

    ValueTask<IReadOnlyList<ReceivedMessage>> GetStoredAsync(CancellationToken ct);
}
