using System.CommandLine;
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

    // The table's rows, in order: the lines after the heading, up to the blank line that ends the table.
    private static List<string> Rows(string output) =>
        output.Split('\n').Select(line => line.TrimEnd('\r'))
            .SkipWhile(line => !line.StartsWith('#')).Skip(1)
            .TakeWhile(line => line.Length > 0).ToList();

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
        var (exitCode, output) = await Queries("--by", by, "--top", "5");
        Assert.Equal(0, exitCode);
        Assert.Equal(top.Select(q => q.QueryId.ToString()), Rows(output).Select(row => row.Split(' ', StringSplitOptions.RemoveEmptyEntries)[1]));
    }

    [Fact]
    public async Task The_default_is_total_duration_and_lists_ten()
    {
        var (exitCode, output) = await Queries();

        Assert.Equal(0, exitCode);
        Assert.Contains("over the last 24 hours, by total duration:", output);
        Assert.Equal(10, Rows(output).Count);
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
