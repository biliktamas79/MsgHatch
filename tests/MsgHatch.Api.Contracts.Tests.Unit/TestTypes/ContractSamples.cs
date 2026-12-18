using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Routing;

namespace MsgHatch.Api.Contracts.Tests.Unit.TestTypes;

/// <summary>
/// One record of each body of the package with its literal JSON (D549, D550). A test writes the record and reads the JSON,
/// so a rename of a member or a change of its JSON name fails a test.
/// </summary>
public static class ContractSamples
{
    private static readonly Guid _id = new("7d2e4b1a-5c3f-5a9e-8b10-4f6a2d9c0e31");
    private static readonly Guid _source = new("0b6c1e2f-3a4d-4e5f-8a9b-0c1d2e3f4a5b");
    private static readonly DateTime _time = new(2030, 1, 1, 10, 0, 0, DateTimeKind.Utc);

    private const string _stateJson =
        """{"id":"7d2e4b1a-5c3f-5a9e-8b10-4f6a2d9c0e31","status":"Failed","tryCount":8,"maxTryCount":8,"createdAtUtc":"2030-01-01T10:00:00Z","lastTryAtUtc":"2030-01-01T10:31:00Z","nextTryAtUtc":"2030-01-01T10:32:00Z","leaseUntilUtc":null,"expiresAtUtc":null,"lastError":"Unavailable: Sending is paused.","claimCount":2}""";

    private const string _outgoingJson =
        $$"""{"delivery":{{_stateJson}},"sourceMessageId":"0b6c1e2f-3a4d-4e5f-8a9b-0c1d2e3f4a5b","tenant":null,"type":"OrderShipped","channel":"Email","target":{"kind":"User","id":"1"},"contentType":"Email:OrderShippedEmail","contentVersion":1,"flags":"None"}""";

    private const string _tryJson =
        """{"outgoingMessageId":"7d2e4b1a-5c3f-5a9e-8b10-4f6a2d9c0e31","tryNumber":1,"startedAtUtc":"2030-01-01T10:00:00Z","finishedAtUtc":"2030-01-01T10:00:01Z","outcome":"Succeeded","providerMessageId":"4FQX2","errorCode":null,"errorName":null,"errorMessage":null,"providerResponse":"2.0.0 Ok: queued as 4FQX2"}""";

    private const string _downJson =
        """{"reason":"Operator","sinceUtc":"2030-01-01T10:00:00Z","nextCheckAtUtc":null,"errorCode":null,"errorName":null,"note":"ticket 42"}""";

    private const string _stateRowJson =
        """{"channel":"Email","version":2,"kind":"Down","sinceUtc":"2030-01-01T10:00:00Z","previousKind":"Up","previousDurationMs":240000,"reason":"Errors","nextCheckAtUtc":"2030-01-01T10:01:00Z","errorCode":13,"errorName":"Unavailable","note":null}""";

    private const string _channelEntryJson =
        """{"channel":"Email","displayName":"Mail","description":null,"enabled":false,"revision":3,"lastModifiedAtUtc":"2030-01-01T10:00:00Z"}""";

    private const string _messageTypeEntryJson =
        """{"type":"OrderShipped","displayName":"Order shipped","description":null,"enabled":true,"disabledChannels":["Sms"],"revision":2,"lastModifiedAtUtc":"2030-01-01T10:00:00Z"}""";

    private const string _tenantJson =
        """{"tenant":"north","displayName":"North shops","description":null,"revision":3,"lastModifiedAtUtc":"2030-01-01T10:00:00Z"}""";

    private const string _countJson =
        """{"type":"OrderShipped","channel":"Email","status":"Pending","test":false,"count":5,"oldestDueAtUtc":"2030-01-01T10:00:00Z"}""";

    public static (PauseRequest Record, string Json) PauseRequest() =>
        (new PauseRequest("ticket 42"), """{"note":"ticket 42"}""");

    public static (PurgeRequest Record, string Json) PurgeRequest() =>
        (new PurgeRequest(_time, 500), """{"finishedBeforeUtc":"2030-01-01T10:00:00Z","maxCount":500}""");

