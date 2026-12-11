using MsgHatch.Domain.Identity;
using MsgHatch.Subscriptions.Caching;
using MsgHatch.Subscriptions.Tests.Unit.TestTypes;
using MsgHatch.Subscriptions.Verification;
using MsgHatch.Tests.Shared;

namespace MsgHatch.Subscriptions.Tests.Unit;

/// <summary>The equality of the public records of the package (D388).</summary>
public sealed class PublicRecordsUnitTests
{
    private static readonly Guid _id = Guid.Parse("00000000-0000-0000-0000-000000000001");

    public static TheoryData<string, object, object> EqualRecordRows => new()
    {
        { "company", TestSubscriptions.ACompany(email: "admin@acme.example"), TestSubscriptions.ACompany(email: "admin@acme.example") },
        { "user", TestSubscriptions.AUser(email: "user@acme.example"), TestSubscriptions.AUser(email: "user@acme.example") },
        { "page", new SubscriptionPage([TestSubscriptions.A(_id)], null), new SubscriptionPage([TestSubscriptions.A(_id)], null) },
        { "verification request", new RoutingVerificationRequest { TestUsers = [new UserId("1")], Languages = ["en"] }, new RoutingVerificationRequest
        {
            TestUsers = [new UserId("1")],
            Languages = ["en"],
        } },
        { "recipients", SubscriptionRecipients.ForUsers([new UserId("1"), new UserId("2")]), SubscriptionRecipients.ForUsers([new UserId("1"), new UserId("2")]) },
        { "cache entry", new SubscriptionCacheEntry("k", [TestSubscriptions.A(_id)], ["t"]), new SubscriptionCacheEntry("k", [TestSubscriptions.A(_id)], ["t"]) },
    };

    public static TheoryData<string, string?, string?> OtherAddressRows => new()
    {
        { "no address and one address", null, "admin@acme.example" },
        { "another address", "admin@acme.example", "other@acme.example" },
    };

    [Fact]
    public void ExportedRecords_CollectionMember_CompareTheItemsOfTheCollection_D388()
    {
        // Arrange
        const string package = "MsgHatch.Subscriptions";

        // Act
        var withReferenceEquality = PublicRecordsCheck.WithReferenceEquality(package);

        // Assert
        Assert.Empty(withReferenceEquality);
    }

    [Theory]
    [MemberData(nameof(EqualRecordRows))]
    public void Equals_SameItemsInOtherCollections_IsTrueWithTheSameHashCode_D388(string row, object first, object second)
    {
        // Act
        var equal = first.Equals(second);

        // Assert
        Assert.Equal((row, true, true), (row, equal, first.GetHashCode() == second.GetHashCode()));
    }

    [Theory]
    [MemberData(nameof(OtherAddressRows))]
    public void Equals_OtherAddresses_IsFalse_D388(string row, string? firstEmail, string? secondEmail)
    {
        // Arrange
        var first = TestSubscriptions.ACompany(email: firstEmail);
        var second = TestSubscriptions.ACompany(email: secondEmail);

        // Act
        var equal = first.Equals(second);

        // Assert
        Assert.Equal((row, false), (row, equal));
    }
}
