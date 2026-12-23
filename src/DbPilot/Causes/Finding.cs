namespace DbPilot.Causes;

// The causes DbPilot can name from a plan.
internal enum Cause
{
    ImplicitConversion,
    LargeScan,
    KeyLookup,
    MissingIndex,
}

// Why a large scan cannot use an index, when the plan shows it.
internal enum ScanReason
{
    None,
    FunctionOnColumn,
    LeadingWildcard,
    ConversionOnColumn,
}

// One cause found in a plan, with the step it is about and a plain explanation.
internal sealed record Finding
{
    public required Cause Cause { get; init; }
    public required string Title { get; init; }
    public required string Explanation { get; init; }
    public int? StepNodeId { get; init; }
    public string? Table { get; init; }
    public IReadOnlyList<string> Columns { get; init; } = [];
    public ScanReason ScanReason { get; init; }

    // A share of the plan's estimated cost, from 0 to 1, for ordering findings of the same kind.
    public double Share { get; init; }

    // Lower comes first. A cause that stops an index from being used explains more than one that only adds work.
    public int Priority => Cause switch
    {
        Cause.ImplicitConversion => 0,
        Cause.LargeScan when ScanReason != ScanReason.None => 1,
        Cause.KeyLookup => 2,
        Cause.MissingIndex => 3,
        _ => 4,
    };
}
