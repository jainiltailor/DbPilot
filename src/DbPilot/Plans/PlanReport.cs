using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using DbPilot.Causes;
using DbPilot.Queries;
using DbPilot.Reports;
using Spectre.Console;

namespace DbPilot.Plans;

// What dbpilot explain found for one query: its plan and the steps that cost the most.
internal sealed record PlanReport
{
    public required string Database { get; init; }
    public required int Hours { get; init; }
    public required long QueryId { get; init; }
    public required string QueryText { get; init; }
    public required long PlanId { get; init; }
    public required int PlanCount { get; init; }
    public required ExecutionPlan Plan { get; init; }
    public required IReadOnlyList<PlanStep> Costliest { get; init; }
    public required IReadOnlyList<Finding> Causes { get; init; }
    public required DateTimeOffset GeneratedAt { get; init; }

    public string PlanChoice => PlanCount == 1
        ? $"Plan {PlanId}, its only plan."
        : $"Plan {PlanId}, the one of its {PlanCount} plans that cost the most time over the last {Hours} hours.";

    public static string Share(double share) => (share * 100).ToString("0.0", CultureInfo.InvariantCulture) + "%";

    public static string Rows(double rows) => rows.ToString(rows < 10 ? "0.#" : "N0", CultureInfo.InvariantCulture);
}

internal static class PlanReportFormats
{
    public static void WriteTable(PlanReport report, IAnsiConsole console, bool ascii)
    {
        console.WriteLine($"Query {report.QueryId} in {report.Database}: {QueryText.Summarise(report.QueryText, 100)}");
        console.WriteLine($"{report.PlanChoice} Estimated cost {Cost(report.Plan.StatementCost)}.");
        console.WriteLine();
        console.WriteLine("Costliest steps:");

        var table = new Table().Border(ascii ? TableBorder.Ascii : TableBorder.Rounded);
        table.AddColumn(new TableColumn("Step").RightAligned().NoWrap());
        table.AddColumn(new TableColumn("Operator").NoWrap());
        table.AddColumn(new TableColumn("On"));
        table.AddColumn(new TableColumn("Share of cost").RightAligned().NoWrap());
        table.AddColumn(new TableColumn("Est. rows").RightAligned().NoWrap());
        table.AddColumn(new TableColumn("Est. rows read").RightAligned().NoWrap());
        table.AddColumn(new TableColumn("Est. runs").RightAligned().NoWrap());

        foreach (var step in report.Costliest)
        {
            table.AddRow(
                step.NodeId.ToString(CultureInfo.InvariantCulture),
                Markup.Escape(step.Operator),
                Markup.Escape(step.Object ?? "-"),
                PlanReport.Share(report.Plan.ShareOfCost(step)),
                PlanReport.Rows(step.EstimatedRows),
                step.EstimatedRowsRead is { } read ? PlanReport.Rows(read) : "-",
                PlanReport.Rows(step.EstimatedExecutions));
        }

        console.Write(table);
        console.WriteLine();

        if (report.Causes.Count == 0)
        {
            console.WriteLine("No known cause found. DbPilot looks for implicit conversions, large scans, key lookups and missing indexes.");
        }
        else
        {
            console.WriteLine(report.Causes.Count == 1 ? "Cause:" : "Causes, the main one first:");
            foreach (var (finding, n) in report.Causes.Select((f, i) => (f, i + 1)))
            {
                console.WriteLine();
                var fix = FixSuggestions.For(finding);
                console.WriteLine($"{n}. [{finding.Severity}] {finding.Title}{(finding.StepNodeId is { } node ? $" (step {node})" : "")}");
                console.WriteLine($"   {finding.Explanation}");
                console.WriteLine();
                console.WriteLine("   Suggested fix, not applied. Review it before running it yourself:");
                foreach (var line in fix.Sql.ReplaceLineEndings("\n").Split('\n'))
                {
                    console.WriteLine($"     {line}");
                }

                console.WriteLine($"   {fix.Explanation}");
            }
        }

        console.WriteLine();
        console.WriteLine("Estimates come from the plan SQL Server chose; Est. rows are per run.");
    }

