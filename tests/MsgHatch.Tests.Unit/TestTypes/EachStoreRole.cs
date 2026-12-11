using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Inbox;
using MsgHatch.Domain.Outbox;

namespace MsgHatch.Tests.Unit.TestTypes;

/// <summary>Each role of the outbox (D551) in one interface, so that one substitute is a store with each role of its side.</summary>
public interface IEachOutboxRole : IOutboxDispatchStore, IOutboxHousekeepingStore, IChannelStateStore, IStoreHealthCheck
{
}

/// <summary>Each role of the inbox (D551) in one interface, so that one substitute is a store with each role of its side.</summary>
public interface IEachInboxRole : IInboxDispatchStore, IInboxHousekeepingStore, IStoreHealthCheck
{
}
