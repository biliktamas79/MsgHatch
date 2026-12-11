using MsgHatch.Tests.Shared;

namespace MsgHatch.Channels.Broker.Tests.Unit;

/// <summary>The form of the records of D548: <c>init</c> properties, and no constructor with a parameter.</summary>
public sealed class InitRecordsUnitTests
{
    public static TheoryData<string, string[]> Rows => new()
    {
        { "MsgHatch.Channels.Broker.BrokerPublish", [] },
    };

    [Theory]
    [MemberData(nameof(Rows))]
    public void InitRecords_EachRecordOfD548_HasInitPropertiesAndNoConstructorWithParameters(string record, string[] optionalMembers)
    {
        // Arrange
        const string package = "MsgHatch.Channels.Broker";

        // Act
        var violations = InitRecordsCheck.Violations(package, record, optionalMembers);

        // Assert
        Assert.Empty(violations);
    }
}