    public static string Json(PlanReport report) => JsonSerializer.Serialize(new
    {
        dbpilotVersion = QueryReport.DbPilotVersion,
        generatedAt = report.GeneratedAt,
        database = report.Database,
        queryId = report.QueryId,
        planId = report.PlanId,
        plans = report.PlanCount,
        statementCost = report.Plan.StatementCost,
        queryText = report.QueryText,
        costliestSteps = report.Costliest.Select(s => new
        {
            nodeId = s.NodeId,
            @operator = s.Operator,
            physicalOp = s.PhysicalOp,
            logicalOp = s.LogicalOp,
            @object = s.Object,
            ownCost = Math.Round(s.OwnCost, 6),
            shareOfCost = Math.Round(report.Plan.ShareOfCost(s), 4),
            estimatedRows = s.EstimatedRows,
            estimatedRowsRead = s.EstimatedRowsRead,
            estimatedExecutions = s.EstimatedExecutions,
            parallel = s.Parallel,
        }),
        causes = report.Causes.Select(f => new
        {
            cause = f.Cause.ToString(),
            severity = f.Severity.ToString(),
            title = f.Title,
            explanation = f.Explanation,
            fix = new { sql = FixSuggestions.For(f).Sql.ReplaceLineEndings("\n"), explanation = FixSuggestions.For(f).Explanation, applied = false },
            step = f.StepNodeId,
            table = f.Table,
            columns = f.Columns,
        }),
    }, new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }) + Environment.NewLine;

    public static string Markdown(PlanReport report)
    {
        var md = new StringBuilder();
        md.AppendLine($"# Query {report.QueryId} in {report.Database}");
        md.AppendLine();
        md.AppendLine($"{report.PlanChoice} Estimated cost {Cost(report.Plan.StatementCost)}.");
        md.AppendLine();
        md.AppendLine("```sql");
        md.AppendLine(report.QueryText.Trim());
        md.AppendLine("```");
        md.AppendLine();
        md.AppendLine("## Costliest steps");
        md.AppendLine();
        md.AppendLine("| Step | Operator | On | Share of cost | Est. rows | Est. rows read | Est. runs |");
        md.AppendLine("|--:|:--|:--|--:|--:|--:|--:|");
        foreach (var s in report.Costliest)
        {
            md.AppendLine($"| {s.NodeId} | {s.Operator} | {(s.Object is null ? "-" : "`" + s.Object.Replace("|", "\\|") + "`")} | " +
                          $"{PlanReport.Share(report.Plan.ShareOfCost(s))} | {PlanReport.Rows(s.EstimatedRows)} | " +
                          $"{(s.EstimatedRowsRead is { } read ? PlanReport.Rows(read) : "-")} | {PlanReport.Rows(s.EstimatedExecutions)} |");
        }

        md.AppendLine();
        md.AppendLine("## Causes");
        md.AppendLine();
        if (report.Causes.Count == 0)
        {
            md.AppendLine("No known cause found. DbPilot looks for implicit conversions, large scans, key lookups and missing indexes.");
        }

        foreach (var (finding, n) in report.Causes.Select((f, i) => (f, i + 1)))
        {
            var fix = FixSuggestions.For(finding);
            md.AppendLine($"{n}. **{finding.Severity}: {finding.Title}**{(finding.StepNodeId is { } node ? $" (step {node})" : "")}  ");
            md.AppendLine($"   {finding.Explanation}");
            md.AppendLine();
            md.AppendLine("   Suggested fix, not applied. Review it before running it yourself:");
            md.AppendLine();
            md.AppendLine("   ```sql");
            foreach (var line in fix.Sql.ReplaceLineEndings("\n").Split('\n'))
            {
                md.AppendLine($"   {line}");
            }

            md.AppendLine("   ```");
            md.AppendLine();
            md.AppendLine($"   {fix.Explanation}");
            md.AppendLine();
        }

        md.AppendLine();
        md.AppendLine("---");
        md.AppendLine();
        md.AppendLine($"Made by DbPilot {QueryReport.DbPilotVersion} on {report.GeneratedAt.UtcDateTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)} UTC. " +
                      "Estimates come from the plan SQL Server chose; Est. rows are per run.");
        return md.ToString();
    }

    private static string Cost(double cost) => cost.ToString(cost < 10 ? "0.###" : "N1", CultureInfo.InvariantCulture);
}
