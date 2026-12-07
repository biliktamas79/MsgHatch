using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Data.EFCore.Tests.Unit.TestTypes;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Subscriptions.Data.EFCore.DependencyInjection;
using MsgHatch.Subscriptions.Data.EFCore.Tests.Unit.TestTypes;
using MsgHatch.Subscriptions.Tests.Unit.Contracts;
using MsgHatch.Subscriptions.Tests.Unit.TestTypes;
using MsgHatch.Tests.Shared;

namespace MsgHatch.Subscriptions.Data.EFCore.Tests.Unit;

/// <summary>The subscription store contract on the EF Core SQLite provider (D318).</summary>
public sealed class EntityFrameworkSubscriptionStoreUnitTests(EntityFrameworkAcmeAndGlobexScenario scenario)
    : SubscriptionStoreTestsBase<EntityFrameworkSubscriptionStore>(
        EntityFrameworkSubscriptionStoreTestData.StoresOnANewFile(),
        EntityFrameworkSubscriptionStoreTestData.Of,
        scenario),
      IClassFixture<EntityFrameworkAcmeAndGlobexScenario>
{
    public static TheoryData<string, string, int> BrokenRowRows => new()
    {
        { "unknown level", "UPDATE Subscription SET Level = 'Team'", 415 },
        { "owner that does not match its level", "UPDATE Subscription SET Level = 'User'", 415 },
        { "invalid message type name", "UPDATE Subscription SET MessageType = 'not a name!'", 415 },
        { "invalid settings JSON", "UPDATE Subscription SET Settings = '{'", 415 },
        { "newer settings version", "UPDATE Subscription SET SettingsVersion = 2", 426 },
        { "named users that are not a JSON array", "UPDATE Subscription SET NamedUsers = '{'", 415 },
        { "named users that are NULL", "UPDATE Subscription SET NamedUsers = NULL", 415 },
    };

    private EntityFrameworkSubscriptionStoreTestData Data => EntityFrameworkSubscriptionStoreTestData.Of(Store);

    [Fact]
    public async Task AddAsync_SettingsOfAnUnregisteredChannel_GivesSerializationFailedAndStoresNothing()
    {
        // Arrange
        var subscription = Scenario.S6 with { Channel = TestSubscriptions.TestChannel, Settings = new TestChannelSettings() };

        // Act
        var error = await Store.AddAsync(subscription, Ct);

        // Assert
        Assert.Equal(((int?)415, (Subscription?)null), (CodeOf(error), (await Store.GetAsync(subscription.Id, Ct)).Value));
    }

    [Fact]
    public async Task AddAsync_SubscriptionForNamedUsers_WritesTheFieldsAsTextAndEmptyTextsForNoTenantAndNoUser()
    {
        // Act
        await Store.AddAsync(Scenario.S11, Ct);

        // Assert
        Assert.Equal(
            ["", "Company", "100", "", "D", "Channel", "Email", "NamedUsers", "[\"2\"]", "0", "2030-01-01 00:00:00"],
            Assert.Single(Data.Database.Rows(
                "SELECT TenantId, Level, CompanyId, UserId, MessageType, Kind, Channel, Recipients, NamedUsers, CAST(Mandatory AS TEXT), CreatedAtUtc FROM Subscription")));
    }

    [Fact]
    public async Task AddAsync_Subscription_KeepsTheSha256OfTheByteCountAndTheUtf8BytesOfEachKeyValueAsTheOwnerKey()
    {
        // Arrange
        var subscription = TestSubscriptions.A(
            owner: SubscriptionOwner.ForCompany(new CompanyId("Ő1")), type: "D", kind: SubscriptionKind.OptOut, channel: new ChannelId("Email"));
        static byte[] Value(string text)
        {
            var bytes = Encoding.UTF8.GetBytes(text);
            return [(byte)bytes.Length, (byte)(bytes.Length >> 8), (byte)(bytes.Length >> 16), (byte)(bytes.Length >> 24), .. bytes];
        }

        byte[] key = [.. Value(""), .. Value("D"), .. Value("Company"), .. Value("Ő1"), .. Value(""), .. Value("Email"), .. Value("ScopeUsers")];

        // Act
        await Store.AddAsync(subscription, Ct);

        // Assert
        Assert.Equal([[Convert.ToHexString(SHA256.HashData(key))]], Data.Database.Rows("SELECT hex(OwnerKey) FROM Subscription"));
    }

    [Fact]
    public async Task AddAsync_KeysThatDifferOnlyAtTheBorderOfTwoValues_StoresTwoSubscriptions()
    {
        // Arrange
        var first = TestSubscriptions.A(owner: SubscriptionOwner.ForUser(new UserId("ab")), kind: SubscriptionKind.OptOut, channel: new ChannelId("c"));
        var second = TestSubscriptions.A(owner: SubscriptionOwner.ForUser(new UserId("a")), kind: SubscriptionKind.OptOut, channel: new ChannelId("bc"));

        // Act
        var codes = (CodeOf(await Store.AddAsync(first, Ct)), CodeOf(await Store.AddAsync(second, Ct)));

        // Assert
        Assert.Equal(((int?)null, (int?)null), codes);
    }

    [Theory]
    [MemberData(nameof(BrokenRowRows))]
    public async Task GetAsync_RowThatAPersonBroke_GivesTheErrorOfTheRow(string row, string change, int expectedCode)
    {
        // Arrange
        await Store.AddAsync(Scenario.S11, Ct);
        Data.Database.Execute(change);

        // Act
        var stored = await Store.GetAsync(Scenario.S11.Id, Ct);

        // Assert
        Assert.Equal((row, (int?)expectedCode), (row, stored.Error?.Type.Code));
    }

    [Fact]
    public async Task AddAsync_DatabaseThatDoesNotExist_GivesUnavailable()
    {
        // Arrange
        var missingDatabase = new FailingConnectionInterceptor();
        var store = new EntityFrameworkSubscriptionStore(
            new SqliteTestDatabase().ContextsOf<MsgHatchSubscriptionDbContext>(o => o.AddInterceptors(missingDatabase)), TenantKey.None,
            ScenarioContentTypes.SettingsJson, TimeProvider.System);

        // Act
        var error = await store.AddAsync(Scenario.S6, Ct);

        // Assert
        Assert.Equal(((int?)503, 1), (CodeOf(error), missingDatabase.Opens));
    }

    [Fact]
    public async Task UpdateAsync_DatabaseErrorInEachTryOfTheTransaction_GivesUnavailableAndNotConflict_D385()
    {
        // Arrange
        await Store.AddAsync(Scenario.S6, Ct);
        var time = TestHost.NewFakeTime();
        var lockedUpdates = new FailingUpdateInterceptor();
        var store = new EntityFrameworkSubscriptionStore(
            Data.Database.ContextsOf<MsgHatchSubscriptionDbContext>(o => o.AddInterceptors(lockedUpdates)), TenantKey.None,
            ScenarioContentTypes.SettingsJson, time);

        // Act
        var error = await time.AdvanceUntilDoneAsync(store.UpdateAsync(Scenario.S6 with { Revision = 2 }, 1, Ct).AsTask(), Ct);

        // Assert
        Assert.Equal(((int?)503, 5), (CodeOf(error), lockedUpdates.Updates));
    }

    [Theory]
    [InlineData(1, null, 2)]
    [InlineData(5, 503, 5)]
    public async Task AddAsync_TransientFailureThatTheExecutionStrategyWraps_WritesAgainAsForADatabaseError_D385(
        int failures, int? expectedCode, int expectedSaves)
    {
        // Arrange
        var time = TestHost.NewFakeTime();
        var wrappedFailures = new TransientSaveFailureInterceptor(failures);
        var store = new EntityFrameworkSubscriptionStore(
            Data.Database.ContextsOf<MsgHatchSubscriptionDbContext>(o => o.AddInterceptors(wrappedFailures)), TenantKey.None,
            ScenarioContentTypes.SettingsJson, time);

        // Act
        var error = await time.AdvanceUntilDoneAsync(store.AddAsync(Scenario.S6, Ct).AsTask(), Ct);

        // Assert
        Assert.Equal((expectedCode, expectedSaves), (CodeOf(error), wrappedFailures.Saves));
    }

    [Fact]
    public async Task AddAsync_DatabaseErrorInEachTry_GivesUnavailableAfter5TriesAnd4WaitsOf10To200Milliseconds()
    {
        // Arrange
        var time = TestHost.NewFakeTime();
        var failures = new TransientSaveFailureInterceptor(5, time);
        var services = EntityFrameworkTestHost.CreateServices(time);
        services.AddMsgHatch().AddScenarioMessages()
            .UseEntityFrameworkSubscriptionStore(o => o.UseSqlite(Data.Database.ConnectionString).AddInterceptors(failures));
        await using var provider = services.Build();
        var store = provider.GetRequiredKeyedService<ISubscriptionStore>(TenantKey.None);

        // Act
        var error = await time.AdvanceUntilDoneAsync(store.AddAsync(Scenario.S6, Ct).AsTask(), Ct);

        // Assert
        var waits = failures.SaveTimes.Zip(failures.SaveTimes.Skip(1), static (before, after) => (after - before).TotalMilliseconds);
        Assert.Equal(((int?)503, 5, 4), (CodeOf(error), failures.Saves, waits.Count(static wait => wait is >= 10 and <= 200)));
    }

    [Fact]
    public async Task AddAsync_DatabaseErrorInTheCheckAfterAFailedTry_WritesAgainAndStoresTheRow()
    {
        // Arrange
        var time = TestHost.NewFakeTime();
        var failures = new FailingCheckAfterFailedSaveInterceptor();
        var store = new EntityFrameworkSubscriptionStore(
            Data.Database.ContextsOf<MsgHatchSubscriptionDbContext>(o => o.AddInterceptors(failures)), TenantKey.None,
            ScenarioContentTypes.SettingsJson, time);

        // Act
        var error = await time.AdvanceUntilDoneAsync(store.AddAsync(Scenario.S6, Ct).AsTask(), Ct);

        // Assert
        var stored = await Store.GetAsync(Scenario.S6.Id, Ct);
        Assert.Equal(((int?)null, 2, 1, (Guid?)Scenario.S6.Id), (CodeOf(error), failures.Saves, failures.FailedChecks, stored.Value?.Id));
    }

    [Fact]
    public async Task AddAsync_CancelInTheWaitBeforeATry_GivesOperationCancelledAfterOneTry()
    {
        // Arrange
        var failures = new TransientSaveFailureInterceptor(1);
        var store = new EntityFrameworkSubscriptionStore(
            Data.Database.ContextsOf<MsgHatchSubscriptionDbContext>(o => o.AddInterceptors(failures)), TenantKey.None,
            ScenarioContentTypes.SettingsJson, TestHost.NewFakeTime());
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var call = store.AddAsync(Scenario.S6, cancel.Token).AsTask();
        await failures.FirstSave.WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);

        // Act
        await cancel.CancelAsync();
        var error = await call.WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);

        // Assert
        Assert.Equal((Errors.OperationCancelled, 1), (error?.Type, failures.Saves));
    }

    [Fact]
    public async Task AddAsync_WhileAWriteOfAnotherStoreOfTheProcessHoldsItsTry_StartsOnlyAfterThatTry_D539()
    {
        // Arrange
        var holding = new HoldingSaveInterceptor();
        var firstStore = new EntityFrameworkSubscriptionStore(
            Data.Database.ContextsOf<MsgHatchSubscriptionDbContext>(o => o.AddInterceptors(holding)), TenantKey.None,
            ScenarioContentTypes.SettingsJson, TimeProvider.System);
        var secondDatabase = new SqliteTestDatabase();
        var secondContexts = secondDatabase.ContextsOf<MsgHatchSubscriptionDbContext>();
        await secondDatabase.ResetAsync(secondContexts, Ct);
        var secondStore = new EntityFrameworkSubscriptionStore(secondContexts, TenantKey.None, ScenarioContentTypes.SettingsJson, TimeProvider.System);
        var first = firstStore.AddAsync(Scenario.S6, Ct).AsTask();
        await holding.Held.WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);

        // Act
        var second = secondStore.AddAsync(Scenario.S6, Ct).AsTask();
        var secondEndedWhileTheFirstHeldItsTry = second.IsCompleted;
        holding.Release();
        var errors = await Task.WhenAll(first, second).WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);
        secondDatabase.Delete();

        // Assert
        Assert.Equal((false, (int?)null, (int?)null), (secondEndedWhileTheFirstHeldItsTry, CodeOf(errors[0]), CodeOf(errors[1])));
    }

    [Fact]
    public void Constructor_NullTime_Throws()
    {
        // Act
        var exception = Assert.Throws<ArgumentNullException>(
            () => new EntityFrameworkSubscriptionStore(Data.Contexts, TenantKey.None, ScenarioContentTypes.SettingsJson, null!)); // time that is not valid

        // Assert
        Assert.Equal("time", exception.ParamName);
    }

    [Fact]
    public async Task AddAsync_TableThatDoesNotExist_GivesUnavailable()
    {
        // Arrange
        Data.Database.Execute("DROP TABLE Subscription");

        // Act
        var error = await Store.AddAsync(Scenario.S6, Ct);

        // Assert
        Assert.Equal(503, error?.Type.Code);
    }
}
