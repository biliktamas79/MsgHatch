using MongoDB.Driver;
using MsgHatch.Tests.Shared;

namespace MsgHatch.Data.MongoDb.Tests.Unit;

/// <summary>The collection of <see cref="MongoDbTenantRegistryStore"/> on a database of test doubles (D330, D391).</summary>
public sealed class MongoDbTenantRegistryStoreUnitTests
{
    private readonly DoubledDatabase _database = new();

    [Fact]
    public void Constructor_Collection_ReadsThePrimaryAndWritesWithTheMajority_F1()
    {
        // Act
        _ = new MongoDbTenantRegistryStore(_database.Database);

        // Assert
        Assert.Equal([("MsgHatchTenantEntry", ReadPreference.Primary, WriteConcern.WMajority)], _database.CollectionsGot());
    }
}
