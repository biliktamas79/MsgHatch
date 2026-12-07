using System.Data;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore.Diagnostics;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Tests.Unit.TestTypes;
using MySqlConnector;
using Npgsql;

namespace MsgHatch.Data.EFCore.Tests.Integration.TestTypes;

/// <summary>
/// The plans of the delete statements of a purge (D521). The command log of EF Core in the logger of the host gives the text
/// of each statement, and the test asks the server for the plan of that text, with the status of its range, a limit after
/// each row, and the count of a full chunk: <c>SET SHOWPLAN_XML ON</c> on SQL Server, <c>EXPLAIN (FORMAT JSON)</c> on
/// PostgreSQL, and <c>EXPLAIN FORMAT=JSON</c> on MySQL. A plan is a list of its operators, for example
/// <c>Index Seek IX_Outbox_Purge</c>, so a failure shows the whole plan.
/// At 10,000 rows, the planner of PostgreSQL reads a small table with a bitmap scan, a sort, and a sequential scan, and only
/// a larger table with the purge index (checked fact of phase 80). So the plan of PostgreSQL shows that the purge index can
/// give each range in its order: its session turns off the sort, the sequential scan, and the bitmap scan (D533).
/// </summary>
public static class PurgePlans
{
    /// <summary>The count of a full chunk of the purge.</summary>
    public const int ChunkSize = 1000;

    private static readonly XNamespace _showPlan = "http://schemas.microsoft.com/sqlserver/2004/07/showplan";

    private static readonly string[] _statusOfEachRange = ["Done", "Done", "Failed", "Failed", "Cancelled", "Cancelled"];

    /// <summary>
    /// The delivery states of finished messages, which the 6 ranges of the purge share: the 3 final statuses, each with a try
    /// and with no try, one message each minute before <paramref name="nowUtc"/>.
    /// </summary>
    public static DeliveryState[] FinishedDeliveries(int count, DateTime nowUtc) =>
        [.. Enumerable.Range(1, count).Select(minutes => FinishedDelivery(minutes % 6, nowUtc.AddMinutes(-minutes)))];

    /// <summary>The status and the text of each delete statement of the host, in the order of the ranges.</summary>
    public static IReadOnlyList<(string Status, string Sql)> DeleteStatementsOf(IServiceProvider host) =>
        [.. host.LogRecords()
            .Where(static record => record.Id.Id == RelationalEventId.CommandExecuted.Id && record.Message.Contains("DELETE", StringComparison.Ordinal))
            .Select(static (record, index) => (_statusOfEachRange[index], record.Message[(record.Message.IndexOf('\n', StringComparison.Ordinal) + 1)..]))];

    /// <summary>
    /// The operators of the actual plan of a statement on SQL Server: the physical operator, and the index of a scan or a seek.
    /// <c>SET SHOWPLAN_XML ON</c> gives no plan for a statement with parameters, which SqlClient sends as an RPC, so the
    /// statement runs with <c>SET STATISTICS XML ON</c> in a transaction that rolls back.
    /// </summary>
    public static async Task<string[]> SqlServerPlanAsync(string connectionString, (string Status, string Sql) statement, DateTime finishedBeforeUtc, CancellationToken ct)
    {
        await using var connection = new SqlConnection(new SqlConnectionStringBuilder(connectionString) { Pooling = false }.ConnectionString);
        await connection.OpenAsync(ct);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);
        await using (var statistics = new SqlCommand("SET STATISTICS XML ON", connection, transaction))
        {
            await statistics.ExecuteNonQueryAsync(ct);
        }