    public static (InboxFilterRequest Record, string Json) InboxFilterRequest() =>
        (new InboxFilterRequest([_id], DeliveryStatus.Failed, "OrderShipped", _time, _time.AddDays(1), DueBeforeUtc: null, IncludeTest: true),
            """{"ids":["7d2e4b1a-5c3f-5a9e-8b10-4f6a2d9c0e31"],"status":"Failed","messageType":"OrderShipped","createdFromUtc":"2030-01-01T10:00:00Z","createdToUtc":"2030-01-02T10:00:00Z","dueBeforeUtc":null,"includeTest":true}""");

    public static (OutboxFilterRequest Record, string Json) OutboxFilterRequest() =>
        (new OutboxFilterRequest(
            Ids: null, DeliveryStatus.Pending, "OrderShipped", "Email", DeliveryTargetKind.User, "1", _source, CreatedFromUtc: null, CreatedToUtc: null,
            DueBeforeUtc: _time, IncludeTest: false),
            """{"ids":null,"status":"Pending","messageType":"OrderShipped","channel":"Email","targetKind":"User","targetId":"1","sourceMessageId":"0b6c1e2f-3a4d-4e5f-8a9b-0c1d2e3f4a5b","createdFromUtc":null,"createdToUtc":null,"dueBeforeUtc":"2030-01-01T10:00:00Z","includeTest":false}""");

    public static (ChannelEntryRequest Record, string Json) ChannelEntryRequest() =>
        (new ChannelEntryRequest(Enabled: false, Revision: 3, "Mail", Description: null), """{"enabled":false,"revision":3,"displayName":"Mail","description":null}""");

    public static (MessageTypeEntryRequest Record, string Json) MessageTypeEntryRequest() =>
        (new MessageTypeEntryRequest(Enabled: true, Revision: 2, "Order shipped", Description: null, ["Sms"]),
            """{"enabled":true,"revision":2,"displayName":"Order shipped","description":null,"disabledChannels":["Sms"]}""");

    public static (TenantEntryRequest Record, string Json) TenantEntryRequest() =>
        (new TenantEntryRequest(3, "North shops", Description: null), """{"revision":3,"displayName":"North shops","description":null}""");

    public static (ChannelStatusResponse Record, string Json) ChannelStatusResponse() =>
        (new ChannelStatusResponse
        {
            Id = "Email",
            Name = "Email",
            Features = ChannelFeatures.Languages | ChannelFeatures.RichText,
            Description = "Sends emails",
            Enabled = true,
            Down = ChannelDownResponse().Record,
            Pending = 3,
            PendingTest = 1,
            OldestDueAtUtc = _time,
        },
            $$"""{"id":"Email","name":"Email","features":"Languages, RichText","description":"Sends emails","enabled":true,"down":{{_downJson}},"pending":3,"pendingTest":1,"oldestDueAtUtc":"2030-01-01T10:00:00Z"}""");

    public static (MessageCountResponse Record, string Json) MessageCountResponse() =>
        (new MessageCountResponse { Type = "OrderShipped", Channel = "Email", Status = DeliveryStatus.Pending, Test = false, Count = 5, OldestDueAtUtc = _time }, _countJson);

    public static (TrafficReportResponse Record, string Json) TrafficReportResponse() =>
        (new TrafficReportResponse { Inbox = [], Outbox = [MessageCountResponse().Record] }, $$"""{"inbox":[],"outbox":[{{_countJson}}]}""");

    public static (ReceivedMessageSummaryResponse Record, string Json) ReceivedMessageSummaryResponse() =>
        (new ReceivedMessageSummaryResponse { Delivery = DeliveryStateBody().Record, Tenant = "north", Type = "OrderShipped", ContentVersion = 2, Flags = MessageFlags.Test },
            $$"""{"delivery":{{_stateJson}},"tenant":"north","type":"OrderShipped","contentVersion":2,"flags":"Test"}""");

    public static (OutgoingMessageSummaryResponse Record, string Json) OutgoingMessageSummaryResponse() =>
        (new OutgoingMessageSummaryResponse
        {
            Delivery = DeliveryStateBody().Record,
            SourceMessageId = _source,
            Tenant = null,
            Type = "OrderShipped",
            Channel = "Email",
            Target = DeliveryTargetBody().Record,
            ContentType = "Email:OrderShippedEmail",
            ContentVersion = 1,
            Flags = MessageFlags.None,
        },
            _outgoingJson);

