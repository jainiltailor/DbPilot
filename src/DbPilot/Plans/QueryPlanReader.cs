using Dapper;
using DbPilot.Queries;
using Microsoft.Data.SqlClient;

namespace DbPilot.Plans;

// A query's plans in Query Store, with the time each one cost over the window, most first.
internal sealed record StoredPlan(long PlanId, long Executions, double TotalDurationMs, string? PlanXml);

internal sealed record StoredQuery(long QueryId, string Text, IReadOnlyList<StoredPlan> Plans);

internal static class QueryPlanReader
{
    private const string Sql = """
        SELECT /* DbPilot: query text */ qt.query_sql_text
        FROM sys.query_store_query AS q
        JOIN sys.query_store_query_text AS qt ON qt.query_text_id = q.query_text_id
        WHERE q.query_id = @QueryId;

        SELECT /* DbPilot: query plans */ p.plan_id AS PlanId,
               ISNULL(SUM(rs.count_executions), 0) AS Executions,
               ISNULL(SUM(rs.avg_duration * rs.count_executions) / 1000.0, 0) AS TotalDurationMs,
               MAX(p.query_plan) AS PlanXml
        FROM sys.query_store_plan AS p
        LEFT JOIN sys.query_store_runtime_stats AS rs ON rs.plan_id = p.plan_id
            AND rs.runtime_stats_interval_id IN (
                SELECT runtime_stats_interval_id FROM sys.query_store_runtime_stats_interval
                WHERE end_time > DATEADD(hour, -@Hours, SYSUTCDATETIME()))
        WHERE p.query_id = @QueryId
        GROUP BY p.plan_id
        ORDER BY TotalDurationMs DESC, p.plan_id DESC;
        """;

    public static Task<StoredQuery?> ReadAsync(SqlConnection connection, long queryId, int hours, CancellationToken cancellationToken) =>
        QueryStoreRetry.RunAsync(() => ReadOnceAsync(connection, queryId, hours, cancellationToken), cancellationToken);

    private static async Task<StoredQuery?> ReadOnceAsync(SqlConnection connection, long queryId, int hours, CancellationToken cancellationToken)
    {
        using var results = await connection.QueryMultipleAsync(new CommandDefinition(Sql, new { QueryId = queryId, Hours = hours }, cancellationToken: cancellationToken));
        var text = await results.ReadSingleOrDefaultAsync<string>();
        var plans = (await results.ReadAsync<StoredPlan>()).ToList();
        return text is null ? null : new StoredQuery(queryId, text, plans);
    }
}
