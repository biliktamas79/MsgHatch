using Microsoft.Data.SqlClient;

namespace MsgHatch.Data.EFCore.Tests.Integration.TestTypes;

/// <summary>
/// The deadlock graphs of a SQL Server that a test run started (D622). The event session <c>system_health</c> of each SQL
/// Server records them, and writes them to its files up to 120 seconds later. A stop of the session writes them at once.
/// </summary>
internal static class DeadlockGraphs
{
    /// <summary>The file in the output folder of the test project, which the workflow uploads after a failure.</summary>
    public static string Path { get; } = System.IO.Path.Combine(AppContext.BaseDirectory, "deadlocks.xml");

    private const string _stopTheSession = "ALTER EVENT SESSION system_health ON SERVER STATE = STOP";

    private const string _graphs = """
        SELECT event_data FROM sys.fn_xe_file_target_read_file('system_health*.xel', NULL, NULL, NULL) WHERE object_name = 'xml_deadlock_report'
        """;

    /// <summary>Stops the event session, and writes its graphs into the file. A server with no deadlock leaves no file.</summary>
    /// <param name="connectionString">A server that only this test run uses, because the event session stays stopped.</param>
    /// <param name="ct">The cancel token.</param>
    /// <returns>The number of the graphs.</returns>
    public static async Task<int> SaveAsync(string connectionString, CancellationToken ct)
    {
        File.Delete(Path);
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(ct);
        await using (var stop = new SqlCommand(_stopTheSession, connection))
        {
            await stop.ExecuteNonQueryAsync(ct);
        }

        var graphs = new List<string>();
        await using var select = new SqlCommand(_graphs, connection);
        await using var reader = await select.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            graphs.Add(reader.GetString(0));
        }

        if (graphs.Count > 0)
        {
            await File.WriteAllTextAsync(Path, $"<deadlocks>\n{string.Join('\n', graphs)}\n</deadlocks>\n", ct);
        }

        return graphs.Count;
    }
}