    public static (MessagePageResponse<ReceivedMessageSummaryResponse> Record, string Json) MessagePageResponse() =>
        (new MessagePageResponse<ReceivedMessageSummaryResponse> { Items = [ReceivedMessageSummaryResponse().Record], Next = "2030-01-01T10:00:00.0000000Z_7d2e4b1a-5c3f-5a9e-8b10-4f6a2d9c0e31" },
            $$"""{"items":[{{ReceivedMessageSummaryResponse().Json}}],"next":"2030-01-01T10:00:00.0000000Z_7d2e4b1a-5c3f-5a9e-8b10-4f6a2d9c0e31"}""");

    public static (OutgoingMessageDetailResponse Record, string Json) OutgoingMessageDetailResponse() =>
        (new OutgoingMessageDetailResponse { Summary = OutgoingMessageSummaryResponse().Record, Trace = null, Tries = [PublishTryBody().Record] },
            $$"""{"summary":{{_outgoingJson}},"trace":null,"tries":[{{_tryJson}}]}""");

    public static (RegistryChannelResponse Record, string Json) RegistryChannelResponse() =>
        (new RegistryChannelResponse
        {
            Id = "Email",
            Name = "Mail",
            Description = "Sends emails",
            Features = ChannelFeatures.Languages,
            Enabled = false,
            Revision = 3,
            Current = ChannelStateResponse().Record,
            Entry = ChannelEntryResponse().Record,
        },
            $$"""{"id":"Email","name":"Mail","description":"Sends emails","features":"Languages","enabled":false,"revision":3,"current":{{_stateRowJson}},"entry":{{_channelEntryJson}}}""");

    public static (ChannelDownResponse Record, string Json) ChannelDownResponse() =>
        (new ChannelDownResponse { Reason = ChannelDownReason.Operator, SinceUtc = _time, NextCheckAtUtc = null, ErrorCode = null, ErrorName = null, Note = "ticket 42" }, _downJson);

    public static (ChannelStateResponse Record, string Json) ChannelStateResponse() =>
        (new ChannelStateResponse
        {
            Channel = "Email",
            Version = 2,
            Kind = ChannelStateKind.Down,
            SinceUtc = _time,
            PreviousKind = ChannelStateKind.Up,
            PreviousDurationMs = 240_000,
            Reason = ChannelDownReason.Errors,
            NextCheckAtUtc = _time.AddMinutes(1),
            ErrorCode = 13,
            ErrorName = "Unavailable",
            Note = null,
        },
            _stateRowJson);

    public static (ChannelCheckResponse Record, string Json) ChannelCheckResponse() =>
        (new ChannelCheckResponse { Channel = "Email", ErrorCode = 13, ErrorName = "Unavailable", Changed = true }, """{"channel":"Email","errorCode":13,"errorName":"Unavailable","changed":true}""");

    public static (RegistryMessageTypeResponse Record, string Json) RegistryMessageTypeResponse() =>
        (new RegistryMessageTypeResponse
        {
            Name = "OrderShipped",
            DisplayName = "Order shipped",
            Description = null,
            Channels = ["Email", "Sms"],
            Enabled = true,
            DisabledChannels = ["Sms"],
            Revision = 2,
            Entry = MessageTypeEntryResponse().Record,
        },
            $$"""{"name":"OrderShipped","displayName":"Order shipped","description":null,"channels":["Email","Sms"],"enabled":true,"disabledChannels":["Sms"],"revision":2,"entry":{{_messageTypeEntryJson}}}""");

    public static (ChannelEntryResponse Record, string Json) ChannelEntryResponse() =>
        (new ChannelEntryResponse { Channel = "Email", DisplayName = "Mail", Description = null, Enabled = false, Revision = 3, LastModifiedAtUtc = _time }, _channelEntryJson);

    public static (MessageTypeEntryResponse Record, string Json) MessageTypeEntryResponse() =>
        (new MessageTypeEntryResponse
        {
            Type = "OrderShipped",
            DisplayName = "Order shipped",
            Description = null,
            Enabled = true,
            DisabledChannels = ["Sms"],
            Revision = 2,
            LastModifiedAtUtc = _time,
        },
            _messageTypeEntryJson);

