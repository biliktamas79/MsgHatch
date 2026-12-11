using Microsoft.EntityFrameworkCore;
using MsgHatch.Data.EFCore.Providers;
using MsgHatch.Data.EFCore.Tests.Unit.TestTypes;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Persistence;
using MsgHatch.Tests.Unit.Contracts;
using MsgHatch.Tests.Unit.TestTypes;

namespace MsgHatch.Data.EFCore.Tests.Unit;

/// <summary>The inbox contract on SQLite with the claim statement of a dialect (D318).</summary>
public sealed class EntityFrameworkInboxStoreWithADialectUnitTests : InboxStoreTestsBase<EntityFrameworkInboxStore>
{
    private readonly SqliteTestDatabase _database;

    private readonly SqliteTestDialect _dialect;

    public EntityFrameworkInboxStoreWithADialectUnitTests()
        : this(new SqliteTestDatabase(), new SqliteTestDialect())
    {
    }

    private EntityFrameworkInboxStoreWithADialectUnitTests(SqliteTestDatabase database, SqliteTestDialect dialect)
        : base(
            StoreRoles.OfInbox(new EntityFrameworkInboxStore(
                database.ContextsOf<MsgHatchDbContext>(o => o.UseEntityFrameworkStoreDialect(dialect)), new MsgHatchJson(TestContentTypes.ARegistry()))),
            static (store, key) => store.For(key),
            _ => new EntityFrameworkInboxStoreTestData(database))
    {
        _database = database;
        _dialect = dialect;
    }

    [Fact]
    public async Task AddAsync_InsertThatEfCoreWrapsInADbUpdateException_GivesTheErrorTypeOfTheDialect()
    {
        // Arrange
        var store = new EntityFrameworkInboxStore(
            _database.ContextsOf<MsgHatchDbContext>(o => o.UseEntityFrameworkStoreDialect(new SqliteTestDialect(errorType: FailureTypes.Rejected))),
            new MsgHatchJson(TestContentTypes.ARegistry()));
        _database.RefuseInserts("Inbox");

        // Act
        var error = await store.For(T1).AddAsync(AMessage(T1), Ct);

        // Assert
        Assert.Equal(FailureTypes.Rejected, error?.Type);
    }

    [Fact]
    public async Task AddAsync_InsertThatFailsWithADialectThatKeepsTheDefaultMapping_GivesUnavailable()
    {
        // Arrange
        var store = new EntityFrameworkInboxStore(
            _database.ContextsOf<MsgHatchDbContext>(o => o.UseEntityFrameworkStoreDialect(new DialectWithTheDefaultMembers())),
            new MsgHatchJson(TestContentTypes.ARegistry()));
        _database.RefuseInserts("Inbox");

        // Act
        var error = await store.For(T1).AddAsync(AMessage(T1), Ct);

        // Assert
        Assert.Equal(FailureTypes.Unavailable, error?.Type);
    }

    [Fact]
    public async Task AddAsync_InsertThatATriggerRefusesWithAMarker_GivesTheTypeNameOfTheCaughtExceptionAndTheCodeOfTheDialect_D490()
    {
        // Arrange
        var store = new EntityFrameworkInboxStore(
            _database.ContextsOf<MsgHatchDbContext>(o => o.UseEntityFrameworkStoreDialect(new SqliteTestDialect(errorCode: "1205"))),
            new MsgHatchJson(TestContentTypes.ARegistry()));
        _database.RefuseInserts("Inbox", "marker-7f3a");

        // Act
        var error = await store.For(T1).AddAsync(AMessage(T1), Ct);

        // Assert
        Assert.Equal(("DbUpdateException (1205)", true), (error?.Message, error?.Exception is DbUpdateException));
    }

    [Fact]
    public async Task AddAsync_DialectThatGivesAnEmptyCode_GivesOnlyTheTypeNameAsTheMessage_D490()
    {
        // Arrange
        var store = new EntityFrameworkInboxStore(
            _database.ContextsOf<MsgHatchDbContext>(o => o.UseEntityFrameworkStoreDialect(new SqliteTestDialect(errorType: FailureTypes.Rejected, errorCode: ""))),
            new MsgHatchJson(TestContentTypes.ARegistry()));
        _database.RefuseInserts("Inbox", "marker-7f3a");

        // Act
        var error = await store.For(T1).AddAsync(AMessage(T1), Ct);

        // Assert
        Assert.Equal((FailureTypes.Rejected, "DbUpdateException"), (error?.Type, error?.Message));
    }

    [Fact]
    public async Task AddAsync_DialectWithNoCodeOfItsOwn_GivesTheSqlStateAsTheCode_D490()
    {
        // Arrange
        var failure = new TestDbException("The row marker-7f3a is locked.", "40001");
        var store = new EntityFrameworkInboxStore(
            _database.ContextsOf<MsgHatchDbContext>(o => o
                .UseEntityFrameworkStoreDialect(new DialectWithTheDefaultMembers())
                .AddInterceptors(new FailingConnectionInterceptor(failure))),
            new MsgHatchJson(TestContentTypes.ARegistry()));

        // Act
        var error = await store.For(T1).AddAsync(AMessage(T1), Ct);

        // Assert
        Assert.Equal((FailureTypes.Unavailable, "TestDbException (40001)"), (error?.Type, error?.Message));
    }

    [Fact]
    public async Task ClaimDueAsync_DueMessage_ClaimsItWithTheStatementOfTheDialect()
    {
        // Arrange
        var message = await AddAsync(AMessage(T1));

        // Act
        var result = await ClaimAsync();

        // Assert
        Assert.Equal((message.Delivery.Id, 1), (Assert.Single(result.Value.Messages).Delivery.Id, _dialect.ClaimStatements));
    }

    /// <summary>A dialect of a host that implements only the members with no default, as an older dialect does.</summary>
    private sealed class DialectWithTheDefaultMembers : IEntityFrameworkStoreDialect
    {
        public string ProviderName => SqliteTestDialect.SqliteProvider;

        public string? TextCollation => null;

        public string? ClaimStatement(ClaimStatementNames names) => null;
    }
}
