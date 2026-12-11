using System.Text.Json;
using MsgHatch.Domain.Routing;
using MsgHatch.Subscriptions.Verification;

namespace MsgHatch.Subscriptions.Api.Contracts.Tests.Unit.TestTypes;

/// <summary>
/// One record of each body of the package with its literal JSON (D549). A test writes the record and reads the JSON, so a
/// rename of a member or a change of its JSON name fails a test.
/// </summary>
public static class ContractSamples
{
    private static readonly Guid _id = new("3f2504e0-4f89-41d3-9a0c-0305e82c3301");
    private static readonly DateTime _created = new(2030, 1, 1, 10, 0, 0, DateTimeKind.Utc);

    private const string _settingsJson = """{"language":"hu","format":"Html"}""";

    private const string _optOutJson =
        """{"id":"3f2504e0-4f89-41d3-9a0c-0305e82c3301","revision":1,"level":"Default","companyId":null,"userId":null,"messageType":"A","kind":"OptOut","channel":null,"settings":null,"recipients":{"kind":"ScopeUsers","users":[]},"mandatory":false,"createdAtUtc":"2030-01-01T10:00:00Z","lastModifiedAtUtc":"2030-01-01T10:00:00Z"}""";

    private const string _checkJson =
        """{"messageType":"B","testCase":"B / 1 / en","level":"User","companyId":null,"userId":"1","targetKind":"User","targetId":"1","channel":"Email","language":"en","outcome":"Failed","errorCode":2,"errorName":"NotFound","trace":null}""";

    public static (SubscriptionRequest Record, string Json) SubscriptionRequest() =>
        (new SubscriptionRequest(
            "B", SubscriptionKind.Channel, SubscriptionLevel.Company, "100", UserId: null, "Email", Settings(), SubscriptionRecipientsBody().Record, Mandatory: true, Revision: 4,
            "Settings:Email"),
            $$"""{"messageType":"B","kind":"Channel","level":"Company","companyId":"100","userId":null,"channel":"Email","settings":{{_settingsJson}},"recipients":{"kind":"NamedUsers","users":["2","3"]},"mandatory":true,"revision":4,"settingsType":"Settings:Email"}""");

    public static (RoutingVerificationBody Record, string Json) RoutingVerificationBody() =>
        (new RoutingVerificationBody(["1", "3"], ["en", "hu"], "B"), """{"testUsers":["1","3"],"languages":["en","hu"],"messageType":"B"}""");

    public static (SubscriptionRecipientsBody Record, string Json) SubscriptionRecipientsBody() =>
        (new SubscriptionRecipientsBody(RecipientKind.NamedUsers, ["2", "3"]), """{"kind":"NamedUsers","users":["2","3"]}""");

    public static (SubscriptionResponse Record, string Json) SubscriptionResponse() =>
        (new SubscriptionResponse
        {
            Id = _id,
            Revision = 4,
            Level = SubscriptionLevel.Company,
            CompanyId = "100",
            UserId = null,
            MessageType = "B",
            Kind = SubscriptionKind.Channel,
            Channel = "Email",
            Settings = Settings(),
            Recipients = new SubscriptionRecipientsBody(RecipientKind.Company, []),
            Mandatory = false,
            CreatedAtUtc = _created,
            LastModifiedAtUtc = _created.AddHours(1),
        },
            $$"""{"id":"3f2504e0-4f89-41d3-9a0c-0305e82c3301","revision":4,"level":"Company","companyId":"100","userId":null,"messageType":"B","kind":"Channel","channel":"Email","settings":{{_settingsJson}},"recipients":{"kind":"Company","users":[]},"mandatory":false,"createdAtUtc":"2030-01-01T10:00:00Z","lastModifiedAtUtc":"2030-01-01T11:00:00Z"}""");

    public static (SubscriptionPageResponse Record, string Json) SubscriptionPageResponse() =>
        (new SubscriptionPageResponse { Items = [OptOut()], Next = _id }, $$"""{"items":[{{_optOutJson}}],"next":"3f2504e0-4f89-41d3-9a0c-0305e82c3301"}""");

    public static (SubscriptionCountResponse Record, string Json) SubscriptionCountResponse() =>
        (new SubscriptionCountResponse { MessageType = "B", Level = SubscriptionLevel.User, Count = 7 }, """{"messageType":"B","level":"User","count":7}""");

    public static (MessageTypeResponse Record, string Json) MessageTypeResponse() =>
        (new MessageTypeResponse { MessageType = "A", Channels = ["Email", "Sms"], AppliedSubscriptions = [OptOut()] }, $$"""{"messageType":"A","channels":["Email","Sms"],"appliedSubscriptions":[{{_optOutJson}}]}""");

    public static (ChannelResponse Record, string Json) ChannelResponse() =>
        (new ChannelResponse { Id = "Email", Name = "Email", Features = ChannelFeatures.Languages | ChannelFeatures.RichText, Description = "Sends emails", Enabled = true },
            """{"id":"Email","name":"Email","features":"Languages, RichText","description":"Sends emails","enabled":true}""");

    public static (RoutingVerificationResponse Record, string Json) RoutingVerificationResponse() =>
        (new RoutingVerificationResponse { Checks = [RoutingCheckResponse().Record], Passed = 0, Failed = 1, Skipped = 0 }, $$"""{"checks":[{{_checkJson}}],"passed":0,"failed":1,"skipped":0}""");

    public static (RoutingCheckResponse Record, string Json) RoutingCheckResponse() =>
        (new RoutingCheckResponse
        {
            MessageType = "B",
            TestCase = "B / 1 / en",
            Level = SubscriptionLevel.User,
            CompanyId = null,
            UserId = "1",
            TargetKind = DeliveryTargetKind.User,
            TargetId = "1",
            Channel = "Email",
            Language = "en",
            Outcome = RoutingCheckOutcome.Failed,
            ErrorCode = 2,
            ErrorName = "NotFound",
            Trace = null,
        },
            _checkJson);

    private static SubscriptionResponse OptOut() =>
        new()
        {
            Id = _id,
            Revision = 1,
            Level = SubscriptionLevel.Default,
            CompanyId = null,
            UserId = null,
            MessageType = "A",
            Kind = SubscriptionKind.OptOut,
            Channel = null,
            Settings = null,
            Recipients = new SubscriptionRecipientsBody(RecipientKind.ScopeUsers, []),
            Mandatory = false,
            CreatedAtUtc = _created,
            LastModifiedAtUtc = _created,
        };

    private static JsonElement Settings()
    {
        using var document = JsonDocument.Parse(_settingsJson);
        return document.RootElement.Clone();
    }
}
