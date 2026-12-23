using Microsoft.Data.SqlClient;

namespace DbPilot.Connect;

// What every command that reads Query Store does first: connect, check the login can read it and that it is on,
// then do the command's own reading. Any problem stops the command with exit code 1 and an explanation.
internal static class QueryStoreSession
{
    public static async Task<int> RunAsync(
        string? connectionOption, Func<string, string?> environment, TextWriter output,
        Func<SqlConnection, ServerFacts, Task<int>> work, CancellationToken cancellationToken)
    {
        var source = ConnectionSource.Resolve(connectionOption, environment);
        if (source.Builder is null)
        {
            output.WriteLine(source.Error);
            return 1;
        }

        try
        {
            await using var sql = new SqlConnection(source.Builder.ConnectionString);
            await sql.OpenAsync(cancellationToken);
            var facts = await ServerFacts.ReadAsync(sql, cancellationToken);

            if (!facts.CanViewDatabaseState)
            {
                output.WriteLine(PermissionMessages.MissingViewDatabaseState(facts));
                return 1;
            }

            if (facts.QueryStoreState is not ("READ_WRITE" or "READ_ONLY"))
            {
                output.WriteLine(PermissionMessages.QueryStoreOff(facts));
                return 1;
            }

            return await work(sql, facts);
        }
        catch (SqlException e)
        {
            output.WriteLine($"Could not read Query Store in {ConnectionSource.Describe(source.Builder)}.");
            output.WriteLine(ConnectionErrors.Explain(e, source.Builder));
            return 1;
        }
    }
}
