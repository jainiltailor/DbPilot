using DbPilot.Queries;
using DbPilot.Reports;

namespace DbPilot.Tests.Reports;

internal static class ReportSamples
{
    public static QueryStats Query(long id, string text, double totalMs = 2551.443, long runs = 40) => new()
    {
        QueryId = id,
        Executions = runs,
        TotalDurationMs = totalMs,
        TotalCpuMs = 35515.932,
        TotalReads = 273240,
        Plans = 1,
        LastRun = new DateTimeOffset(2026, 12, 23, 9, 12, 20, TimeSpan.Zero),
        Text = text,
    };

    public static QueryReport Report(params QueryStats[] queries) => new()
    {
        Database = "ShopSample",
        Hours = 24,
        RankedBy = RankBy.Duration,
        GeneratedAt = new DateTimeOffset(2026, 12, 23, 9, 41, 0, TimeSpan.Zero),
        QueriesFound = 87,
        Queries = queries,
    };

    public const string CityQuery = "(@CityPart nvarchar(50))SELECT COUNT(*) AS Orders\nFROM dbo.Orders\nWHERE ShippingCity LIKE N'%' + @CityPart + N'%'";
}
