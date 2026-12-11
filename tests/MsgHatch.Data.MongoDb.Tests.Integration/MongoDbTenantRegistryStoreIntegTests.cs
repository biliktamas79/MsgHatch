using MongoDB.Bson;
using MongoDB.Driver;
using MsgHatch.Data.MongoDb.Tests.Integration.TestTypes;
using MsgHatch.Domain.Failures;
using MsgHatch.Tests.Unit.Contracts;

namespace MsgHatch.Data.MongoDb.Tests.Integration;

public sealed class MongoDbTenantRegistryStoreIntegTests(MongoDbFixture server)
    : TenantRegistryStoreTestsBase<MongoDbTenantRegistryStore>(
        new MongoDbTenantRegistryStore(server.Database("tenants").Database, TestDatabase.WriteTimeout),
        _ => new MongoDbTenantRegistryStoreTestData(server.Database("tenants")))
{
    private const string _tenants = MongoDbTenantRegistryStore.TenantEntryCollectionName;

    private TestDatabase Database => server.Database("tenants");

    [Fact]
    public async Task SaveTenantAsync_NewEntry_WritesTheFieldsWithTheTenantIdAsTheId_D391()
    {
        // Arrange
        var entry = ATenantEntry(North, displayName: "North shops", description: null);

        // Act
        await Store.SaveTenantAsync(entry, Ct);

        // Assert
        Assert.Equal(
            new BsonDocument
            {
                { "_id", "north" }, { "displayName", "North shops" }, { "description", BsonNull.Value }, { "revision", 1 },
                { "lastModifiedAtUtc", new BsonDocument { { "d", new BsonDateTime(Now) }, { "t", Now.Ticks } } },
            },
            Assert.Single(await Database.DocumentsAsync(_tenants, Ct)));
    }

    [Fact]
    public async Task GetTenantsAsync_DocumentWithAnEmptyTenantId_GivesSerializationFailed()
    {
        // Arrange
        await Database.Collection(_tenants).InsertOneAsync(BsonDocument.Parse("""{ "_id": "", "revision": 1 }"""), cancellationToken: Ct); // an empty tenant id

        // Act
        var tenants = await Store.GetTenantsAsync(Ct);

        // Assert
        Assert.Equal(FailureTypes.SerializationFailed, tenants.Failure?.Type);
    }

    [Fact]
    public async Task GetTenantAsync_FilterOnTheId_UsesTheIndexOfTheId_D391()
    {
        // Arrange
        await Store.SaveTenantAsync(ATenantEntry(North), Ct);
        var explain = new BsonDocument
        {
            { "explain", new BsonDocument { { "find", _tenants }, { "filter", new BsonDocument("_id", "north") } } },
            { "verbosity", "queryPlanner" },
        };

        // Act
        var result = await Database.Database.RunCommandAsync<BsonDocument>(explain, cancellationToken: Ct);

        // Assert
        var plan = result["queryPlanner"]["winningPlan"].ToJson();
        Assert.Equal(
            (false, true),
            (plan.Contains("COLLSCAN", StringComparison.Ordinal),
                plan.Contains("\"_id_\"", StringComparison.Ordinal) || plan.Contains("IDHACK", StringComparison.Ordinal)));
    }
}
