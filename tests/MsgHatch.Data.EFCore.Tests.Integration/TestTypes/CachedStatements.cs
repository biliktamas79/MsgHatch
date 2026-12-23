namespace MsgHatch.Data.EFCore.Tests.Integration.TestTypes;

/// <summary>
/// The statements of a test database in the plan cache of SQL Server, which the stores sent. A pattern is a <c>LIKE</c>
/// pattern of the statement text, so <c>[[]</c> matches one bracket.
/// </summary>
public static class CachedStatements
{
    /// <summary>The different index reads of the plans of the statements, for example <c>Clustered Index Seek PK_Outbox</c>.</summary>
    public static async Task<string?[]> IndexAccessOfAsync(TestDatabase database, string pattern, CancellationToken ct) =>
        [.. (await database.RowsAsync(
            $"""
            WITH XMLNAMESPACES (DEFAULT 'http://schemas.microsoft.com/sqlserver/2004/07/showplan')
            SELECT DISTINCT CONCAT(access.op.value('@PhysicalOp', 'nvarchar(60)'), ' ', REPLACE(REPLACE(access.op.value('(IndexScan/Object/@Index)[1]', 'nvarchar(130)'), '[', ''), ']', ''))
            FROM sys.dm_exec_query_stats AS stats
            CROSS APPLY sys.dm_exec_sql_text(stats.sql_handle) AS statement
            CROSS APPLY sys.dm_exec_query_plan(stats.plan_handle) AS cached
            CROSS APPLY cached.query_plan.nodes('//RelOp[IndexScan]') AS access(op)
            WHERE cached.dbid = DB_ID() AND statement.text LIKE N'{pattern.Replace("'", "''", StringComparison.Ordinal)}'
            """, ct)).Select(static row => row[0])];

    /// <summary>The different <c>WHERE</c> clauses of the statements.</summary>
    public static async Task<string?[]> FiltersOfAsync(TestDatabase database, string pattern, CancellationToken ct) =>
        [.. (await database.RowsAsync(
            $"""
            SELECT DISTINCT SUBSTRING(statement.text, CHARINDEX('WHERE', statement.text), 4000)
            FROM sys.dm_exec_query_stats AS stats
            CROSS APPLY sys.dm_exec_sql_text(stats.sql_handle) AS statement
            CROSS APPLY sys.dm_exec_query_plan(stats.plan_handle) AS cached
            WHERE cached.dbid = DB_ID() AND statement.text LIKE N'{pattern.Replace("'", "''", StringComparison.Ordinal)}'
            """, ct)).Select(static row => row[0])];
}
