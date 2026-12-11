using System.Text.Json;
using System.Text.RegularExpressions;
using MsgHatch.Data.EFCore.Providers;
using MsgHatch.Data.EFCore.Tests.Unit.TestTypes;
using MsgHatch.Domain.Failures;
using MsgHatch.Tests.Unit.Contracts;

namespace MsgHatch.Data.EFCore.Tests.Unit;

/// <summary>The registry settings contract on the EF Core SQLite provider (D318).</summary>
public sealed class EntityFrameworkRegistrySettingsStoreUnitTests : RegistrySettingsStoreTestsBase<EntityFrameworkRegistrySettingsStore>
{
    private readonly SqliteTestDatabase _database;

    public EntityFrameworkRegistrySettingsStoreUnitTests()
        : this(new SqliteTestDatabase())
    {
    }

    private EntityFrameworkRegistrySettingsStoreUnitTests(SqliteTestDatabase database)
        : base(new EntityFrameworkRegistrySettingsStore(database.Contexts), _ => new EntityFrameworkRegistrySettingsStoreTestData(database))
    {
        _database = database;
    }

    public static TheoryData<string, string> InvalidRowRows => new()
    {
        { "invalid JSON", "INSERT INTO MessageTypeEntry VALUES ('A', NULL, NULL, 1, '[not json', 1, '2030-01-01 00:00:00')" },
        { "invalid channel name", """INSERT INTO MessageTypeEntry VALUES ('A', NULL, NULL, 1, '["not a name!"]', 1, '2030-01-01 00:00:00')""" },
        { "invalid message type name", "INSERT INTO MessageTypeEntry VALUES ('not a name!', NULL, NULL, 1, '[]', 1, '2030-01-01 00:00:00')" },
        { "invalid channel entry name", "INSERT INTO ChannelEntry VALUES ('not a name!', NULL, NULL, 1, 1, '2030-01-01 00:00:00')" },
    };

    [Theory]
    [MemberData(nameof(InvalidRowRows))]
    public async Task GetEntriesAsync_RowThatAPersonChangedIntoAnInvalidValue_GivesSerializationFailed(string row, string insert)
    {
        // Arrange
        _database.Execute(insert);

        // Act
        var entries = await Store.GetEntriesAsync(Ct);

        // Assert
        Assert.Equal((row, FailureTypes.SerializationFailed), (row, entries.Failure?.Type));
    }

    [Fact]
    public async Task GetEntriesAsync_RowWithInvalidJsonWithAMarker_GivesTheTypeAndThePositionAndNoMarker_D498()
    {
        // Arrange
        _database.Execute("INSERT INTO MessageTypeEntry VALUES ('A', NULL, NULL, 1, '[nmarker-7f3a', 1, '2030-01-01 00:00:00')"); // the disabled channels are no JSON

        // Act
        var entries = await Store.GetEntriesAsync(Ct);

        // Assert
        var exception = Assert.IsAssignableFrom<JsonException>(entries.Failure?.Exception);
        var message = Assert.IsType<string>(entries.Failure?.Message);
        Assert.Equal(
            (true, false),
            (Regex.IsMatch(message, $@"^{exception.GetType().Name} \(line 0, byte \d+\)$"), message.Contains("marker-7f3a", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task GetEntriesAsync_RowThatAPersonChangedAndADialectThatMapsEachDatabaseException_GivesSerializationFailed()
    {
        // Arrange
        var store = new EntityFrameworkRegistrySettingsStore(
            _database.ContextsOf<MsgHatchDbContext>(o => o.UseEntityFrameworkStoreDialect(new SqliteTestDialect(errorType: FailureTypes.Rejected))));
        _database.Execute("INSERT INTO ChannelEntry VALUES ('not a name!', NULL, NULL, 1, 1, '2030-01-01 00:00:00')");

        // Act
        var entries = await store.GetEntriesAsync(Ct);

        // Assert
        Assert.Equal(FailureTypes.SerializationFailed, entries.Failure?.Type);
    }

    [Fact]
    public async Task SaveChannelEntryAsync_DatabaseThatDoesNotExist_GivesUnavailable()
    {
        // Arrange
        var missingDatabase = new FailingConnectionInterceptor();
        var store = new EntityFrameworkRegistrySettingsStore(new SqliteTestDatabase().ContextsOf<MsgHatchDbContext>(o => o.AddInterceptors(missingDatabase)));

        // Act
        var error = await store.SaveChannelEntryAsync(AChannelEntry(), Ct);

        // Assert
        Assert.Equal((FailureTypes.Unavailable, 1), (error?.Type, missingDatabase.Opens));
    }

    [Fact]
    public async Task SaveChannelEntryAsync_TableThatDoesNotExist_GivesUnavailable()
    {
        // Arrange
        _database.Execute("DROP TABLE ChannelEntry");

        // Act
        var error = await Store.SaveChannelEntryAsync(AChannelEntry(), Ct);

        // Assert
        Assert.Equal(FailureTypes.Unavailable, error?.Type);
    }
}
