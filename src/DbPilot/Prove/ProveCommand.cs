using System.CommandLine;
using System.Xml;
using DbPilot.Causes;
using DbPilot.Connect;
using DbPilot.Plans;
using DbPilot.Reports;
using Microsoft.Data.SqlClient;

namespace DbPilot.Prove;

// dbpilot prove <query id>: measures the query's main cause's fix before and after, on a throwaway copy of the data
// in a Docker container DbPilot creates and removes. The analysed database is only read.
internal static class ProveCommand
{
    public const string DefaultImage = "mcr.microsoft.com/mssql/server:2022-latest";

    public static Command Build(Func<string, string?> environment)
    {
        var queryId = new Argument<long>("query-id") { Description = "The query id shown by dbpilot queries." };
        var connection = new Option<string?>("--connection", "-c")
        {
            Description = $"The connection string. If it is left out, DbPilot reads {ConnectionSource.EnvironmentVariable}.",
        };
        var script = new Option<FileInfo?>("--script") { Description = "A SQL script that creates a copy of the database, run with sqlcmd in the copy." };
        var backup = new Option<FileInfo?>("--backup") { Description = "A backup (.bak) of the database, restored in the copy." };
        var runs = new Option<int>("--runs") { Description = "How many times to run the query before and after, from 1 to 100.", DefaultValueFactory = _ => 10 };
        runs.Validators.Add(r => { if (r.GetValueOrDefault<int>() is < 1 or > 100) r.AddError("--runs must be from 1 to 100."); });
        var hours = new Option<int>("--hours") { Description = "How far back to look when choosing between plans, in hours, from 1 to 720.", DefaultValueFactory = _ => 24 };
        hours.Validators.Add(r => { if (r.GetValueOrDefault<int>() is < 1 or > 720) r.AddError("--hours must be from 1 to 720."); });
        var image = new Option<string>("--image") { Description = "The SQL Server image for the copy. Use the same version as the real server.", DefaultValueFactory = _ => DefaultImage };
        var format = new Option<ReportFormat>("--format", "-f")
        {
            Description = "How to show the results: table (the default), json or markdown.",
            DefaultValueFactory = _ => ReportFormat.Table,
        };
        var outputFile = new Option<FileInfo?>("--output", "-o") { Description = "Write the report to this file instead of the console." };

        var command = new Command("prove", "Measure a suggested fix before and after, on a throwaway copy of the data.")
        {
            queryId, connection, script, backup, runs, hours, image, format, outputFile,
        };
        command.Validators.Add(r =>
        {
            // A missing query id is reported first, on its own.
            if (r.GetResult(queryId) is null || r.GetResult(queryId)!.Tokens.Count == 0)
            {
                return;
            }

            var hasScript = r.GetValue(script) is not null;
            var hasBackup = r.GetValue(backup) is not null;
            if (hasScript == hasBackup)
            {
                r.AddError("Give either --script or --backup, to say how to build the throwaway copy.");
            }
        });
        command.SetAction((parseResult, cancellationToken) => RunAsync(
            new Request(parseResult.GetValue(queryId), parseResult.GetValue(connection), parseResult.GetValue(script), parseResult.GetValue(backup),
                parseResult.GetValue(runs), parseResult.GetValue(hours), parseResult.GetValue(image)!, parseResult.GetValue(format), parseResult.GetValue(outputFile)),
            environment, parseResult.InvocationConfiguration.Output, parseResult.InvocationConfiguration.Error, TimeProvider.System, cancellationToken));
        return command;
    }

    public sealed record Request(
        long QueryId, string? Connection, FileInfo? Script, FileInfo? Backup, int Runs, int Hours, string Image, ReportFormat Format, FileInfo? OutputFile);

