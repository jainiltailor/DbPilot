using DbPilot.Queries;

namespace DbPilot.Tests.Queries;

// JK's part: the default ranking, and why it puts the right query first.
public class RankingTests
{
    private static QueryStats Query(long id, long runs, double totalMs, double cpuMs = 0, double reads = 0) => new()
    {
        QueryId = id,
        Executions = runs,
        TotalDurationMs = totalMs,
        TotalCpuMs = cpuMs,
        TotalReads = reads,
        Plans = 1,
        LastRun = DateTimeOffset.UnixEpoch,
        Text = $"query {id}",
    };

    // A screen that takes 50 ms, used 1,000 times a day, and a report that takes 2 s, run once.
    private static readonly QueryStats BusyScreen = Query(1, runs: 1000, totalMs: 50_000, cpuMs: 1_000, reads: 10_000);
    private static readonly QueryStats MonthlyReport = Query(2, runs: 1, totalMs: 2_000, cpuMs: 1_900, reads: 900_000);

    [Fact]
    public void The_default_ranking_is_total_duration()
    {
        Assert.Equal(RankBy.Duration, Ranking.Default);
    }

    [Fact]
    public void By_default_a_busy_slow_screen_comes_before_a_report_that_is_slower_once()
    {
        var ranked = Ranking.Top([MonthlyReport, BusyScreen], Ranking.Default, 10);

        // The screen kept people waiting 50 s in total; the report, 2 s. Fixing the screen saves more.
        Assert.Equal([1L, 2L], ranked.Select(q => q.QueryId));
        Assert.True(MonthlyReport.AverageDurationMs > BusyScreen.AverageDurationMs);
    }

    [Fact]
    public void Cpu_and_reads_rank_by_their_own_totals()
    {
        // The report uses more CPU and reads more pages in total, so those views put it first.
        Assert.Equal(2L, Ranking.Top([BusyScreen, MonthlyReport], RankBy.Cpu, 1).Single().QueryId);
        Assert.Equal(2L, Ranking.Top([BusyScreen, MonthlyReport], RankBy.Reads, 1).Single().QueryId);
    }

    [Fact]
    public void Ties_are_broken_by_query_id_so_the_order_never_changes()
    {
        var ranked = Ranking.Top([Query(7, 1, 100), Query(3, 1, 100), Query(5, 1, 100)], RankBy.Duration, 10);

        Assert.Equal([3L, 5L, 7L], ranked.Select(q => q.QueryId));
    }

    [Fact]
    public void Only_the_requested_number_are_returned()
    {
        var ranked = Ranking.Top(Enumerable.Range(1, 30).Select(i => Query(i, 1, i)), RankBy.Duration, 5);

        Assert.Equal([30L, 29L, 28L, 27L, 26L], ranked.Select(q => q.QueryId));
    }
}
