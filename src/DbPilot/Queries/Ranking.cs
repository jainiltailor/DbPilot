namespace DbPilot.Queries;

internal enum RankBy { Duration, Cpu, Reads }

// JK's part: how dbpilot queries orders the queries when nobody chooses.
internal static class Ranking
{
    // Total duration: the time a query kept people waiting, all its runs added together. It finds the
    // queries whose fix saves the most time overall. Average duration would put a report run once a
    // month above a screen that is slow a thousand times a day; total CPU and total reads miss queries
    // that are slow because they wait, for example on locks. Use --by cpu or --by reads to see those views.
    public const RankBy Default = RankBy.Duration;

    public static IReadOnlyList<QueryStats> Top(IEnumerable<QueryStats> queries, RankBy by, int count)
    {
        Func<QueryStats, double> key = by switch
        {
            RankBy.Cpu => q => q.TotalCpuMs,
            RankBy.Reads => q => q.TotalReads,
            _ => q => q.TotalDurationMs,
        };

        // Ties go to the lower query id, so the same data always gives the same order.
        return queries.OrderByDescending(key).ThenBy(q => q.QueryId).Take(count).ToList();
    }

    public static string Describe(RankBy by) => by switch
    {
        RankBy.Cpu => "total CPU time",
        RankBy.Reads => "total reads",
        _ => "total duration",
    };
}