    public static Task<int> RunAsync(
        Request request, Func<string, string?> environment, TextWriter output, TextWriter progress, TimeProvider clock, CancellationToken cancellationToken) =>
        QueryStoreSession.RunAsync(request.Connection, environment, output, async (sql, facts) =>
        {
            var source = request.Script ?? request.Backup!;
            if (!source.Exists)
            {
                output.WriteLine($"{source.FullName} does not exist.");
                return 1;
            }

            // 1. Read the query, its plan and its main cause from the real database. Nothing is written there.
            var query = await QueryPlanReader.ReadAsync(sql, request.QueryId, request.Hours, cancellationToken);
            var stored = query?.Plans.FirstOrDefault(p => !string.IsNullOrEmpty(p.PlanXml));
            if (query is null || stored is null)
            {
                output.WriteLine($"Query Store has no query {request.QueryId} with a plan in {facts.DatabaseName}. Run dbpilot queries to see the query ids.");
                return 1;
            }

            ExecutionPlan plan;
            try
            {
                plan = ExecutionPlan.Parse(stored.PlanXml!);
            }
            catch (Exception e) when (e is XmlException or FormatException)
            {
                output.WriteLine($"The plan for query {request.QueryId} could not be read: {e.Message}");
                return 1;
            }

            var cause = CauseRules.Find(plan).FirstOrDefault();
            if (cause is null)
            {
                output.WriteLine($"DbPilot found no known cause in query {request.QueryId}'s plan, so there is no fix to prove.");
                return 1;
            }

            var fix = ProofFix.For(cause, out var whyNot);
            if (fix is null)
            {
                output.WriteLine($"Query {request.QueryId}'s main cause is: {cause.Title}.");
                output.WriteLine(whyNot);
                return 1;
            }

            var provable = ProvableQuery.From(plan);

            // 2. Build the throwaway copy, measure, apply the fix there, measure again. The copy is always removed.
            Measured before, after;
            bool? causeGone;
            try
            {
                await using var copy = await ThrowawayCopy.CreateAsync(request.Image, facts.DatabaseName, request.Script, request.Backup, progress, cancellationToken);
                await using var copySql = new SqlConnection(copy.ConnectionString);
                await copySql.OpenAsync(cancellationToken);

                progress.WriteLine($"Measuring query {request.QueryId} before the fix, {request.Runs} runs...");
                before = await Measurement.MeasureAsync(copySql, provable.Batch(), request.Runs, cancellationToken);

                progress.WriteLine("Applying the fix to the copy...");
                var types = await fix.ApplyAsync(copySql, cancellationToken);
                var afterBatch = provable.Batch(types);

                progress.WriteLine($"Measuring after the fix, {request.Runs} runs...");
                after = await Measurement.MeasureAsync(copySql, afterBatch, request.Runs, cancellationToken);

                var afterPlan = await EstimatedPlan.ReadAsync(copySql, afterBatch, provable.Statement, cancellationToken);
                causeGone = afterPlan is null
                    ? null
                    : !CauseRules.Find(afterPlan).Any(f => f.Cause == cause.Cause && f.Table == cause.Table);
                progress.WriteLine("Removing the copy...");
            }
            catch (Exception e) when (ThrowawayCopy.IsDockerMissing(e))
            {
                output.WriteLine("dbpilot prove needs Docker, to run the throwaway copy. Start Docker and try again.");
                return 1;
            }
            catch (InvalidOperationException e)
            {
                output.WriteLine($"The throwaway copy could not be built: {e.Message}");
                return 1;
            }

            var report = new ProofReport
            {
                Database = facts.DatabaseName,
                QueryId = request.QueryId,
                Cause = cause,
                Fix = fix.Description,
                CopySource = source.Name,
                Image = request.Image,
                Before = before,
                After = after,
                CauseGone = causeGone,
                GeneratedAt = clock.GetUtcNow(),
            };

            await ReportWriter.WriteAsync(request.Format, request.OutputFile, output,
                (console, ascii) => ProofReportFormats.WriteTable(report, console, ascii),
                () => ProofReportFormats.Json(report), () => ProofReportFormats.Markdown(report), cancellationToken);
            return 0;
        }, cancellationToken);
}
