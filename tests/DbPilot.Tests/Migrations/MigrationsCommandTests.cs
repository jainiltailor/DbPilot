using System.CommandLine;
using System.Text.Json;
using DbPilot.Tests.Queries;

namespace DbPilot.Tests.Migrations;

public class MigrationsCommandTests
{
    private static string Sample => Path.Combine(SampleShopFixture.RepositoryRoot(), "sample", "migrations");

    private static (int ExitCode, string Output, string Error) Run(params string[] args)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var exitCode = Cli.Build(_ => null).Parse(["migrations", .. args]).Invoke(new InvocationConfiguration { Output = output, Error = error });
        return (exitCode, output.ToString(), error.ToString());
    }

    [Fact]
    public void The_sample_migration_has_every_risky_change_and_none_of_its_safe_ones()
    {
        var (exitCode, output, _) = Run(Sample, "--format", "json");

        Assert.Equal(1, exitCode);
        using var json = JsonDocument.Parse(output);
        var rules = json.RootElement.GetProperty("findings").EnumerateArray()
            .Select(f => $"{f.GetProperty("rule").GetString()} {f.GetProperty("risk").GetString()} {f.GetProperty("line").GetInt32()}" +
                         (f.GetProperty("allowed").GetBoolean() ? " allowed" : ""));

        Assert.Equal(
            [
                "not-null-without-default High 17", "drop-column High 18", "drop-table High 19", "rename High 20",
                "blocking-index-build Medium 21", "unfiltered-change Medium 22", "unfiltered-change High 23", "unfiltered-change High 24",
                "drop-table High 29 allowed",
            ],
            rules);
        Assert.Equal(6, json.RootElement.GetProperty("summary").GetProperty("high").GetInt32());
        Assert.Equal(6, json.RootElement.GetProperty("summary").GetProperty("blocking").GetInt32());
        Assert.False(json.RootElement.GetProperty("passed").GetBoolean());
        Assert.Equal("risky.sql", json.RootElement.GetProperty("findings")[0].GetProperty("file").GetString());
    }

    [Fact]
    public void The_markdown_report_has_a_row_for_each_finding()
    {
        var (_, output, _) = Run(Sample, "--format", "markdown");

        Assert.Contains("8 risky changes in 1 file: 6 high, 2 medium, 0 low. 1 more was allowed by a dbpilot-allow marker.", output);
        Assert.Contains("**Result: fails. 6 changes block the merge (--fail-on high: high risk blocks).**", output);
        Assert.Contains("| High, allowed | No |", output);
        Assert.Equal(8, output.Split('\n').Count(l => l.StartsWith("| **")));
        Assert.Contains("nothing was run", output);
    }

    [Fact]
    public void A_file_that_is_not_valid_t_sql_ends_with_exit_code_2()
    {
        var file = Path.Combine(Path.GetTempPath(), $"dbpilot-bad-{Guid.NewGuid():N}.sql");
        File.WriteAllText(file, "SELEC * FORM x");
        try
        {
            var (exitCode, output, _) = Run(file);

            Assert.Equal(2, exitCode);
            Assert.Contains("could not be read as T-SQL", output);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Theory]
    [InlineData("none", 0)]
    [InlineData("high", 1)]
    public void Fail_on_none_passes_the_sample_and_high_blocks_it(string failOn, int expected)
    {
        Assert.Equal(expected, Run(Sample, "--fail-on", failOn).ExitCode);
    }

    [Fact]
    public void Medium_risk_passes_by_default_and_blocks_with_fail_on_medium()
    {
        var file = Path.Combine(Path.GetTempPath(), $"dbpilot-medium-{Guid.NewGuid():N}.sql");
        File.WriteAllText(file, "CREATE INDEX IX_Orders_Total ON dbo.Orders (Total);");
        try
        {
            var (passed, output, _) = Run(file);
            Assert.Equal(0, passed);
            Assert.Contains("Result: passes (--fail-on high: high risk blocks).", output);
            Assert.Equal(1, Run(file, "--fail-on", "medium").ExitCode);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void The_github_format_annotates_each_line_by_whether_it_blocks()
    {
        var (exitCode, output, _) = Run(Sample, "--format", "github");
        var lines = output.Split('\n').Select(l => l.TrimEnd('\r')).ToList();

        Assert.Equal(1, exitCode);
        Assert.Equal(6, lines.Count(l => l.StartsWith("::error ")));
        Assert.Equal(2, lines.Count(l => l.StartsWith("::warning ")));
        var notice = Assert.Single(lines, l => l.StartsWith("::notice "));
        Assert.Contains("risky.sql,line=29,title=DbPilot%3A drop-table (high risk)::", notice);
        Assert.Contains("Allowed: OldCoupons has been empty and unused since March.", notice);
    }

    [Fact]
    public void Annotation_text_is_escaped_the_way_github_reads_it()
    {
        Assert.Equal("50%25 done%0Anext", DbPilot.Migrations.MigrationReportFormats.Data("50% done\nnext"));
        Assert.Equal("DbPilot%3A a%2C b", DbPilot.Migrations.MigrationReportFormats.Property("DbPilot: a, b"));
    }

    [Fact]
    public void A_mistake_on_the_command_line_exits_with_2_not_the_blocked_code()
    {
        var parseResult = Cli.Build(_ => null).Parse(["migrations", Sample, "--fail-on", "bogus"]);

        Assert.Equal(2, Cli.ExitCode(parseResult, parseResult.Invoke(new InvocationConfiguration { Output = TextWriter.Null, Error = TextWriter.Null })));
    }

    [Fact]
    public void A_path_that_does_not_exist_is_refused()
    {
        var (exitCode, _, error) = Run(Path.Combine(Sample, "missing"));

        Assert.Equal(2, exitCode);
        Assert.Contains("is not a file or a folder", error);
    }
}
