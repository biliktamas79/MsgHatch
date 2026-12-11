using System.Text.Json;
using MsgHatch.Channels.Email;
using MsgHatch.Channels.SignalR;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Subscriptions.Api.Contracts.Tests.Unit.TestTypes;
using MsgHatch.Subscriptions.Tests.Unit.TestTypes;

namespace MsgHatch.Subscriptions.Api.Contracts.Tests.Unit;

/// <summary>The mappings of a subscription request and its recipients in both directions (D228, D229).</summary>
public sealed class SubscriptionRequestUnitTests(ScenarioRegistry scenario) : IClassFixture<ScenarioRegistry>
{
    public static TheoryData<string, SubscriptionDraft> DraftRows => new()
    {
        { "a user subscription with typed settings", new SubscriptionDraft
        {
            Owner = SubscriptionOwner.ForUser(new UserId("1")),
            Type = new MessageType("B"),
            Kind = SubscriptionKind.Channel,
            Channel = EmailChannel.Id,
            Settings = new EmailChannelSettings("hu", EmailFormat.Html),
        } },
        { "a default opt-out for all channels", new SubscriptionDraft
        {
            Owner = SubscriptionOwner.Default,
            Type = new MessageType("A"),
            Kind = SubscriptionKind.OptOut,
            Channel = null,
            Settings = null,
        } },
        {
            "a mandatory company subscription for named users",
            new SubscriptionDraft
            {
                Owner = SubscriptionOwner.ForCompany(Scenario.Acme),
                Type = new MessageType("D"),
                Kind = SubscriptionKind.Channel,
                Channel = EmailChannel.Id,
                Settings = new EmailChannelSettings(),
                Recipients = SubscriptionRecipients.ForUsers([new UserId("2"), new UserId("3")]),
                Mandatory = true,
            }
        },
        { "a company subscription for the company", new SubscriptionDraft
        {
            Owner = SubscriptionOwner.ForCompany(Scenario.Acme),
            Type = new MessageType("B"),
            Kind = SubscriptionKind.Channel,
            Channel = EmailChannel.Id,
            Settings = new EmailChannelSettings(),
            Recipients = SubscriptionRecipients.Company,
        } },
        { "a company subscription for addresses, with the lists", new SubscriptionDraft
        {
            Owner = SubscriptionOwner.ForCompany(Scenario.Acme),
            Type = new MessageType("B"),
            Kind = SubscriptionKind.Channel,
            Channel = EmailChannel.Id,
            Settings = Scenario.S13.Settings,
            Recipients = SubscriptionRecipients.Addresses,
        } },
    };

    [Theory]
    [MemberData(nameof(DraftRows))]
    public void ToDraft_RequestOfADraft_GivesAnEqualDraft(string row, SubscriptionDraft draft)
    {
        // Act
        var roundTrip = SubscriptionRequest.From(draft, scenario.Registry, revision: 3).ToDraft(scenario.Registry);

        // Assert
        Assert.Equal((row, draft), (row, roundTrip.Value));
    }

    [Fact]
    public void FromAndToDraft_SettingsOfTheTypeOfAnotherChannel_NameTheirSettingsTypeAndGiveAnEqualDraft_D247()
    {
        // Arrange
        var draft = new SubscriptionDraft
        {
            Owner = SubscriptionOwner.ForUser(new UserId("1")),
            Type = new MessageType("C"),
            Kind = SubscriptionKind.Channel,
            Channel = EmailChannel.Id,
            Settings = new SignalRChannelSettings("hu"),
        };

        // Act
        var request = SubscriptionRequest.From(draft, scenario.Registry);
        var roundTrip = request.ToDraft(scenario.Registry);

        // Assert
        Assert.Equal(("Settings:SignalR", draft), (request.SettingsType, roundTrip.Value));
    }

    [Fact]
    public void FromAndToDraft_UnknownSettingsTypeOrNoSettings_NameNoSettingsTypeAndReadTheSettingsOfTheChannel_D247()
    {
        // Arrange
        using var document = JsonDocument.Parse("""{"language":"hu"}""");
        var request = new SubscriptionRequest(
            "C", SubscriptionKind.Channel, SubscriptionLevel.User, UserId: "1", Channel: "Email", Settings: document.RootElement, SettingsType: "Settings:Fax");
        var optOut = new SubscriptionDraft
        {
            Owner = SubscriptionOwner.Default,
            Type = new MessageType("A"),
            Kind = SubscriptionKind.OptOut,
            Channel = null,
            Settings = null,
        };

        // Act
        var draft = request.ToDraft(scenario.Registry);

        // Assert
        Assert.Equal((new EmailChannelSettings("hu"), null), (draft.Value.Settings, SubscriptionRequest.From(optOut, scenario.Registry).SettingsType));
    }

    [Fact]
    public void From_JsonChannelSettings_WritesTheJsonWithNoChange()
    {
        // Arrange
        const string property = "phone";
        const string phone = "+3612345678";
        using var document = JsonDocument.Parse($$"""{"{{property}}":"{{phone}}"}""");
        var draft = new SubscriptionDraft
        {
            Owner = SubscriptionOwner.ForUser(new UserId("1")),
            Type = new MessageType("A"),
            Kind = SubscriptionKind.Channel,
            Channel = new ChannelId("Sms"),
            Settings = new JsonChannelSettings(document.RootElement),
        };

        // Act
        var request = SubscriptionRequest.From(draft, scenario.Registry);
        var json = JsonSerializer.Serialize(request, SubscriptionRequestJson.Default.SubscriptionRequest);

        // Assert
        using var written = JsonDocument.Parse(json);
        Assert.Equal(
            (phone, null),
            (written.RootElement.GetProperty("settings").GetProperty(property).GetString(), request.SettingsType));
    }

    [Theory]
    [InlineData("no level", null, null, null)]
    [InlineData("a default owner with a company", "Default", "100", null)]
    [InlineData("a user owner with an empty user id", "User", null, "")]
    public void ToDraft_OwnerThatIsNotValid_GivesSerializationFailed(string row, string? level, string? companyId, string? userId)
    {
        // Arrange
        var request = new SubscriptionRequest(
            "A", SubscriptionKind.OptOut, level is null ? null : Enum.Parse<SubscriptionLevel>(level), companyId, userId);

        // Act
        var draft = request.ToDraft(scenario.Registry);

        // Assert
        Assert.Equal((row, FailureTypes.SerializationFailed.Code), (row, draft.Failure?.Type.Code));
    }

    [Fact]
    public void ToRecipients_UnknownKindOfARequest_GivesSerializationFailed()
    {
        // Arrange
        var body = new SubscriptionRecipientsBody((RecipientKind)(-1), ["7"]); // the kind of an unknown name

        // Act
        var recipients = body.ToRecipients();

        // Assert
        Assert.Equal(FailureTypes.SerializationFailed.Code, recipients.Failure?.Type.Code);
    }

    [Fact]
    public void ToRecipientsOfAResponse_UnknownKind_KeepsTheValueMinus1()
    {
        // Arrange
        var body = new SubscriptionRecipientsBody((RecipientKind)(-1), ["7"]); // the kind of an unknown name

        // Act
        var recipients = body.ToRecipientsOfAResponse();

        // Assert
        Assert.Equal(new SubscriptionRecipients((RecipientKind)(-1), [new UserId("7")]), recipients.Value);
    }
}
