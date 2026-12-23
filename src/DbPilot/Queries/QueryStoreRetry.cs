using Microsoft.Data.SqlClient;

namespace DbPilot.Queries;

// SQL Server sometimes fails a read of Query Store's runtime statistics with "Divide by zero error encountered"
// (error 8134), even though DbPilot's own queries never divide by a value that can be zero. It seems to come from
// the statistics Query Store is still collecting in memory, and the same query works a moment later.
// So reads of Query Store are tried again a couple of times before the error is reported.
internal static class QueryStoreRetry
{
    public const int DivideByZero = 8134;

    public static Task<T> RunAsync<T>(Func<Task<T>> read, CancellationToken cancellationToken) =>
        RunAsync(read, e => e is SqlException { Number: DivideByZero }, attempts: 3, TimeSpan.FromMilliseconds(250), cancellationToken);

    internal static async Task<T> RunAsync<T>(
        Func<Task<T>> read, Func<Exception, bool> tryAgain, int attempts, TimeSpan wait, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await read();
            }
            catch (Exception e) when (attempt < attempts && tryAgain(e))
            {
                await Task.Delay(wait, cancellationToken);
            }
        }
    }
}
