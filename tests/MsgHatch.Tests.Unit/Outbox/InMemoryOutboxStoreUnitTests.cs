using MsgHatch.Domain.Outbox;
using MsgHatch.Tests.Unit.Contracts;

namespace MsgHatch.Tests.Unit.Outbox;

public sealed class InMemoryOutboxStoreUnitTests()
    : OutboxStoreTestsBase<InMemoryOutboxStore>(
        StoreRoles.OfOutbox(new InMemoryOutboxStore()),
        static (store, key) => store.For(key),
        static store => new InMemoryOutboxStoreTestData(store));
