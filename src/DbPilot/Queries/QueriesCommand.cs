using System.CommandLine;
using System.Globalization;
using DbPilot.Connect;
using Microsoft.Data.SqlClient;

namespace DbPilot.Queries;

// dbpilot queries: lists the slowest queries from Query Store. It only reads.
internal static class QueriesCommand
{
    public static Command Build(Func<string, string?> environment)
    {
        var connection = new Option<string?>("--connection", "-c")
        {
            Description = $"The connection string. If it is left out, DbPilot reads {ConnectionSource.EnvironmentVariable}.",
        };
        var by = new Option<RankBy>("--by")
        {
            Description = "What to rank by: duration (the default), cpu or reads. Each is the total over every run.",
            DefaultValueFactory = _ => Ranking.Default,
        };
        var top = new Option<int>("--top")
        {
            Description = "How many queries to list, from 1 to 100.",
            DefaultValueFactory = _ => 10,
        };
        top.Validators.Add(result =>
        {
            if (result.GetValueOrDefault<int>() is < 1 or > 100) result.AddError("--top must be from 1 to 100.");
        });
        var hours = new Option<int>("--hours")
        {
            Description = "How far back to look, in hours, from 1 to 720 (30 days).",
            DefaultValueFactory = _ => 24,
        };
        hours.Validators.Add(result =>
        {
            if (result.GetValueOrDefault<int>() is < 1 or > 720) result.AddError("--hours must be from 1 to 720.");
        });

        var command = new Command("queries", "List the slowest queries by duration, CPU or reads.") { connection, by, top, hours };
        command.SetAction((parseResult, cancellationToken) => RunAsync(
            parseResult.GetValue(connection), parseResult.GetValue(by), parseResult.GetValue(top), parseResult.GetValue(hours),
            environment, parseResult.InvocationConfiguration.Output, cancellationToken));
        return command;
    }

    public static async Task<int> RunAsync(
        string? connectionOption, RankBy by, int top, int hours, Func<string, string?> environment, TextWriter output, CancellationToken cancellationToken)
    {
        var source = ConnectionSource.Resolve(connectionOption, environment);
        if (source.Builder is null)
        {
            output.WriteLine(source.Error);
            return 1;
        }

        IReadOnlyList<QueryStats> queries;
        ServerFacts facts;
        try
        {
            await using var sql = new SqlConnection(source.Builder.ConnectionString);
            await sql.OpenAsync(cancellationToken);
            facts = await ServerFacts.ReadAsync(sql, cancellationToken);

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

            queries = await QueryStoreReader.ReadAsync(sql, hours, cancellationToken);
        }
        catch (SqlException e)
        {
            output.WriteLine($"Could not read Query Store in {ConnectionSource.Describe(source.Builder)}.");
            output.WriteLine(ConnectionErrors.Explain(e, source.Builder));
            return 1;
        }

        var window = hours == 1 ? "the last hour" : $"the last {hours} hours";
        if (queries.Count == 0)
        {
            output.WriteLine($"Query Store has no queries in {facts.DatabaseName} from {window}. Run the application's usual work, then try again.");
            return 0;
        }

        var ranked = Ranking.Top(queries, by, top);
        output.WriteLine($"Slowest queries in {facts.DatabaseName} over {window}, by {Ranking.Describe(by)}:");
        output.WriteLine();
        WriteTable(ranked, output);
        output.WriteLine();
        output.WriteLine($"{ranked.Count} of {queries.Count} queries. Explain one with: dbpilot explain <query id>");
        return 0;
    }

    private static void WriteTable(IReadOnlyList<QueryStats> queries, TextWriter output)
    {
        string[] headings = ["#", "Query id", "Total time", "Runs", "Avg time", "CPU", "Avg reads", "Query"];
        var rows = queries.Select((q, i) => new[]
        {
            (i + 1).ToString(CultureInfo.InvariantCulture),
            q.QueryId.ToString(CultureInfo.InvariantCulture),
            Format.Duration(q.TotalDurationMs),
            q.Executions.ToString("N0", CultureInfo.InvariantCulture),
            Format.Duration(q.AverageDurationMs),
            Format.Duration(q.TotalCpuMs),
            q.AverageReads.ToString("N0", CultureInfo.InvariantCulture),
            QueryText.Summarise(q.Text, 70),
        }).ToList();

        var widths = headings.Select((h, c) => Math.Max(h.Length, rows.Max(r => r[c].Length))).ToArray();
        // Numbers are right-aligned so they line up; the query text is left-aligned.
        string Line(string[] cells) => string.Join("  ", cells.Select((cell, c) =>
            c == cells.Length - 1 ? cell : c >= 2 ? cell.PadLeft(widths[c]) : cell.PadRight(widths[c]))).TrimEnd();

        output.WriteLine(Line(headings));
        foreach (var row in rows)
        {
            output.WriteLine(Line(row));
        }
    }
}

internal static class Format
{
    // 0.4 ms, 62 ms, 1.24 s, 3.5 min: short enough for a table, precise enough to compare.
    public static string Duration(double milliseconds) => milliseconds switch
    {
        < 1 => milliseconds.ToString("0.0", CultureInfo.InvariantCulture) + " ms",
        < 1000 => milliseconds.ToString("0", CultureInfo.InvariantCulture) + " ms",
        < 60_000 => (milliseconds / 1000).ToString("0.00", CultureInfo.InvariantCulture) + " s",
        _ => (milliseconds / 60_000).ToString("0.0", CultureInfo.InvariantCulture) + " min",
    };
}
