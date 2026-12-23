using Dapper;
using Microsoft.Data.SqlClient;

namespace DbPilot.Queries;

// Reads each query's totals from Query Store. It only reads system views.
internal static class QueryStoreReader
{
    // Marks DbPilot's own query, so it can leave itself out of the results.
    internal const string Tag = "/* DbPilot: query store totals */";

    // Query Store keeps averages per plan and time interval; multiplying by the number of runs gives totals.
    // Its times are in microseconds. The newest text up to 4,000 characters is plenty to recognise a query.
    private const string Sql = Tag + """

        SELECT
            p.query_id AS QueryId,
            SUM(rs.count_executions) AS Executions,
            SUM(rs.avg_duration * rs.count_executions) / 1000.0 AS TotalDurationMs,
            SUM(rs.avg_cpu_time * rs.count_executions) / 1000.0 AS TotalCpuMs,
            SUM(rs.avg_logical_io_reads * rs.count_executions) AS TotalReads,
            COUNT(DISTINCT p.plan_id) AS Plans,
            MAX(rs.last_execution_time) AS LastRun,
            MAX(LEFT(qt.query_sql_text, 4000)) AS Text
        FROM sys.query_store_runtime_stats AS rs
        JOIN sys.query_store_runtime_stats_interval AS i ON i.runtime_stats_interval_id = rs.runtime_stats_interval_id
        JOIN sys.query_store_plan AS p ON p.plan_id = rs.plan_id
        JOIN sys.query_store_query AS q ON q.query_id = p.query_id
        JOIN sys.query_store_query_text AS qt ON qt.query_text_id = q.query_text_id
        WHERE i.end_time > DATEADD(hour, -@Hours, SYSUTCDATETIME())
          AND q.is_internal_query = 0
          AND qt.query_sql_text NOT LIKE '%/* DbPilot:%'
        GROUP BY p.query_id;
        """;

    public static async Task<IReadOnlyList<QueryStats>> ReadAsync(SqlConnection connection, int hours, CancellationToken cancellationToken)
    {
        var rows = await connection.QueryAsync<Row>(new CommandDefinition(Sql, new { Hours = hours }, cancellationToken: cancellationToken));
        return rows.Select(r => new QueryStats
        {
            QueryId = r.QueryId,
            Executions = r.Executions,
            TotalDurationMs = r.TotalDurationMs,
            TotalCpuMs = r.TotalCpuMs,
            TotalReads = r.TotalReads,
            Plans = r.Plans,
            LastRun = r.LastRun,
            Text = r.Text,
        }).ToList();
    }

    private sealed record Row(
        long QueryId, long Executions, double TotalDurationMs, double TotalCpuMs, double TotalReads, int Plans, DateTimeOffset LastRun, string Text);
}
