using System.Data.Common;
using MsgHatch.Data.EFCore.MySql.Tests.Unit.TestTypes;
using MsgHatch.Data.EFCore.Providers;
using MySqlConnector;
using NSubstitute;
using MsgHatch.Tests.Shared;

namespace MsgHatch.Data.EFCore.MySql.Tests.Unit;

/// <summary>
/// The error types of the MySQL dialect (D322): a missing permission or a failed login is rejected, and a missing table or
/// column or a value that is too long fails the validation, so the dispatcher does not retry them. Each other number gives
/// null, so the built-in mapping keeps it transient. The test builds each <see cref="MySqlException"/> with
/// <see cref="TestMySqlExceptions"/>, so it needs no server.
/// </summary>
public sealed class MySqlStoreDialectUnitTests
{
    public static TheoryData<string, MySqlErrorCode, int?> ErrorRows => new()
    {
        { "database access denied", MySqlErrorCode.DatabaseAccessDenied, 403 },
        { "access denied", MySqlErrorCode.AccessDenied, 403 },
        { "table access denied", MySqlErrorCode.TableAccessDenied, 403 },
        { "column access denied", MySqlErrorCode.ColumnAccessDenied, 403 },
        { "bad field", MySqlErrorCode.BadFieldError, 400 },
        { "no such table", MySqlErrorCode.NoSuchTable, 400 },
        { "data too long", MySqlErrorCode.DataTooLong, 400 },
        { "deadlock", MySqlErrorCode.LockDeadlock, null },
    };

    [Fact]
    public void ErrorCodeOf_MySqlException_GivesTheNumberOfItsErrorCode_D490()
    {
        // Arrange
        IEntityFrameworkStoreDialect dialect = MySqlStoreDialect.Instance;
        var exception = TestMySqlExceptions.AMySqlException(MySqlErrorCode.LockDeadlock);

        // Act
        var code = dialect.ErrorCodeOf(exception);

        // Assert
        Assert.Equal("1213", code);
    }

    [Fact]
    public void ErrorCodeOf_NegativeErrorCodeInACultureWithAnotherMinusSign_GivesTheInvariantNumber_D490()
    {
        // Arrange
        IEntityFrameworkStoreDialect dialect = MySqlStoreDialect.Instance;
        var exception = TestMySqlExceptions.AMySqlException(MySqlErrorCode.CommandTimeoutExpired);
        var culture = TestCultures.WithAnotherMinusSign();

        // Act
        var code = TestCultures.WithCurrentCulture(culture, () => dialect.ErrorCodeOf(exception));

        // Assert
        Assert.Equal("-1", code);
    }

    [Fact]
    public void ErrorCodeOf_ExceptionOfAnotherProvider_GivesItsSqlState_D490()
    {
        // Arrange
        IEntityFrameworkStoreDialect dialect = MySqlStoreDialect.Instance;
        var exception = Substitute.For<DbException>();
        exception.SqlState.Returns("40001");

        // Act
        var code = dialect.ErrorCodeOf(exception);

        // Assert
        Assert.Equal("40001", code);
    }

    [Theory]
    [MemberData(nameof(ErrorRows))]
    public void FailureTypeOf_MySqlException_GivesTheFailureTypeOfItsNumber(string row, MySqlErrorCode number, int? expected)
    {
        // Arrange
        IEntityFrameworkStoreDialect dialect = MySqlStoreDialect.Instance;
        var exception = TestMySqlExceptions.AMySqlException(number);

        // Act
        var type = dialect.FailureTypeOf(exception);

        // Assert
        Assert.Equal((row, expected), (row, type?.Code));
    }

    [Fact]
    public void Dialect_MySql_HasNoSchemasAndNoJsonTypeAndTheBinaryCollation()
    {
        // Arrange
        IEntityFrameworkStoreDialect dialect = MySqlStoreDialect.Instance;

        // Act
        var facts = (dialect.HasSchemas, dialect.JsonColumnType, dialect.TextCollation, dialect.ClaimStatement(AnyNames()));

        // Assert
        Assert.Equal((false, (string?)null, (string?)"utf8mb4_bin", (string?)null), facts);
    }

    private static ClaimStatementNames AnyNames() => new()
    {
        Table = "t", Sequence = "s", Status = "st", NextTryAtUtc = "n", LeaseUntilUtc = "l", ClaimToken = "c", ClaimedDueAtUtc = "d", ClaimCount = "cc",
        MaxCountParameter = "@m", NowUtcParameter = "@now", LeaseUntilUtcParameter = "@l", ClaimTokenParameter = "@c", PendingParameter = "@p",
    };
}
