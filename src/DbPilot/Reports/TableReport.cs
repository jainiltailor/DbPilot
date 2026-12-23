using System.Globalization;
using DbPilot.Queries;
using Spectre.Console;

namespace DbPilot.Reports;

// The console table: for reading in a terminal.
internal static class TableReport
{
    // ascii draws the borders with plain characters, for files and redirected output.
    public static void Write(QueryReport report, IAnsiConsole console, bool ascii = false)
    {
        console.WriteLine($"Slowest queries in {report.Database} over {report.Window}, by {Ranking.Describe(report.RankedBy)}:");
        console.WriteLine();

        if (report.Queries.Count == 0)
        {
            console.WriteLine($"Query Store has no queries from {report.Window}. Run the application's usual work, then try again.");
            return;
        }

        // The column the ranking is based on is highlighted, so the order makes sense at a glance.
        var ranked = report.RankedBy switch { RankBy.Cpu => 5, RankBy.Reads => 6, _ => 2 };
        string[] headings = ["#", "Query id", "Total time", "Runs", "Avg time", "CPU", "Avg reads"];
        var numbers = report.Queries.Select((q, i) => new[]
        {
            (i + 1).ToString(CultureInfo.InvariantCulture),
            q.QueryId.ToString(CultureInfo.InvariantCulture),
            Format.Duration(q.TotalDurationMs),
            q.Executions.ToString("N0", CultureInfo.InvariantCulture),
            Format.Duration(q.AverageDurationMs),
            Format.Duration(q.TotalCpuMs),
            q.AverageReads.ToString("N0", CultureInfo.InvariantCulture),
        }).ToList();

        // The numbers keep their full width; the query text gets what is left, cut to one line with dots.
        var widths = headings.Select((h, c) => Math.Max(h.Length, numbers.Max(row => row[c].Length))).ToArray();
        var queryWidth = Math.Max(20, console.Profile.Width - widths.Sum() - 3 * (headings.Length + 1) - 1);

        var table = new Table().Border(ascii ? TableBorder.Ascii : TableBorder.Rounded);
        foreach (var (heading, c) in headings.Select((h, c) => (h, c)))
        {
            table.AddColumn(new TableColumn(heading).RightAligned().NoWrap().Width(widths[c]));
        }
        table.AddColumn(new TableColumn("Query").NoWrap().Width(queryWidth));

        foreach (var (query, i) in report.Queries.Select((q, i) => (q, i)))
        {
            var cells = numbers[i].Select((cell, c) => c == ranked ? new Markup($"[bold]{Markup.Escape(cell)}[/]") : new Markup(Markup.Escape(cell)));
            table.AddRow([.. cells, new Markup(Markup.Escape(QueryText.Summarise(query.Text, queryWidth)))]);
        }

        console.Write(table);
        console.WriteLine();
        console.WriteLine($"{report.Queries.Count} of {report.QueriesFound} queries. Explain one with: dbpilot explain <query id>");
    }
}
