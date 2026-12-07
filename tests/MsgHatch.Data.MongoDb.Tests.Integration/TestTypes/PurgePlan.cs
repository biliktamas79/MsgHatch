using System.Collections.Concurrent;
using MongoDB.Bson;
using MongoDB.Driver;
using MongoDB.Driver.Core.Events;

namespace MsgHatch.Data.MongoDb.Tests.Integration.TestTypes;

/// <summary>
/// The plan of the find that a purge sends (D520). The client of this type gives each started command to a listener, so the
/// test reads the find of the store itself, and the command <c>explain</c> with the verbosity <c>queryPlanner</c> gives the
/// winning plan of that find, as the test of the tenant registry store reads a plan.
/// </summary>
public sealed class PurgePlan : IDisposable
{
    private static readonly string[] _findFields = ["find", "filter", "sort", "projection", "limit"];

    private readonly ConcurrentQueue<BsonDocument> _finds = new();

    private readonly MongoClient _client;

    private readonly string _databaseName;

    public PurgePlan(string connectionString, string databaseName)
    {
        var settings = MongoClientSettings.FromConnectionString(connectionString);
        settings.ClusterConfigurator = cluster => cluster.Subscribe<CommandStartedEvent>(started =>
        {
            if (started.CommandName == "find")
            {
                _finds.Enqueue(started.Command.DeepClone().AsBsonDocument);
            }
        });
        _client = new MongoClient(settings);
        _databaseName = databaseName;
    }

    /// <summary>The database of the stores of the test, on the client that reads the commands.</summary>
    public IMongoDatabase Database => _client.GetDatabase(_databaseName);

    /// <summary>The stage and the index name of each stage of the winning plan of the one find that the client sent.</summary>
    public async Task<IReadOnlyList<(string Stage, string? IndexName)>> StagesOfTheFindAsync(CancellationToken ct)
    {
        var find = Assert.Single(_finds);
        var explain = new BsonDocument
        {
            { "explain", new BsonDocument(_findFields.Where(find.Contains).Select(field => new BsonElement(field, find[field]))) },
            { "verbosity", "queryPlanner" },
        };
        var result = await Database.RunCommandAsync<BsonDocument>(explain, cancellationToken: ct);
        return [.. StagesOf(result["queryPlanner"]["winningPlan"])
            .Select(static stage => (stage["stage"].AsString, stage.TryGetValue("indexName", out var name) ? name.AsString : null))];
    }

    public void Dispose() => _client.Dispose();

    /// <summary>Each sub-document with a field <c>stage</c>, also in the plan of the slot-based engine of MongoDB 8.</summary>
    private static IEnumerable<BsonDocument> StagesOf(BsonValue plan) => plan switch
    {
        BsonDocument document when document.Contains("stage") => [document, .. document.Values.SelectMany(StagesOf)],
        BsonDocument document => document.Values.SelectMany(StagesOf),
        BsonArray array => array.SelectMany(StagesOf),
        _ => [],
    };
}
