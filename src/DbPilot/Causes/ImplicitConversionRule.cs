using System.Text.RegularExpressions;
using System.Xml.Linq;
using DbPilot.Plans;

namespace DbPilot.Causes;

// JK's part: the implicit conversion rule.
// When a column is compared with a value of a different type, SQL Server converts the column, row by row,
// to match. An index on the column is sorted by its own type, so SQL Server cannot seek it and reads every row.
// SQL Server says so itself: the plan carries a PlanAffectingConvert warning with ConvertIssue="Seek Plan".
// "Cardinality Estimate" warnings are left out: they only make a row estimate less sure, and are common and usually harmless.
internal static partial class ImplicitConversionRule
{
    public static IEnumerable<Finding> Find(ExecutionPlan plan)
    {
        if (plan.Statement is null)
        {
            yield break;
        }

        var warnings = plan.Statement.Descendants(PlanXml.Ns + "PlanAffectingConvert")
            .Where(w => (string?)w.Attribute("ConvertIssue") == "Seek Plan");

        foreach (var expression in warnings.Select(w => (string?)w.Attribute("Expression")).Distinct())
        {
            var match = expression is null ? Match.Empty : ConvertedColumn().Match(expression);
            if (!match.Success)
            {
                continue;
            }

            var toType = match.Groups["type"].Value;
            var table = $"{match.Groups["schema"].Value}.{match.Groups["table"].Value}";
            var column = match.Groups["column"].Value;
            var step = StepConverting(plan, table, column);

            yield return new Finding
            {
                Cause = Cause.ImplicitConversion,
                Title = $"Implicit conversion of {table}.{column} to {toType}",
                Explanation =
                    $"{column} is compared with a value of type {toType}, so SQL Server converts {column} to {toType} on every row before comparing. " +
                    $"An index on {column} is sorted by {column}'s own type, so it cannot be used to seek, and every row is read instead." +
                    (step?.EstimatedRowsRead is { } read ? $" Here that is {PlanReport.Rows(read)} rows." : "") +
                    $" Make the value the same type as the column, such as by changing the parameter's type.",
                StepNodeId = step?.NodeId,
                Table = table,
                Columns = [column],
                Rewrite = toType,
                Parameter = expression is null ? null : ComparedParameter().Match(expression) is { Success: true } p ? p.Groups[1].Value : null,
                Share = step is null ? 0 : plan.ShareOfCost(step),
            };
        }
    }

    // The step whose own filter converts this column, if there is one.
    private static PlanStep? StepConverting(ExecutionPlan plan, string table, string column) =>
        plan.Steps.FirstOrDefault(s => s.Element is { } relOp && PlanXml.Predicate(relOp) is { } predicate &&
            predicate.Descendants(PlanXml.Ns + "Convert")
                .Where(c => (string?)c.Attribute("Implicit") == "1")
                .SelectMany(c => c.Descendants(PlanXml.Ns + "ColumnReference"))
                .Any(c => PlanXml.IsTableColumn(c) && PlanXml.TableName(c) == table && PlanXml.Clean((string?)c.Attribute("Column")) == column));

    // The parameter the column is compared with, such as =[@Email].
    [GeneratedRegex(@"\[(@[^\]]+)\]")]
    private static partial Regex ComparedParameter();

    // CONVERT_IMPLICIT(nvarchar(200),[ShopSample].[dbo].[Customers].[Email],0): the type, then the column's four-part name.
    [GeneratedRegex(@"CONVERT_IMPLICIT\((?<type>[a-z0-9_]+(\([^)]*\))?),\[[^\]]*\]\.\[(?<schema>[^\]]*)\]\.\[(?<table>[^\]]*)\]\.\[(?<column>[^\]]*)\]", RegexOptions.IgnoreCase)]
    private static partial Regex ConvertedColumn();
}
