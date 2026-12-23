using System.CommandLine;
using System.Text.Json;
using DbPilot.Queries;
using DbPilot.Tests.Queries;
using Microsoft.Data.SqlClient;

namespace DbPilot.Tests.Prove;

public class ProveOptionsTests
{
    [Theory]
    [InlineData]
    [InlineData("--script", "a.sql", "--backup", "b.bak")]
    public void Exactly_one_way_to_build_the_copy_is_needed(params string[] options)
    {
        var output = new StringWriter();
        string[] args = ["prove", "7", .. options];

        var exitCode = Cli.Build(_ => null).Parse(args).Invoke(new InvocationConfiguration { Output = output, Error = output });

        Assert.NotEqual(0, exitCode);
        Assert.Contains("Give either --script or --backup", output.ToString());
    }
}

// dbpilot prove against the real sample shop: the copy is built from the same script, in its own container.
[Collection(SampleShopCollection.Name)]
public class ProveCommandTests(SampleShopFixture shop)
{
    private static string Script => Path.Combine(SampleShopFixture.RepositoryRoot(), "sample", "create-shop.sql");

    private async Task<(int ExitCode, string Output)> Prove(params string[] args)
    {
        var output = new StringWriter();
        string[] all = ["prove", .. args, "--connection", shop.ReaderConnectionString];
        var exitCode = await Cli.Build(_ => null).Parse(all).InvokeAsync(new InvocationConfiguration { Output = output, Error = TextWriter.Null });
        return (exitCode, output.ToString());
    }

    private async Task<long> QueryIdOf(string fragment)
    {
        await using var sql = new SqlConnection(shop.ReaderConnectionString);
        await sql.OpenAsync();
        return (await QueryStoreReader.ReadAsync(sql, 24, CancellationToken.None)).Single(q => q.Text.Contains(fragment)).QueryId;
    }

    // Run from master, so these checks stay out of ShopSample's Query Store.
    private async Task<int> IndexCount()
    {
        await using var sql = new SqlConnection(new SqlConnectionStringBuilder(shop.AdminConnectionString) { InitialCatalog = "master" }.ConnectionString);
        await sql.OpenAsync();
        await using var command = new SqlCommand("SELECT COUNT(*) FROM ShopSample.sys.indexes WHERE object_id = OBJECT_ID('ShopSample.dbo.Orders');", sql);
        return (int)(await command.ExecuteScalarAsync())!;
    }

    [Fact]
    public async Task The_key_lookup_fix_is_measured_on_a_copy_and_the_real_database_is_left_alone()
    {
        var id = await QueryIdOf("WHERE Status = 'Pending'");
        var indexesBefore = await IndexCount();

        var (exitCode, output) = await Prove(id.ToString(), "--script", Script, "--runs", "3", "--format", "json");

        Assert.True(exitCode == 0, output);
        using var json = JsonDocument.Parse(output);
        var root = json.RootElement;
        Assert.Equal("KeyLookup", root.GetProperty("cause").GetString());
        Assert.True(root.GetProperty("after").GetProperty("logicalReads").GetInt64() < root.GetProperty("before").GetProperty("logicalReads").GetInt64(),
            "The fix should read fewer pages.");
        Assert.True(root.GetProperty("causeGone").GetBoolean());
        Assert.True(root.GetProperty("copy").GetProperty("removed").GetBoolean());
        Assert.Equal(indexesBefore, await IndexCount());
    }

    [Fact]
    public async Task A_fix_that_rewrites_the_query_is_refused_without_starting_a_copy()
    {
        var (exitCode, output) = await Prove((await QueryIdOf("WHERE YEAR(OrderDate) = @Year")).ToString(), "--script", Script);

        Assert.Equal(1, exitCode);
        Assert.Contains("a function on OrderDate stops an index seek", output);
        Assert.Contains("rewrites the query itself", output);
    }
}
