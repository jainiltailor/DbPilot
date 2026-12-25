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

        Assert.Equal(0, exitCode);
        using var json = JsonDocument.Parse(output);
        var rules = json.RootElement.GetProperty("findings").EnumerateArray()
            .Select(f => $"{f.GetProperty("rule").GetString()} {f.GetProperty("risk").GetString()} {f.GetProperty("line").GetInt32()}");

        Assert.Equal(
            [
                "not-null-without-default High 17", "drop-column High 18", "drop-table High 19", "rename High 20",
                "blocking-index-build Medium 21", "unfiltered-change Medium 22", "unfiltered-change High 23", "unfiltered-change High 24",
            ],
            rules);
        Assert.Equal(6, json.RootElement.GetProperty("summary").GetProperty("high").GetInt32());
        Assert.Equal("risky.sql", json.RootElement.GetProperty("findings")[0].GetProperty("file").GetString());
    }

    [Fact]
    public void The_markdown_report_has_a_row_for_each_finding()
    {
        var (_, output, _) = Run(Sample, "--format", "markdown");

        Assert.Contains("8 risky changes in 1 file: 6 high, 2 medium, 0 low.", output);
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

    [Fact]
    public void A_path_that_does_not_exist_is_refused()
    {
        var (exitCode, _, error) = Run(Path.Combine(Sample, "missing"));

        Assert.Equal(1, exitCode);
        Assert.Contains("is not a file or a folder", error);
    }
}
