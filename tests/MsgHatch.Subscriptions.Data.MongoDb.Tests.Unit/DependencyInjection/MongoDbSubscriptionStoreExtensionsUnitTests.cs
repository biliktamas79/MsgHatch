using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MongoDB.Driver;
using MsgHatch.Data.MongoDb;
using MsgHatch.Data.MongoDb.DependencyInjection;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Subscriptions.Data.MongoDb.DependencyInjection;
using MsgHatch.Subscriptions.Tests.Unit.TestTypes;
using MsgHatch.Tests.Shared;
using NSubstitute;

namespace MsgHatch.Subscriptions.Data.MongoDb.Tests.Unit.DependencyInjection;

/// <summary>
/// The options of <c>UseMongoDbSubscriptionStore</c>: the shared <c>MongoDbStoreOptions</c> (D59) under the root of the
/// configuration sections (D328, D329). No test sends a command to a server.
/// </summary>
public sealed class MongoDbSubscriptionStoreExtensionsUnitTests
{
    [Fact]
    public async Task UseMongoDbSubscriptionStore_ConfigSectionPath_BindsTheOptionsUnderTheRoot()
    {
        // Arrange
        const string connectionString = "mongodb://root.example.com:27017";
        var services = TestHost.CreateServices(configuration: new Dictionary<string, string?>
        {
            ["Messaging:MongoDb:ConnectionString"] = connectionString,
            ["MsgHatch:MongoDb:DatabaseName"] = "default",
        });
        services.AddMsgHatch(configSectionPath: "Messaging").UseMongoDbSubscriptionStore();
        await using var provider = services.Build();

        // Act
        var options = provider.GetRequiredService<IOptions<MongoDbStoreOptions>>().Value;

        // Assert
        Assert.Equal((connectionString, "msghatch"), (options.ConnectionString, options.DatabaseName));
    }

    [Fact]
    public async Task UseMongoDbSubscriptionStore_ValueInCodeAlsoInUseMongoDbStores_FailsTheStartupValidationAndNamesBothMethods()
    {
        // Arrange
        var services = TestHost.CreateServices(configuration: Section());
        services.AddMsgHatch(static o => o.Roles = MsgHatchRoles.Consumer)
            .UseMongoDbStores(static o => o.DatabaseName = "a")
            .UseMongoDbSubscriptionStore(static o => o.DatabaseName = "b");
        await using var provider = services.Build();

        // Act
        var exception = Record.Exception(provider.GetRequiredService<IStartupValidator>().Validate);

        // Assert
        var failure = Assert.Single(Assert.IsType<OptionsValidationException>(exception).Failures);
        Assert.StartsWith("UseMongoDbStores and UseMongoDbSubscriptionStore give ", failure, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UseMongoDbSubscriptionStore_WriteTimeoutOfTheOptions_ReachesTheCollectionsOfTheStore_D536()
    {
        // Arrange
        var database = new DoubledDatabase();
        var client = database.Database.Client;
        client.GetDatabase(Arg.Any<string>(), Arg.Any<MongoDatabaseSettings?>()).Returns(database.Database);
        var services = TestHost.CreateServices(configuration: Section());
        services.AddSingleton(client);
        services.AddMsgHatch().AddScenarioMessages().UseMongoDbSubscriptionStore(static o => o.WriteTimeout = DoubledDatabase.WriteTimeout);
        await using var provider = services.Build();

        // Act
        _ = provider.GetRequiredService<ISubscriptionStore>();

        // Assert
        Assert.Equal(
            [
                (MongoDbSubscriptionStore.CollectionName, ReadPreference.Primary, DoubledDatabase.MajorityWithTheWriteTimeout),
                (MongoDbSubscriptionStore.GuardCollectionName, ReadPreference.Primary, DoubledDatabase.MajorityWithTheWriteTimeout),
            ],
            database.CollectionsGot());
    }

    private static Dictionary<string, string?> Section() =>
        new()
        {
            ["MsgHatch:MongoDb:ConnectionString"] = "mongodb://127.0.0.1:1",
            ["MsgHatch:MongoDb:DatabaseName"] = "setup",
        };
}
