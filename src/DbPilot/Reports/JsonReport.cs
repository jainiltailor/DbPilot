using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DbPilot.Reports;

// JSON: for scripts and pipelines. Property names and units are part of DbPilot's promise to its users,
// so they only change with a new major version. Times are in milliseconds, reads in 8 KB pages.
internal static class JsonReport
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        // Keeps quotes and + readable in query text. The output is never placed inside a web page.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public static string Render(QueryReport report) => JsonSerializer.Serialize(new
    {
        dbpilotVersion = QueryReport.DbPilotVersion,
        generatedAt = report.GeneratedAt,
        database = report.Database,
        hours = report.Hours,
        rankedBy = report.RankedBy,
        queriesFound = report.QueriesFound,
        queries = report.Queries.Select((q, i) => new
        {
            rank = i + 1,
            queryId = q.QueryId,
            executions = q.Executions,
            totalDurationMs = Math.Round(q.TotalDurationMs, 3),
            averageDurationMs = Math.Round(q.AverageDurationMs, 3),
            totalCpuMs = Math.Round(q.TotalCpuMs, 3),
            totalReads = Math.Round(q.TotalReads),
            averageReads = Math.Round(q.AverageReads, 1),
            plans = q.Plans,
            lastRun = q.LastRun,
            text = q.Text,
        }),
    }, Options) + Environment.NewLine;
}