        await using var command = new SqlCommand(statement.Sql, connection, transaction);
        command.Parameters.Add(new SqlParameter("@status", SqlDbType.VarChar, 32) { Value = statement.Status });
        command.Parameters.Add(new SqlParameter("@finishedBeforeUtc", SqlDbType.DateTime2) { Value = finishedBeforeUtc });
        command.Parameters.Add(new SqlParameter("@p", SqlDbType.Int) { Value = ChunkSize });
        var plan = XDocument.Parse((string)(await command.ExecuteScalarAsync(ct))!);
        await transaction.RollbackAsync(ct);
        return [.. plan.Descendants(_showPlan + "RelOp").Select(static op =>
            $"{op.Attribute("PhysicalOp")!.Value} {op.Elements().Elements(_showPlan + "Object").FirstOrDefault()?.Attribute("Index")?.Value.Trim('[', ']')}".TrimEnd())];
    }

    /// <summary>
    /// The nodes of the plan of a statement on PostgreSQL, in a session with no sort, no sequential scan, and no bitmap scan:
    /// the node type, and the index of an index scan.
    /// </summary>
    public static async Task<string[]> PostgreSqlPlanAsync(string connectionString, (string Status, string Sql) statement, DateTime finishedBeforeUtc, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(connectionString) { Pooling = false }.ConnectionString);
        await connection.OpenAsync(ct);
        await using (var planner = new NpgsqlCommand("SET enable_sort = off; SET enable_seqscan = off; SET enable_bitmapscan = off", connection))
        {
            await planner.ExecuteNonQueryAsync(ct);
        }

        await using var command = new NpgsqlCommand($"EXPLAIN (FORMAT JSON) {statement.Sql}", connection);
        command.Parameters.AddWithValue("status", statement.Status);
        command.Parameters.AddWithValue("finishedBeforeUtc", finishedBeforeUtc);
        command.Parameters.AddWithValue("p", ChunkSize);
        using var plan = JsonDocument.Parse((string)(await command.ExecuteScalarAsync(ct))!);
        return [.. PostgreSqlNodesOf(plan.RootElement[0].GetProperty("Plan"))];
    }

    /// <summary>
    /// The tables of the plan of a statement on MySQL: the access type and the key of each table, and <c>filesort</c> for a
    /// sort of the rows.
    /// </summary>
    public static async Task<string[]> MySqlPlanAsync(string connectionString, (string Status, string Sql) statement, DateTime finishedBeforeUtc, CancellationToken ct)
    {
        await using var connection = new MySqlConnection(connectionString);
        await connection.OpenAsync(ct);
        await using var command = new MySqlCommand($"EXPLAIN FORMAT=JSON {statement.Sql}", connection);
        command.Parameters.AddWithValue("@status", statement.Status);
        command.Parameters.AddWithValue("@finishedBeforeUtc", finishedBeforeUtc);
        command.Parameters.AddWithValue("@p", ChunkSize);
        using var plan = JsonDocument.Parse((string)(await command.ExecuteScalarAsync(ct))!);
        return [.. MySqlOperatorsOf(plan.RootElement)];
    }

    /// <summary>
    /// <c>through the index</c> when the plan has the operator of the index and no operator that starts with a forbidden
    /// text, and else the plan.
    /// </summary>
    public static string RuleOf(string[] plan, string indexOperator, params string[] forbidden) =>
        plan.Contains(indexOperator, StringComparer.Ordinal) && !plan.Any(op => forbidden.Any(text => op.StartsWith(text, StringComparison.Ordinal)))
            ? "through the index"
            : string.Join(" > ", plan);

    /// <summary>The plan of each statement, one statement after the other.</summary>
    public static async Task<IReadOnlyList<string[]>> PlansOfAsync(
        IReadOnlyList<(string Status, string Sql)> statements, Func<(string Status, string Sql), Task<string[]>> planOf)
    {
        var plans = new List<string[]>(statements.Count);
        foreach (var statement in statements)
        {
            plans.Add(await planOf(statement));
        }

        return plans;
    }

    /// <summary>Adds the items with 8 parallel calls, as the inbox stores one received message for each call.</summary>
    public static Task AddInParallelAsync<T>(IEnumerable<T> items, Func<T, CancellationToken, ValueTask> add, CancellationToken ct) =>
        Parallel.ForEachAsync(items, new ParallelOptions { MaxDegreeOfParallelism = 8, CancellationToken = ct }, add);

    private static DeliveryState FinishedDelivery(int range, DateTime finishedAtUtc) =>
        range % 2 == 0
            ? TestMessages.ADeliveryState() with { Status = Enum.Parse<DeliveryStatus>(_statusOfEachRange[range]), LastTryAtUtc = finishedAtUtc, CreatedAtUtc = finishedAtUtc.AddMinutes(-1) }
            : TestMessages.ADeliveryState() with { Status = Enum.Parse<DeliveryStatus>(_statusOfEachRange[range]), LastTryAtUtc = null, CreatedAtUtc = finishedAtUtc };

    private static IEnumerable<string> PostgreSqlNodesOf(JsonElement node) =>
        [
            $"{node.GetProperty("Node Type").GetString()} {(node.TryGetProperty("Index Name", out var index) ? index.GetString() : null)}".TrimEnd(),
            .. node.TryGetProperty("Plans", out var plans) ? plans.EnumerateArray().SelectMany(PostgreSqlNodesOf) : [],
        ];

    private static IEnumerable<string> MySqlOperatorsOf(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Object =>
        [
            .. element.TryGetProperty("access_type", out var access)
                ? [$"{access.GetString()} {(element.TryGetProperty("key", out var key) ? key.GetString() : null)}".TrimEnd()]
                : Array.Empty<string>(),
            .. element.TryGetProperty("using_filesort", out var filesort) && filesort.GetBoolean() ? ["filesort"] : Array.Empty<string>(),
            .. element.EnumerateObject().SelectMany(static property => MySqlOperatorsOf(property.Value)),
        ],
        JsonValueKind.Array => element.EnumerateArray().SelectMany(MySqlOperatorsOf),
        _ => [],
    };
}
