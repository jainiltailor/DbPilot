using DbPilot.Plans;
using Microsoft.Data.SqlClient;

namespace DbPilot.Prove;

// Asks SQL Server for the plan it would use, without running the query.
internal static class EstimatedPlan
{
    public static async Task<ExecutionPlan?> ReadAsync(SqlConnection connection, string batch, string statement, CancellationToken cancellationToken)
    {
        var plans = new List<ExecutionPlan>();
        await Execute(connection, "SET SHOWPLAN_XML ON;", cancellationToken);
        try
        {
            await using var command = new SqlCommand(batch, connection);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            do
            {
                while (await reader.ReadAsync(cancellationToken))
                {
                    try
                    {
                        plans.Add(ExecutionPlan.Parse(reader.GetString(0)));
                    }
                    catch (FormatException)
                    {
                        // A plan for the EXEC around the statement has no statement of its own; it is skipped.
                    }
                }
            }
            while (await reader.NextResultAsync(cancellationToken));
        }
        finally
        {
            await Execute(connection, "SET SHOWPLAN_XML OFF;", cancellationToken);
        }

        // The statement's own plan, not the one for the EXEC that runs it.
        return plans.FirstOrDefault(p => Same(p.StatementText, statement)) ?? plans.MaxBy(p => p.Steps.Count);
    }

    private static bool Same(string a, string b) =>
        string.Equals(a.ReplaceLineEndings(" ").Trim(), b.ReplaceLineEndings(" ").Trim(), StringComparison.Ordinal);

    private static async Task Execute(SqlConnection connection, string sql, CancellationToken cancellationToken)
    {
        await using var command = new SqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
