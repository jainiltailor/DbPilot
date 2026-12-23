using System.CommandLine;
using Microsoft.Data.SqlClient;

namespace DbPilot.Connect;

// dbpilot connect: connects, reads what it needs to know, and says whether DbPilot can work here.
// It runs one query, which only reads.
internal static class ConnectCommand
{
    public static Command Build(Func<string, string?> environment)
    {
        var connection = new Option<string?>("--connection", "-c")
        {
            Description = $"The connection string. If it is left out, DbPilot reads {ConnectionSource.EnvironmentVariable}, which keeps the password out of your command history.",
        };

        var command = new Command("connect", "Test the connection and check the login only has the read permissions DbPilot needs.")
        {
            connection,
        };

        command.SetAction((parseResult, cancellationToken) =>
            RunAsync(parseResult.GetValue(connection), environment, parseResult.InvocationConfiguration.Output, cancellationToken));

        return command;
    }

    public static async Task<int> RunAsync(string? connectionOption, Func<string, string?> environment, TextWriter output, CancellationToken cancellationToken)
    {
        var source = ConnectionSource.Resolve(connectionOption, environment);
        if (source.Builder is null)
        {
            output.WriteLine(source.Error);
            return 1;
        }

        var target = ConnectionSource.Describe(source.Builder);
        ServerFacts facts;
        try
        {
            await using var sql = new SqlConnection(source.Builder.ConnectionString);
            await sql.OpenAsync(cancellationToken);
            facts = await ServerFacts.ReadAsync(sql, cancellationToken);
        }
        catch (SqlException e)
        {
            output.WriteLine($"Could not connect to {target}.");
            output.WriteLine(ConnectionErrors.Explain(e, source.Builder));
            return 1;
        }

        output.WriteLine($"Connected to {target}.");
        output.WriteLine();

        var checks = ConnectionReport.Evaluate(facts);
        foreach (var check in checks)
        {
            output.WriteLine($"{Label(check.Status),-9}{check.Name}");
            output.WriteLine($"         {check.Detail}");
        }

        output.WriteLine();
        var missing = checks.Count(c => c.Status == CheckStatus.Missing);
        var warnings = checks.Count(c => c.Status == CheckStatus.Warning);
        if (missing > 0)
        {
            output.WriteLine($"Not ready: {Count(missing, "check")} must be fixed before DbPilot can analyse {facts.DatabaseName}.");
            return 1;
        }

        output.WriteLine(warnings == 0
            ? $"Ready: DbPilot can analyse {facts.DatabaseName}."
            : $"Ready, with {Count(warnings, "warning")}: DbPilot can analyse {facts.DatabaseName}.");
        return 0;
    }

    private static string Label(CheckStatus status) => status switch
    {
        CheckStatus.Ok => "OK",
        CheckStatus.Warning => "WARNING",
        _ => "MISSING",
    };

    private static string Count(int n, string word) => n == 1 ? $"1 {word}" : $"{n} {word}s";
}
