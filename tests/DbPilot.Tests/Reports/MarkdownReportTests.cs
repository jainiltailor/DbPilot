using DbPilot.Reports;
using static DbPilot.Tests.Reports.ReportSamples;

namespace DbPilot.Tests.Reports;

// JK's part: the Markdown layout.
public class MarkdownReportTests
{
    private static string[] Lines(string markdown) => markdown.ReplaceLineEndings("\n").Split('\n');

    [Fact]
    public void It_reads_top_to_bottom_title_summary_table_details_footer()
    {
        var lines = Lines(MarkdownReport.Render(Report(Query(9, CityQuery), Query(6, "SELECT 1", totalMs: 843))));

        Assert.Equal("# Slowest queries in ShopSample", lines[0]);
        Assert.Equal("Ranked by **total duration** over the last 24 hours, from Query Store. Showing 2 of 87 queries.", lines[2]);
        Assert.Equal("| # | Query id | Total time | Runs | Avg time | CPU | Avg reads | Query |", lines[4]);
        Assert.Equal("|--:|--:|--:|--:|--:|--:|--:|:--|", lines[5]);
        Assert.Equal("| 1 | [9](#query-9) | 2.55 s | 40 | 64 ms | 35.52 s | 6,831 | `SELECT COUNT(*) AS Orders FROM dbo.Orders WHERE ShippingC...` |", lines[6]);
        Assert.StartsWith("| 2 | [6](#query-6) | 843 ms |", lines[7]);

        var order = new[] { "## The queries in full", "### Query 9", "```sql", "### Query 6", "---" }
            .Select(heading => Array.IndexOf(lines, heading)).ToList();
        Assert.All(order, index => Assert.True(index > 7));
        Assert.Equal(order.Order(), order);
        Assert.StartsWith("Made by DbPilot ", lines.Last(l => l.Length > 0));
    }

    [Fact]
    public void Each_query_is_shown_in_full_with_its_numbers_and_the_next_step()
    {
        var markdown = MarkdownReport.Render(Report(Query(9, CityQuery)));

        Assert.Contains("Rank 1. 40 runs, 2.55 s in total, 64 ms on average, 1 plan. Last run 2026-12-23 09:12 UTC.", markdown);
        Assert.Contains("```sql\n" + CityQuery + "\n```", markdown.ReplaceLineEndings("\n"));
        Assert.Contains("Explain it with `dbpilot explain 9`.", markdown);
    }

    [Fact]
    public void Pipes_and_backticks_cannot_break_the_table()
    {
        var row = Lines(MarkdownReport.Render(Report(Query(1, "SELECT a || b, `x` FROM t")))).Single(l => l.StartsWith("| 1 |"));

        Assert.EndsWith("| `SELECT a \\|\\| b, 'x' FROM t` |", row);
    }

    [Fact]
    public void Text_containing_a_code_fence_gets_a_different_fence()
    {
        var markdown = MarkdownReport.Render(Report(Query(1, "SELECT '```' AS fence")));

        Assert.Contains("~~~~sql", markdown);
    }

    [Fact]
    public void No_queries_still_gives_a_complete_report()
    {
        var markdown = MarkdownReport.Render(Report());

        Assert.Contains("Query Store has no queries from this period.", markdown);
        Assert.Contains("Made by DbPilot", markdown);
        Assert.DoesNotContain("| # |", markdown);
    }
}
