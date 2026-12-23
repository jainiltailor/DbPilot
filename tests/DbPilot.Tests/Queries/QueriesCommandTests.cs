using System.CommandLine;
using System.Text.Json;
using System.Text.RegularExpressions;
using DbPilot.Queries;
using Microsoft.Data.SqlClient;

namespace DbPilot.Tests.Queries;

// dbpilot queries against the real sample shop, as the read-only login, after one run of the workload.
[Collection(SampleShopCollection.Name)]
public class QueriesCommandTests(SampleShopFixture shop)
{
    // A piece of each seeded slow query that no other query in the workload contains.
    private static readonly string[] SlowQueries =
    [
        "WHERE CustomerId = @CustomerId",   // 1. missing index
        "WHERE YEAR(OrderDate) = @Year",    // 2. function on a column
        "WHERE Status = 'Pending'",         // 3. key lookup
        "WHERE Email = @Email",             // 4. implicit conversion
        "WHERE ShippingCity LIKE",          // 5. leading wildcard
    ];

    private async Task<(int ExitCode, string Output)> Queries(params string[] options)
    {
        var output = new StringWriter();
        string[] args = ["queries", "--connection", shop.ReaderConnectionString, .. options];
        var exitCode = await Cli.Build(_ => null).Parse(args).InvokeAsync(new InvocationConfiguration { Output = output, Error = output });
        return (exitCode, output.ToString());
    }

    // The query ids the JSON report lists, in order.
    private static List<long> Ids(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.GetProperty("queries").EnumerateArray().Select(q => q.GetProperty("queryId").GetInt64()).ToList();
    }

    [Theory]
    [InlineData("duration")]
    [InlineData("cpu")]
    [InlineData("reads")]
    public async Task The_five_seeded_slow_queries_are_the_top_five(string by)
    {
        await using var sql = new SqlConnection(shop.ReaderConnectionString);
        await sql.OpenAsync();
        var top = Ranking.Top(await QueryStoreReader.ReadAsync(sql, 24, CancellationToken.None), Enum.Parse<RankBy>(by, ignoreCase: true), 5);

        Assert.All(SlowQueries, fragment => Assert.Single(top, q => q.Text.Contains(fragment)));

        // The command lists the same five, in the same order.
        var (exitCode, output) = await Queries("--by", by, "--top", "5", "--format", "json");
        Assert.Equal(0, exitCode);
        Assert.Equal(top.Select(q => q.QueryId), Ids(output));
    }

    [Fact]
    public async Task The_default_is_total_duration_and_lists_up_to_ten()
    {
        var (exitCode, output) = await Queries();

        Assert.Equal(0, exitCode);
        Assert.Contains("over the last 24 hours, by total duration:", output);
        // Up to 10 rows, each starting with its rank: "|  1 |" up to "| 10 |". The sample workload has 9 queries.
        var found = int.Parse(Regex.Match(output, @"(\d+) of (\d+) queries\.").Groups[2].Value);
        Assert.Equal(9, found);
        Assert.Equal(Math.Min(10, found), output.ReplaceLineEndings("\n").Split('\n').Count(l => Regex.IsMatch(l, @"^\|\s*\d+\s\|")));
    }

    [Theory]
    [InlineData("markdown", "# Slowest queries in ShopSample")]
    [InlineData("json", "\"database\": \"ShopSample\"")]
    [InlineData("table", "| Query id | Total time |")]
    public async Task Each_format_can_be_written_to_a_file(string format, string expected)
    {
        var file = Path.Combine(Path.GetTempPath(), $"dbpilot-test-{Guid.NewGuid():N}.{format}");
        try
        {
            var (exitCode, output) = await Queries("--format", format, "--output", file);

            Assert.Equal(0, exitCode);
            Assert.Equal($"Report written to {file}", output.Trim());
            Assert.Contains(expected, await File.ReadAllTextAsync(file));
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public async Task DbPilot_leaves_its_own_queries_out()
    {
        await Queries("--top", "100");
        var (_, output) = await Queries("--top", "100");

        Assert.DoesNotContain("query_store", output);
        Assert.DoesNotContain("HAS_PERMS_BY_NAME", output);
    }

    [Fact]
    public async Task Top_outside_1_to_100_is_refused()
    {
        var (exitCode, output) = await Queries("--top", "0");

        Assert.Equal(1, exitCode);
        Assert.Contains("--top must be from 1 to 100.", output);
    }
}
