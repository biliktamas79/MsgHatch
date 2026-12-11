using System.Text.Json;
using MsgHatch.Tests.Shared;

namespace MsgHatch.Channels.Broker.Tests.Unit;

/// <summary>The equality of the public records of the package (D388).</summary>
public sealed class PublicRecordsUnitTests
{
    private static readonly Guid _messageId = Guid.Parse("00000000-0000-0000-0000-000000000001");

    public static TheoryData<string, object, object> EqualRecordRows => new()
    {
        { "settings, the same headers in another order", new BrokerChannelSettings(Headers(("a", "1"), ("b", "2"))), new BrokerChannelSettings(Headers(("b", "2"), ("a", "1"))) },
        { "settings, no headers", new BrokerChannelSettings(), new BrokerChannelSettings() },
        { "envelope", new BrokerEnvelope<string>("payload", Headers(("a", "1"))), new BrokerEnvelope<string>("payload", Headers(("a", "1"))) },
        { "publish", Publish(Headers(("a", "1"))), Publish(Headers(("a", "1"))) },
    };

    public static TheoryData<string, Dictionary<string, string>?, Dictionary<string, string>?> OtherHeadersRows => new()
    {
        { "no headers and one header", null, Headers(("a", "1")) },
        { "one header and no headers", Headers(("a", "1")), null },
        { "another count", Headers(("a", "1")), Headers(("a", "1"), ("b", "2")) },
        { "another name", Headers(("a", "1")), Headers(("b", "1")) },
        { "another value", Headers(("a", "1")), Headers(("a", "2")) },
    };

    [Fact]
    public void ExportedRecords_CollectionMember_CompareTheItemsOfTheCollection_D388()
    {
        // Arrange
        const string package = "MsgHatch.Channels.Broker";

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
    [MemberData(nameof(OtherHeadersRows))]
    public void Equals_OtherHeaders_IsFalse_D388(string row, Dictionary<string, string>? firstHeaders, Dictionary<string, string>? secondHeaders)
    {
        // Arrange
        var first = new BrokerChannelSettings(firstHeaders);
        var second = new BrokerChannelSettings(secondHeaders);

        // Act
        var equal = first.Equals(second);

        // Assert
        Assert.Equal((row, false), (row, equal));
    }

    private static Dictionary<string, string> Headers(params (string Name, string Value)[] headers) =>
        headers.ToDictionary(static header => header.Name, static header => header.Value, StringComparer.Ordinal);

    private static BrokerPublish Publish(Dictionary<string, string> headers) =>
        new()
        {
            MessageId = _messageId,
            Tenant = null,
            ContentType = "application/json",
            Payload = "payload",
            PayloadJson = JsonSerializerOptions.Default.GetTypeInfo(typeof(string)),
            Headers = headers,
        };
}