    public static (TenantEntryResponse Record, string Json) TenantEntryResponse() =>
        (new TenantEntryResponse { Tenant = "north", DisplayName = "North shops", Description = null, Revision = 3, LastModifiedAtUtc = _time }, _tenantJson);

    public static (TenantPageResponse Record, string Json) TenantPageResponse() =>
        (new TenantPageResponse { Items = [TenantEntryResponse().Record], Next = "north" }, $$"""{"items":[{{_tenantJson}}],"next":"north"}""");

    public static (FailureTypeBody Record, string Json) FailureTypeBody() =>
        (new FailureTypeBody { Code = 13, Name = "Unavailable", IsTransient = true }, """{"code":13,"name":"Unavailable","isTransient":true}""");

    public static (DeliveryStateBody Record, string Json) DeliveryStateBody() =>
        (new DeliveryStateBody
        {
            Id = _id,
            Status = DeliveryStatus.Failed,
            TryCount = 8,
            MaxTryCount = 8,
            CreatedAtUtc = _time,
            LastTryAtUtc = _time.AddMinutes(31),
            NextTryAtUtc = _time.AddMinutes(32),
            LeaseUntilUtc = null,
            ExpiresAtUtc = null,
            LastError = "Unavailable: Sending is paused.",
            ClaimCount = 2,
        },
            _stateJson);

    public static (DeliveryTargetBody Record, string Json) DeliveryTargetBody() =>
        (new DeliveryTargetBody { Kind = DeliveryTargetKind.User, Id = "1" }, """{"kind":"User","id":"1"}""");

    public static (PublishTryBody Record, string Json) PublishTryBody() =>
        (new PublishTryBody
        {
            OutgoingMessageId = _id,
            TryNumber = 1,
            StartedAtUtc = _time,
            FinishedAtUtc = _time.AddSeconds(1),
            Outcome = PublishOutcome.Succeeded,
            ProviderMessageId = "4FQX2",
            ErrorCode = null,
            ErrorName = null,
            ErrorMessage = null,
            ProviderResponse = "2.0.0 Ok: queued as 4FQX2",
        },
            _tryJson);

    public static (DeliveryActionResponse Record, string Json) DeliveryActionResponse() =>
        (new DeliveryActionResponse { Matched = 5, Changed = 3 }, """{"matched":5,"changed":3}""");

    public static (DeletedMessagesResponse Record, string Json) DeletedMessagesResponse() =>
        (new DeletedMessagesResponse { InboxMessages = 3, OutboxMessages = 5, AttachmentDays = 2, StaticVersions = 6 }, """{"inboxMessages":3,"outboxMessages":5,"attachmentDays":2,"staticVersions":6}""");

    public static (TrafficSecondResponse Record, string Json) TrafficSecondResponse() =>
        (new TrafficSecondResponse
        {
            Tenant = "north",
            Company = "100",
            SecondUtc = _time.AddSeconds(5),
            Received = [ReceivedTrafficBody().Record],
            Outgoing = [OutgoingTrafficBody().Record],
        },
            $$"""{"tenant":"north","company":"100","secondUtc":"2030-01-01T10:00:05Z","received":[{{ReceivedTrafficBody().Json}}],"outgoing":[{{OutgoingTrafficBody().Json}}]}""");

    public static (ReceivedTrafficBody Record, string Json) ReceivedTrafficBody() =>
        (new ReceivedTrafficBody { MessageType = "A", Test = false, Processed = 2, FailedTries = 1 }, """{"messageType":"A","test":false,"processed":2,"failedTries":1}""");

    public static (OutgoingTrafficBody Record, string Json) OutgoingTrafficBody() =>
        (new OutgoingTrafficBody { MessageType = "A", Channel = "Email", Outcome = PublishOutcome.Suppressed, Test = true, Tries = 3 },
            """{"messageType":"A","channel":"Email","outcome":"Suppressed","test":true,"tries":3}""");

    public static (TrafficScopeResponse Record, string Json) TrafficScopeResponse() =>
        (new TrafficScopeResponse { Tenant = "north", CanWatchTenant = false, Companies = ["100", "200"] }, """{"tenant":"north","canWatchTenant":false,"companies":["100","200"]}""");
}
