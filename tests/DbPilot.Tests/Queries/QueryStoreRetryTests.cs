using DbPilot.Queries;

namespace DbPilot.Tests.Queries;

public class QueryStoreRetryTests
{
    private static Task<int> Run(Func<Task<int>> read) =>
        QueryStoreRetry.RunAsync(read, e => e is TimeoutException, attempts: 3, TimeSpan.Zero, CancellationToken.None);

    [Fact]
    public async Task A_read_that_fails_once_is_tried_again()
    {
        var calls = 0;

        var result = await Run(() => ++calls == 1 ? throw new TimeoutException() : Task.FromResult(42));

        Assert.Equal(42, result);
        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task It_gives_up_after_three_tries_and_reports_the_error()
    {
        var calls = 0;

        await Assert.ThrowsAsync<TimeoutException>(() => Run(() => { calls++; throw new TimeoutException(); }));

        Assert.Equal(3, calls);
    }

    [Fact]
    public async Task Other_errors_are_reported_straight_away()
    {
        var calls = 0;

        await Assert.ThrowsAsync<InvalidOperationException>(() => Run(() => { calls++; throw new InvalidOperationException(); }));

        Assert.Equal(1, calls);
    }
}
