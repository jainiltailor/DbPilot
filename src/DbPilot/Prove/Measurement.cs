using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

namespace DbPilot.Prove;

// The measured cost of running a query: time and logical reads (8 KB pages read from memory or disk).
internal sealed record Measured(int Runs, double MedianMs, double FastestMs, double SlowestMs, long LogicalReads);

internal static partial class Measurement
{
    // Runs the batch once to warm the cache and compile the plan, then the given number of times, timing each run
    // and counting its logical reads from SET STATISTICS IO. Times are medians, so one slow run does not skew them.
    public static async Task<Measured> MeasureAsync(SqlConnection connection, string batch, int runs, CancellationToken cancellationToken)
    {
        long reads = 0;
        void OnMessage(object? _, SqlInfoMessageEventArgs e) => reads += LogicalReads(e.Message);

        await Execute(connection, "SET STATISTICS IO ON;", cancellationToken);
        connection.InfoMessage += OnMessage;
        try
        {
            await RunAsync(connection, batch, cancellationToken);

            var times = new List<double>();
            var readsPerRun = new List<long>();
            for (var i = 0; i < runs; i++)
            {
                reads = 0;
                var clock = Stopwatch.StartNew();
                await RunAsync(connection, batch, cancellationToken);
                times.Add(clock.Elapsed.TotalMilliseconds);
                readsPerRun.Add(reads);
            }

            times.Sort();
            readsPerRun.Sort();
            return new Measured(runs, Median(times), times[0], times[^1], readsPerRun[readsPerRun.Count / 2]);
        }
        finally
        {
            connection.InfoMessage -= OnMessage;
            await Execute(connection, "SET STATISTICS IO OFF;", cancellationToken);
        }
    }

    // Reads every row, as an application would, so the time includes sending the results.
    private static async Task RunAsync(SqlConnection connection, string batch, CancellationToken cancellationToken)
    {
        await using var command = new SqlCommand(batch, connection) { CommandTimeout = 300 };
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        do
        {
            while (await reader.ReadAsync(cancellationToken))
            {
            }
        }
        while (await reader.NextResultAsync(cancellationToken));
    }

    private static async Task Execute(SqlConnection connection, string sql, CancellationToken cancellationToken)
    {
        await using var command = new SqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    // "Table 'Orders'. Scan count 1, logical reads 4512, physical reads 0, ..., lob logical reads 0, ..."
    // One message can name several tables; LOB reads are left out, as SSMS shows them separately.
    internal static long LogicalReads(string message) =>
        LogicalReadsPattern().Matches(message).Sum(m => long.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture));

    internal static double Median(IReadOnlyList<double> sorted) =>
        sorted.Count % 2 == 1 ? sorted[sorted.Count / 2] : (sorted[sorted.Count / 2 - 1] + sorted[sorted.Count / 2]) / 2;

    [GeneratedRegex(@"(?<!lob )(?<!page server )logical reads (\d+)")]
    private static partial Regex LogicalReadsPattern();
}
