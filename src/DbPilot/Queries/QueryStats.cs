namespace DbPilot.Queries;

// One query's totals from Query Store, across all its plans, over the chosen time window.
// Durations and CPU time are in milliseconds; reads are 8 KB pages read from memory or disk.
internal sealed record QueryStats
{
    public required long QueryId { get; init; }
    public required long Executions { get; init; }
    public required double TotalDurationMs { get; init; }
    public required double TotalCpuMs { get; init; }
    public required double TotalReads { get; init; }
    public required int Plans { get; init; }
    public required DateTimeOffset LastRun { get; init; }
    public required string Text { get; init; }

    public double AverageDurationMs => Executions == 0 ? 0 : TotalDurationMs / Executions;

    public double AverageReads => Executions == 0 ? 0 : TotalReads / Executions;
}
