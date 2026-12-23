using System.Reflection;
using DbPilot.Queries;

namespace DbPilot.Reports;

// Everything one dbpilot queries run found, whichever format it is shown in.
internal sealed record QueryReport
{
    public required string Database { get; init; }
    public required int Hours { get; init; }
    public required RankBy RankedBy { get; init; }
    public required DateTimeOffset GeneratedAt { get; init; }
    public required int QueriesFound { get; init; }
    public required IReadOnlyList<QueryStats> Queries { get; init; }

    public string Window => Hours == 1 ? "the last hour" : $"the last {Hours} hours";

    public static string DbPilotVersion { get; } =
        typeof(QueryReport).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";
}

internal enum ReportFormat { Table, Json, Markdown }
