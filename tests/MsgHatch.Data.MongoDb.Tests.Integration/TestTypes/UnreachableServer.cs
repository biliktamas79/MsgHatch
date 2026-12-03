using MongoDB.Driver;

namespace MsgHatch.Data.MongoDb.Tests.Integration.TestTypes;

/// <summary>A database on a port with no server, with a server selection timeout of half a second.</summary>
public static class UnreachableServer
{
    public const string ConnectionString = "mongodb://localhost:1/?serverSelectionTimeoutMS=500&connectTimeoutMS=500";

    public const string DatabaseName = "msghatch";

    private static readonly MongoClient _client = new(ConnectionString);

    public static IMongoDatabase Database => _client.GetDatabase(DatabaseName);
}
