using DbPilot.Queries;
using static DbPilot.Tests.Reports.ReportSamples;

namespace DbPilot.Tests.Reports;

public class TableReportTests
{
    [Fact]
    public void The_plain_table_has_every_column_and_one_line_per_query()
    {
        var lines = QueriesCommand.RenderPlainTable(Report(Query(9, CityQuery), Query(6, "SELECT 1", totalMs: 843)))
            .ReplaceLineEndings("\n").Split('\n');

        var heading = lines.Single(l => l.Contains("| Query id |"));
        foreach (var column in new[] { "Query id", "Total time", "Runs", "Avg time", "CPU", "Avg reads", "Query" })
        {
            Assert.Contains(column, heading);
        }

        Assert.Equal(2, lines.Count(l => l.StartsWith("| 1 |") || l.StartsWith("| 2 |")));
        Assert.All(lines, l => Assert.True(l.Length <= 160, $"Line is {l.Length} wide: {l}"));
        // Plain characters only and no colour codes, so it reads the same in any file or pipe.
        // CI services such as GitHub Actions would otherwise switch the codes back on.
        Assert.All(lines, l => Assert.All(l, ch => Assert.True(ch is >= ' ' and < (char)127)));
    }

    [Fact]
    public void Long_query_text_is_cut_to_one_line()
    {
        var table = QueriesCommand.RenderPlainTable(Report(Query(1, "SELECT " + string.Join(", ", Enumerable.Range(1, 200).Select(i => $"Column{i}")))));

        Assert.Contains("...", table);
        Assert.Single(table.ReplaceLineEndings("\n").Split('\n'), l => l.StartsWith("| 1 |"));
    }
}
