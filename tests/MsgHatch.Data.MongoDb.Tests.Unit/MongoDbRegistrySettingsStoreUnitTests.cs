using MongoDB.Driver;
using MsgHatch.Tests.Shared;

namespace MsgHatch.Data.MongoDb.Tests.Unit;

/// <summary>The collections of <see cref="MongoDbRegistrySettingsStore"/> on a database of test doubles (D330).</summary>
public sealed class MongoDbRegistrySettingsStoreUnitTests
{
    private readonly DoubledDatabase _database = new();

    [Fact]
    public void Constructor_EachCollection_ReadsThePrimaryAndWritesWithTheMajorityAndTheWriteTimeout_F1()
    {
        // Act
        _ = new MongoDbRegistrySettingsStore(_database.Database, DoubledDatabase.WriteTimeout);

        // Assert
        Assert.Equal(
            [
                ("MsgHatchChannelEntry", ReadPreference.Primary, DoubledDatabase.MajorityWithTheWriteTimeout),
                ("MsgHatchMessageTypeEntry", ReadPreference.Primary, DoubledDatabase.MajorityWithTheWriteTimeout),
            ],
            _database.CollectionsGot());
    }

    [Theory]
    [MemberData(nameof(DoubledDatabase.WriteTimeoutRangeRows), MemberType = typeof(DoubledDatabase))]
    public void Constructor_WriteTimeout_IsRefusedOutsideTheRangeOf1SecondTo10Minutes_D536(string row, TimeSpan writeTimeout, bool isRefused)
    {
        // Act
        var exception = Record.Exception(() => new MongoDbRegistrySettingsStore(_database.Database, writeTimeout));

        // Assert
        Assert.Equal((row, isRefused), (row, exception is ArgumentOutOfRangeException { ParamName: "writeTimeout" }));
    }
}
