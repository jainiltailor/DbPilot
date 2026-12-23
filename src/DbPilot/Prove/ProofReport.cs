using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using DbPilot.Causes;
using DbPilot.Queries;
using DbPilot.Reports;
using Spectre.Console;

namespace DbPilot.Prove;

// What dbpilot prove measured: the query before and after its fix, on a throwaway copy.
internal sealed record ProofReport
{
    public required string Database { get; init; }
    public required long QueryId { get; init; }
    public required Finding Cause { get; init; }
    public required string Fix { get; init; }
    public required string CopySource { get; init; }
    public required string Image { get; init; }
    public required Measured Before { get; init; }
    public required Measured After { get; init; }
    public required bool? CauseGone { get; init; }
    public required DateTimeOffset GeneratedAt { get; init; }

    public static string Ms(double ms) => ms.ToString(ms < 10 ? "0.00" : ms < 100 ? "0.0" : "N0", CultureInfo.InvariantCulture) + " ms";

    public static string Reads(long reads) => reads.ToString("N0", CultureInfo.InvariantCulture);

    // "98% faster", "12% more", "no change"
    public static string Change(double before, double after, string less, string more)
    {
        if (before <= 0 || Math.Abs(after - before) < 1e-9)
        {
            return "no change";
        }

        var change = (before - after) / before;
        var percent = Math.Abs(change) * 100;
        // Near 100%, one decimal rounded down, so 99.93% shows as 99.9% and never as a full 100%.
        var text = (percent >= 99.5 ? (Math.Floor(percent * 10) / 10).ToString("0.0", CultureInfo.InvariantCulture)
            : percent.ToString(percent < 10 ? "0.0" : "0", CultureInfo.InvariantCulture)) + "%";
        return change > 0 ? $"{text} {less}" : $"{text} {more}";
    }

    public string Verdict => CauseGone switch
    {
        true => "After the fix, SQL Server's plan no longer shows this cause.",
        false => "After the fix, SQL Server's plan still shows this cause.",
        null => "DbPilot could not read the plan after the fix.",
    };

    public string Closing => $"The copy has been removed. Nothing was changed in {Database}.";
}

internal static class ProofReportFormats
{
    public static void WriteTable(ProofReport r, IAnsiConsole console, bool ascii)
    {
        console.WriteLine($"Proof for query {r.QueryId} in {r.Database}, on a throwaway copy from {r.CopySource}.");
        console.WriteLine($"Cause: [{r.Cause.Severity}] {r.Cause.Title}");
        console.WriteLine("Fix, applied to the copy only:");
        foreach (var line in r.Fix.ReplaceLineEndings("\n").Split('\n'))
        {
            console.WriteLine($"  {line}");
        }

        console.WriteLine();
        var table = new Table().Border(ascii ? TableBorder.Ascii : TableBorder.Rounded);
        table.AddColumn(new TableColumn("").NoWrap());
        table.AddColumn(new TableColumn("Before").RightAligned().NoWrap());
        table.AddColumn(new TableColumn("After").RightAligned().NoWrap());
        table.AddColumn(new TableColumn("Change").RightAligned().NoWrap());
        table.AddRow($"Time, median of {r.Before.Runs} runs", ProofReport.Ms(r.Before.MedianMs), ProofReport.Ms(r.After.MedianMs),
            ProofReport.Change(r.Before.MedianMs, r.After.MedianMs, "faster", "slower"));
        table.AddRow("Fastest to slowest run", $"{ProofReport.Ms(r.Before.FastestMs)} to {ProofReport.Ms(r.Before.SlowestMs)}",
            $"{ProofReport.Ms(r.After.FastestMs)} to {ProofReport.Ms(r.After.SlowestMs)}", "");
        table.AddRow("Logical reads per run", ProofReport.Reads(r.Before.LogicalReads), ProofReport.Reads(r.After.LogicalReads),
            ProofReport.Change(r.Before.LogicalReads, r.After.LogicalReads, "fewer", "more"));
        console.Write(table);
        console.WriteLine();
        console.WriteLine(r.Verdict);
        console.WriteLine(r.Closing);
        console.WriteLine("Times are on this machine with a warm cache; logical reads are 8 KB pages and do not depend on the machine.");
    }

    public static string Json(ProofReport r) => JsonSerializer.Serialize(new
    {
        dbpilotVersion = QueryReport.DbPilotVersion,
        generatedAt = r.GeneratedAt,
        database = r.Database,
        queryId = r.QueryId,
        cause = r.Cause.Cause.ToString(),
        severity = r.Cause.Severity.ToString(),
        title = r.Cause.Title,
        fix = r.Fix.ReplaceLineEndings("\n"),
        copy = new { source = r.CopySource, image = r.Image, removed = true },
        runs = r.Before.Runs,
        before = new { medianMs = Math.Round(r.Before.MedianMs, 3), fastestMs = Math.Round(r.Before.FastestMs, 3), slowestMs = Math.Round(r.Before.SlowestMs, 3), logicalReads = r.Before.LogicalReads },
        after = new { medianMs = Math.Round(r.After.MedianMs, 3), fastestMs = Math.Round(r.After.FastestMs, 3), slowestMs = Math.Round(r.After.SlowestMs, 3), logicalReads = r.After.LogicalReads },
        causeGone = r.CauseGone,
    }, new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }) + Environment.NewLine;

    public static string Markdown(ProofReport r)
    {
        var md = new StringBuilder();
        md.AppendLine($"# Proof for query {r.QueryId} in {r.Database}");
        md.AppendLine();
        md.AppendLine($"Measured on a throwaway copy from `{r.CopySource}`, then removed. Nothing was changed in {r.Database}.");
        md.AppendLine();
        md.AppendLine($"**Cause:** {r.Cause.Severity}: {r.Cause.Title}");
        md.AppendLine();
        md.AppendLine("**Fix, applied to the copy only:**");
        md.AppendLine();
        md.AppendLine("```sql");
        md.AppendLine(r.Fix.ReplaceLineEndings("\n"));
        md.AppendLine("```");
        md.AppendLine();
        md.AppendLine("| | Before | After | Change |");
        md.AppendLine("|:--|--:|--:|--:|");
        md.AppendLine($"| Time, median of {r.Before.Runs} runs | {ProofReport.Ms(r.Before.MedianMs)} | {ProofReport.Ms(r.After.MedianMs)} | {ProofReport.Change(r.Before.MedianMs, r.After.MedianMs, "faster", "slower")} |");
        md.AppendLine($"| Fastest to slowest run | {ProofReport.Ms(r.Before.FastestMs)} to {ProofReport.Ms(r.Before.SlowestMs)} | {ProofReport.Ms(r.After.FastestMs)} to {ProofReport.Ms(r.After.SlowestMs)} | |");
        md.AppendLine($"| Logical reads per run | {ProofReport.Reads(r.Before.LogicalReads)} | {ProofReport.Reads(r.After.LogicalReads)} | {ProofReport.Change(r.Before.LogicalReads, r.After.LogicalReads, "fewer", "more")} |");
        md.AppendLine();
        md.AppendLine(r.Verdict);
        md.AppendLine();
        md.AppendLine("---");
        md.AppendLine();
        md.AppendLine($"Made by DbPilot {QueryReport.DbPilotVersion} on {r.GeneratedAt.UtcDateTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)} UTC, with {r.Image}. " +
                      "Times are on that machine with a warm cache; logical reads are 8 KB pages and do not depend on the machine.");
        return md.ToString();
    }
}
