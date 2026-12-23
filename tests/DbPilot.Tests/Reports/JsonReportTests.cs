using System.Text.Json;
using DbPilot.Reports;
using static DbPilot.Tests.Reports.ReportSamples;

namespace DbPilot.Tests.Reports;

public class JsonReportTests
{
    [Fact]
    public void The_property_names_and_values_are_the_promised_ones()
    {
        using var json = JsonDocument.Parse(JsonReport.Render(Report(Query(9, CityQuery))));
        var root = json.RootElement;

        Assert.Equal(["dbpilotVersion", "generatedAt", "database", "hours", "rankedBy", "queriesFound", "queries"],
            root.EnumerateObject().Select(p => p.Name));
        Assert.Equal("ShopSample", root.GetProperty("database").GetString());
        Assert.Equal("duration", root.GetProperty("rankedBy").GetString());
        Assert.Equal(87, root.GetProperty("queriesFound").GetInt32());

        var query = root.GetProperty("queries")[0];
        Assert.Equal(["rank", "queryId", "executions", "totalDurationMs", "averageDurationMs", "totalCpuMs", "totalReads", "averageReads", "plans", "lastRun", "text"],
            query.EnumerateObject().Select(p => p.Name));
        Assert.Equal(1, query.GetProperty("rank").GetInt32());
        Assert.Equal(2551.443, query.GetProperty("totalDurationMs").GetDouble());
        Assert.Equal(63.786, query.GetProperty("averageDurationMs").GetDouble());
        // The full text, not the shortened one the table shows.
        Assert.Equal(CityQuery, query.GetProperty("text").GetString());
    }

    [Fact]
    public void Quotes_and_plus_signs_stay_readable()
    {
        var text = JsonReport.Render(Report(Query(9, CityQuery)));

        Assert.Contains("LIKE N'%' + @CityPart", text);
    }

    [Fact]
    public void No_queries_gives_an_empty_list()
    {
        using var json = JsonDocument.Parse(JsonReport.Render(Report()));

        Assert.Equal(0, json.RootElement.GetProperty("queries").GetArrayLength());
    }
}
