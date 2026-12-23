namespace DbPilot.Causes;

internal enum Severity
{
    High,
    Medium,
    Low,
}

// JK's part: the severity levels.
// Severity says how much of this query's work the cause accounts for, so how much fixing it can save.
// It is not about which query matters most: dbpilot queries already ranks queries by the time they take.
// A cause that is most of a query's cost is worth fixing first, even if the query is cheap today,
// because the share stays the same as the table grows.
internal static class SeverityLevels
{
    // At least three quarters of the plan's estimated cost: fixing it removes most of the query's work.
    public const double High = 0.75;

    // At least two fifths: a large part of the work, worth fixing, but other steps matter too.
    public const double Medium = 0.40;

    // For a missing index, the share is SQL Server's own estimate of the gain; for the other causes, the step's
    // share of the plan's cost. Causes below a quarter of the cost are not reported at all (CauseRules.MinimumShare),
    // so Low covers a quarter up to two fifths.
    public static Severity Of(Finding finding) => finding.Share switch
    {
        >= High => Severity.High,
        >= Medium => Severity.Medium,
        _ => Severity.Low,
    };
}
