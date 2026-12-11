using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Management;
using MsgHatch.Domain.Pipeline;
using MsgHatch.Tests.Unit.TestTypes;
using MsgHatch.Domain.Traffic;
using MsgHatch.Tests.Shared;

namespace MsgHatch.Tests.Unit;

/// <summary>The equality of the public records of the package (D388).</summary>
public sealed class PublicRecordsUnitTests
{
    private static readonly Guid _id = Guid.Parse("00000000-0000-0000-0000-000000000001");

    public static TheoryData<string, object, object> EqualRecordRows => new()
    {
        { "message page", new MessagePage<string>(["a", "b"], null), new MessagePage<string>(["a", "b"], null) },
        { "claim result", new ClaimResult<string>(["a"], null), new ClaimResult<string>(["a"], null) },
        { "inbox query", new InboxQuery { Ids = [_id] }, new InboxQuery { Ids = [_id] } },
        { "notification result", new NotificationResult(1, 1, [new Failure(FailureTypes.Conflict, "conflict")]), new NotificationResult(1, 1, [new Failure(FailureTypes.Conflict, "conflict")]) },
        { "traffic scope", new TrafficScope { Tenant = "t", CanWatchTenant = true, Companies = ["c"] }, new TrafficScope { Tenant = "t", CanWatchTenant = true, Companies = ["c"] } },
        { "traffic second", Second(), Second() },
    };

    [Fact]
    public void ExportedRecords_CollectionMember_CompareTheItemsOfTheCollection_D388()
    {
        // Arrange
        const string package = "MsgHatch";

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

    private static TrafficSecond Second() =>
        new()
        {
            Tenant = "t",
            Company = null,
            SecondUtc = TestHost.Start.UtcDateTime,
            Received = [new ReceivedTraffic { MessageType = "A", Test = false, Processed = 1, FailedTries = 0 }],
            Outgoing = [new OutgoingTraffic
        {
            MessageType = "A",
            Channel = "Email",
            Outcome = PublishOutcome.Succeeded,
            Test = false,
            Tries = 1,
        }],
        };
}
