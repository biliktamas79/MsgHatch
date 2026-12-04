using MongoDB.Driver;
using MsgHatch.Tests.Shared;

namespace MsgHatch.Data.MongoDb.Tests.Unit;

/// <summary>The collections of <see cref="MongoDbRegistrySettingsStore"/> on a database of test doubles (D330).</summary>
public sealed class MongoDbRegistrySettingsStoreUnitTests
{
    private readonly DoubledDatabase _database = new();

    [Fact]
    public void Constructor_EachCollection_ReadsThePrimaryAndWritesWithTheMajority_F1()
    {
        // Act
        _ = new MongoDbRegistrySettingsStore(_database.Database);

        // Assert
        Assert.Equal(
            [("MsgHatchChannelEntry", ReadPreference.Primary, WriteConcern.WMajority), ("MsgHatchMessageTypeEntry", ReadPreference.Primary, WriteConcern.WMajority)],
            _database.CollectionsGot());
    }
}
