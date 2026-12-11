using MsgHatch.Domain.Delivery;
using MsgHatch.Tests.Unit.Contracts;
using MsgHatch.Tests.Unit.TestTypes;

namespace MsgHatch.Tests.Unit.Inbox;

/// <summary>The test data of the inbox composite: the messages of the in-memory store of each key. Each test gets new stores.</summary>
public sealed class TenantInboxStoreTestData(TenantTestStores stores) : IInboxStoreTestData
{
    public ValueTask ResetAsync(CancellationToken ct) => ValueTask.CompletedTask;

    public ValueTask<IReadOnlyList<ReceivedMessage>> GetStoredAsync(CancellationToken ct) =>
        ValueTask.FromResult<IReadOnlyList<ReceivedMessage>>([.. stores.InboxStores.SelectMany(static store => store.GetMessages())]);
}
