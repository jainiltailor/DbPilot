using System.Globalization;
using System.Text;
using DbPilot.Queries;

namespace DbPilot.Reports;

// JK's part: the Markdown layout, for pull request comments, tickets and wikis.
// It reads top to bottom as an answer: what was looked at, the ranking at a glance, then each query in full.
internal static class MarkdownReport
{
    public static string Render(QueryReport report)
    {
        var md = new StringBuilder();
        md.AppendLine($"# Slowest queries in {report.Database}");
        md.AppendLine();
        md.AppendLine($"Ranked by **{Ranking.Describe(report.RankedBy)}** over {report.Window}, from Query Store. " +
                      $"Showing {report.Queries.Count} of {report.QueriesFound} queries.");
        md.AppendLine();

        if (report.Queries.Count == 0)
        {
            md.AppendLine("Query Store has no queries from this period.");
            AppendFooter(md, report);
            return md.ToString();
        }

        md.AppendLine("| # | Query id | Total time | Runs | Avg time | CPU | Avg reads | Query |");
        md.AppendLine("|--:|--:|--:|--:|--:|--:|--:|:--|");
        foreach (var (q, i) in report.Queries.Select((q, i) => (q, i)))
        {
            md.AppendLine(string.Join(" | ",
                $"| {i + 1}",
                $"[{q.QueryId}](#query-{q.QueryId})",
                Format.Duration(q.TotalDurationMs),
                q.Executions.ToString("N0", CultureInfo.InvariantCulture),
                Format.Duration(q.AverageDurationMs),
                Format.Duration(q.TotalCpuMs),
                q.AverageReads.ToString("N0", CultureInfo.InvariantCulture),
                InlineCode(QueryText.Summarise(q.Text, 60))) + " |");
        }

        md.AppendLine();
        md.AppendLine("## The queries in full");
        foreach (var (q, i) in report.Queries.Select((q, i) => (q, i)))
        {
            md.AppendLine();
            md.AppendLine($"### Query {q.QueryId}");
            md.AppendLine();
            md.AppendLine($"Rank {i + 1}. {q.Executions.ToString("N0", CultureInfo.InvariantCulture)} runs, " +
                          $"{Format.Duration(q.TotalDurationMs)} in total, {Format.Duration(q.AverageDurationMs)} on average, " +
                          $"{(q.Plans == 1 ? "1 plan" : $"{q.Plans} plans")}. " +
                          $"Last run {q.LastRun.UtcDateTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)} UTC.");
            md.AppendLine();
            var fence = q.Text.Contains("```") ? "~~~~" : "```";
            md.AppendLine(fence + "sql");
            md.AppendLine(q.Text.Trim());
            md.AppendLine(fence);
            md.AppendLine();
            md.AppendLine($"Explain it with `dbpilot explain {q.QueryId}`.");
        }

        AppendFooter(md, report);
        return md.ToString();
    }

    private static void AppendFooter(StringBuilder md, QueryReport report)
    {
        md.AppendLine();
        md.AppendLine("---");
        md.AppendLine();
        md.AppendLine($"Made by DbPilot {QueryReport.DbPilotVersion} on " +
                      $"{report.GeneratedAt.UtcDateTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)} UTC. " +
                      "Times are totals over every run; reads are 8 KB pages.");
    }

    // A table cell can hold neither a pipe nor a backtick inside inline code, so both are replaced.
    private static string InlineCode(string text) => "`" + text.Replace("`", "'").Replace("|", "\\|") + "`";
}
