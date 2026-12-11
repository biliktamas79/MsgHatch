namespace MsgHatch.AdminUI.Blazor;

// Razor writes no sealed class and no XML comment of a component, so these parts seal each component of the package
// (D380), and the Razor comment of each component describes it.
#pragma warning disable CS1591
public sealed partial class AdminActions;
public sealed partial class AdminDialog;
public sealed partial class AdminEditPage;
public sealed partial class AdminList<TItem>;
public sealed partial class AdminListPage;
public sealed partial class AdminPager;
public sealed partial class ChannelEditPage;
public sealed partial class ChannelHistoryDialog;
public sealed partial class ChannelListPage;
public sealed partial class ChannelPauseDialog;
public sealed partial class ChannelStateBadge;
public sealed partial class ChannelViewPage;
public sealed partial class CursorPager;
public sealed partial class DeleteDialog;
public sealed partial class DeliveryBulkActions;
public sealed partial class DeliveryResultAlert;
public sealed partial class DeliveryStatusBadge;
public sealed partial class FailureAlert;
public sealed partial class InboxListPage;
public sealed partial class LiveTrafficPage;
public sealed partial class MessageContentPanel;
public sealed partial class MessageTypeEditPage;
public sealed partial class MessageTypeListPage;
public sealed partial class OutboxListPage;
public sealed partial class OutgoingMessagePage;
public sealed partial class ReceivedMessagePage;
public sealed partial class RegistryEntryFields;
public sealed partial class TenantEditPage;
public sealed partial class TenantListPage;
public sealed partial class TrafficPage;
