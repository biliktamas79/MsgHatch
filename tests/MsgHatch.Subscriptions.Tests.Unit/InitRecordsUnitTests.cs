using MsgHatch.Tests.Shared;

namespace MsgHatch.Subscriptions.Tests.Unit;

/// <summary>The form of the records of D548: <c>init</c> properties, and no constructor with a parameter.</summary>
public sealed class InitRecordsUnitTests
{
    public static TheoryData<string, string[]> Rows => new()
    {
        { "MsgHatch.Subscriptions.SubscriptionQuery", ["Type", "Company", "User", "Level", "Kind", "Channel", "Mandatory", "Limit", "After"] },
        { "MsgHatch.Subscriptions.Management.MessageTypeQuery", ["Type", "Company", "User"] },
        { "MsgHatch.Subscriptions.Verification.RoutingVerificationRequest", ["Type"] },
        { "MsgHatch.Subscriptions.SubscriptionDraft", ["Recipients", "Mandatory"] },
        { "MsgHatch.Subscriptions.UserProfile", [] },
        { "MsgHatch.Subscriptions.CompanyProfile", [] },
    };

    [Theory]
    [MemberData(nameof(Rows))]
    public void InitRecords_EachRecordOfD548_HasInitPropertiesAndNoConstructorWithParameters(string record, string[] optionalMembers)
    {
        // Arrange
        const string package = "MsgHatch.Subscriptions";

        // Act
        var violations = InitRecordsCheck.Violations(package, record, optionalMembers);

        // Assert
        Assert.Empty(violations);
    }
}
