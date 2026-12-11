using MsgHatch.Domain.Inbox;
using MsgHatch.Tests.Unit.Contracts;

namespace MsgHatch.Tests.Unit.Inbox;

public sealed class InMemoryInboxStoreUnitTests()
    : InboxStoreTestsBase<InMemoryInboxStore>(
        StoreRoles.OfInbox(new InMemoryInboxStore()),
        static (store, key) => store.For(key),
        static store => new InMemoryInboxStoreTestData(store));
