using System.CommandLine;
using System.Globalization;
using DbPilot.Connect;
using DbPilot.Reports;
using Microsoft.Data.SqlClient;
using Spectre.Console;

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

        var format = new Option<ReportFormat>("--format", "-f")
        {
            Description = "How to show the results: table (the default), json or markdown.",
            DefaultValueFactory = _ => ReportFormat.Table,
        };
        var outputFile = new Option<FileInfo?>("--output", "-o")
        {
            Description = "Write the report to this file instead of the console.",
        };

        var command = new Command("queries", "List the slowest queries by duration, CPU or reads.") { connection, by, top, hours, format, outputFile };
        command.SetAction((parseResult, cancellationToken) => RunAsync(
            new Request(parseResult.GetValue(connection), parseResult.GetValue(by), parseResult.GetValue(top), parseResult.GetValue(hours),
                parseResult.GetValue(format), parseResult.GetValue(outputFile)),
            environment, parseResult.InvocationConfiguration.Output, TimeProvider.System, cancellationToken));
        return command;
    }

    public sealed record Request(string? Connection, RankBy By, int Top, int Hours, ReportFormat Format, FileInfo? OutputFile);

    public static async Task<int> RunAsync(
        Request request, Func<string, string?> environment, TextWriter output, TimeProvider clock, CancellationToken cancellationToken)
    {
        var source = ConnectionSource.Resolve(request.Connection, environment);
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

            queries = await QueryStoreReader.ReadAsync(sql, request.Hours, cancellationToken);
        }
        catch (SqlException e)
        {
            output.WriteLine($"Could not read Query Store in {ConnectionSource.Describe(source.Builder)}.");
            output.WriteLine(ConnectionErrors.Explain(e, source.Builder));
            return 1;
        }

        var report = new QueryReport
        {
            Database = facts.DatabaseName,
            Hours = request.Hours,
            RankedBy = request.By,
            GeneratedAt = clock.GetUtcNow(),
            QueriesFound = queries.Count,
            Queries = Ranking.Top(queries, request.By, request.Top),
        };

        var text = request.Format switch
        {
            ReportFormat.Json => JsonReport.Render(report),
            ReportFormat.Markdown => MarkdownReport.Render(report),
            // In a terminal the table uses its width and styles; in a file or a pipe it is plain text, 160 columns wide.
            _ when request.OutputFile is null && ReferenceEquals(output, Console.Out) && !Console.IsOutputRedirected => null,
            _ => RenderPlainTable(report),
        };

        if (text is null)
        {
            TableReport.Write(report, AnsiConsole.Console);
        }
        else if (request.OutputFile is null)
        {
            output.Write(text);
        }
        else
        {
            await File.WriteAllTextAsync(request.OutputFile.FullName, text, cancellationToken);
            output.WriteLine($"Report written to {request.OutputFile.FullName}");
        }

        return 0;
    }

    internal static string RenderPlainTable(QueryReport report)
    {
        var writer = new StringWriter();
        var console = AnsiConsole.Create(new AnsiConsoleSettings
        {
            Ansi = AnsiSupport.No,
            ColorSystem = ColorSystemSupport.NoColors,
            Interactive = InteractionSupport.No,
            Out = new AnsiConsoleOutput(writer),
            // Spectre turns styles back on when it detects a CI service such as GitHub Actions,
            // which would put escape codes in a file. A file never gets them.
            Enrichment = new ProfileEnrichment { UseDefaultEnrichers = false },
        });
        console.Profile.Capabilities.Ansi = false;
        console.Profile.Width = 160;
        TableReport.Write(report, console, ascii: true);
        return writer.ToString();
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
