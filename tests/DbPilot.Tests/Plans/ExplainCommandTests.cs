using System.CommandLine;
using System.Text.Json;
using DbPilot.Queries;
using DbPilot.Tests.Queries;
using Microsoft.Data.SqlClient;

namespace DbPilot.Tests.Plans;

// dbpilot explain against the real sample shop, as the read-only login.
[Collection(SampleShopCollection.Name)]
public class ExplainCommandTests(SampleShopFixture shop)
{
    private async Task<(int ExitCode, string Output)> Explain(params string[] args)
    {
        var output = new StringWriter();
        string[] all = ["explain", .. args, "--connection", shop.ReaderConnectionString];
        var exitCode = await Cli.Build(_ => null).Parse(all).InvokeAsync(new InvocationConfiguration { Output = output, Error = output });
        return (exitCode, output.ToString());
    }

    private async Task<long> QueryIdOf(string fragment)
    {
        await using var sql = new SqlConnection(shop.ReaderConnectionString);
        await sql.OpenAsync();
        return (await QueryStoreReader.ReadAsync(sql, 24, CancellationToken.None)).Single(q => q.Text.Contains(fragment)).QueryId;
    }

    // Each seeded slow query, and the step SQL Server's plan spends most of its cost on.
    [Theory]
    [InlineData("WHERE CustomerId = @CustomerId", "Clustered Index Scan", "dbo.Orders")]
    [InlineData("WHERE YEAR(OrderDate) = @Year", "Clustered Index Scan", "dbo.Orders")]
    [InlineData("WHERE Status = 'Pending'", "Key Lookup", "dbo.Orders")]
    [InlineData("WHERE Email = @Email", "Index Scan", "dbo.Customers (IX_Customers_Email)")]
    [InlineData("WHERE ShippingCity LIKE", "Clustered Index Scan", "dbo.Orders")]
    public async Task Each_slow_querys_plan_is_loaded_and_its_costliest_step_found(string fragment, string op, string on)
    {
        var id = await QueryIdOf(fragment);

        var (exitCode, output) = await Explain(id.ToString(), "--format", "json");

        Assert.Equal(0, exitCode);
        using var json = JsonDocument.Parse(output);
        var costliest = json.RootElement.GetProperty("costliestSteps")[0];
        Assert.Equal(op, costliest.GetProperty("operator").GetString());
        Assert.StartsWith(on, costliest.GetProperty("object").GetString());
        Assert.True(costliest.GetProperty("shareOfCost").GetDouble() > 0.5, "The costliest step should be most of the cost.");
    }

    // The brief's test: the right cause is named first for each of the five slow queries.
    [Theory]
    [InlineData("WHERE CustomerId = @CustomerId", "MissingIndex", "Missing index on dbo.Orders (CustomerId)")]
    [InlineData("WHERE YEAR(OrderDate) = @Year", "LargeScan", "a function on OrderDate stops an index seek")]
    [InlineData("WHERE Status = 'Pending'", "KeyLookup", "Key lookup into dbo.Orders")]
    [InlineData("WHERE Email = @Email", "ImplicitConversion", "Implicit conversion of dbo.Customers.Email to nvarchar(200)")]
    [InlineData("WHERE ShippingCity LIKE", "LargeScan", "a leading wildcard on ShippingCity stops an index seek")]
    public async Task Each_slow_query_has_the_right_cause_first(string fragment, string cause, string title)
    {
        var (exitCode, output) = await Explain((await QueryIdOf(fragment)).ToString(), "--format", "json");

        Assert.Equal(0, exitCode);
        using var json = JsonDocument.Parse(output);
        var causes = json.RootElement.GetProperty("causes");
        Assert.Equal(1, causes.GetArrayLength());
        Assert.Equal(cause, causes[0].GetProperty("cause").GetString());
        Assert.Contains(title, causes[0].GetProperty("title").GetString());
        Assert.False(string.IsNullOrWhiteSpace(causes[0].GetProperty("explanation").GetString()));
    }

    [Fact]
    public async Task The_table_lists_the_costliest_steps()
    {
        var (exitCode, output) = await Explain((await QueryIdOf("WHERE Status = 'Pending'")).ToString(), "--steps", "2");

        Assert.Equal(0, exitCode);
        Assert.Contains("Costliest steps:", output);
        Assert.Contains("| Key Lookup ", output);
        Assert.Contains("| Index Seek ", output);
        Assert.Contains("Cause:", output);
        Assert.Contains("Key lookup into dbo.Orders, about 411 times (step 4)", output);
    }

    [Fact]
    public async Task An_unknown_query_id_says_where_to_find_the_ids()
    {
        var (exitCode, output) = await Explain("999999");

        Assert.Equal(1, exitCode);
        Assert.Contains("Query Store has no query 999999 in ShopSample. Run dbpilot queries", output);
    }
}
