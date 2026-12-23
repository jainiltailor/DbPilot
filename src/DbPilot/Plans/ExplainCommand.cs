using System.CommandLine;
using System.Xml;
using DbPilot.Causes;
using DbPilot.Connect;
using DbPilot.Reports;

namespace DbPilot.Plans;

// dbpilot explain <query id>: loads the query's plan from Query Store and lists its costliest steps. It only reads.
internal static class ExplainCommand
{
    public static Command Build(Func<string, string?> environment)
    {
        var queryId = new Argument<long>("query-id") { Description = "The query id shown by dbpilot queries." };
        var connection = new Option<string?>("--connection", "-c")
        {
            Description = $"The connection string. If it is left out, DbPilot reads {ConnectionSource.EnvironmentVariable}.",
        };
        var hours = new Option<int>("--hours")
        {
            Description = "How far back to look when choosing between plans, in hours, from 1 to 720.",
            DefaultValueFactory = _ => 24,
        };
        hours.Validators.Add(r => { if (r.GetValueOrDefault<int>() is < 1 or > 720) r.AddError("--hours must be from 1 to 720."); });
        var steps = new Option<int>("--steps")
        {
            Description = "How many of the costliest steps to list, from 1 to 50.",
            DefaultValueFactory = _ => 5,
        };
        steps.Validators.Add(r => { if (r.GetValueOrDefault<int>() is < 1 or > 50) r.AddError("--steps must be from 1 to 50."); });
        var format = new Option<ReportFormat>("--format", "-f")
        {
            Description = "How to show the results: table (the default), json or markdown.",
            DefaultValueFactory = _ => ReportFormat.Table,
        };
        var outputFile = new Option<FileInfo?>("--output", "-o") { Description = "Write the report to this file instead of the console." };

        var command = new Command("explain", "Read a query's execution plan, list the steps that cost the most and name the cause.")
        {
            queryId, connection, hours, steps, format, outputFile,
        };
        command.SetAction((parseResult, cancellationToken) => RunAsync(
            new Request(parseResult.GetValue(queryId), parseResult.GetValue(connection), parseResult.GetValue(hours),
                parseResult.GetValue(steps), parseResult.GetValue(format), parseResult.GetValue(outputFile)),
            environment, parseResult.InvocationConfiguration.Output, TimeProvider.System, cancellationToken));
        return command;
    }

    public sealed record Request(long QueryId, string? Connection, int Hours, int Steps, ReportFormat Format, FileInfo? OutputFile);

    public static Task<int> RunAsync(
        Request request, Func<string, string?> environment, TextWriter output, TimeProvider clock, CancellationToken cancellationToken) =>
        QueryStoreSession.RunAsync(request.Connection, environment, output, async (sql, facts) =>
        {
            var query = await QueryPlanReader.ReadAsync(sql, request.QueryId, request.Hours, cancellationToken);
            if (query is null)
            {
                output.WriteLine($"Query Store has no query {request.QueryId} in {facts.DatabaseName}. Run dbpilot queries to see the query ids.");
                return 1;
            }

            var chosen = query.Plans.FirstOrDefault(p => !string.IsNullOrEmpty(p.PlanXml));
            if (chosen is null)
            {
                output.WriteLine($"Query Store has no execution plan for query {request.QueryId}. SQL Server does not keep the plans of some statements, such as very large ones.");
                return 1;
            }

            ExecutionPlan plan;
            try
            {
                plan = ExecutionPlan.Parse(chosen.PlanXml!);
            }
            catch (Exception e) when (e is XmlException or FormatException)
            {
                output.WriteLine($"The plan for query {request.QueryId} could not be read: {e.Message}");
                return 1;
            }

            var report = new PlanReport
            {
                Database = facts.DatabaseName,
                Hours = request.Hours,
                QueryId = query.QueryId,
                QueryText = query.Text,
                PlanId = chosen.PlanId,
                PlanCount = query.Plans.Count,
                Plan = plan,
                Costliest = plan.Costliest(request.Steps),
                Causes = CauseRules.Find(plan),
                GeneratedAt = clock.GetUtcNow(),
            };

            await ReportWriter.WriteAsync(request.Format, request.OutputFile, output,
                (console, ascii) => PlanReportFormats.WriteTable(report, console, ascii),
                () => PlanReportFormats.Json(report), () => PlanReportFormats.Markdown(report), cancellationToken);
            return 0;
        }, cancellationToken);
}
