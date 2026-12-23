using System.Globalization;
using System.Xml.Linq;
using DbPilot.Plans;

namespace DbPilot.Causes;

// Names the causes of a slow query from its plan. Each rule looks for one cause; the results are then
// tidied so the same problem is not reported twice, and the cause that explains the most comes first.
internal static class CauseRules
{
    // A scan is worth naming once it reads this many rows; below it, reading the whole table is cheap.
    public const double LargeTableRows = 10_000;

    // A scan or lookup is named only if it is at least this share of the plan's estimated cost.
    public const double MinimumShare = 0.25;

    // SQL Server's own estimate of how much a missing index would help, in percent, below which it is ignored.
    public const double MinimumIndexImpact = 25;

    public static IReadOnlyList<Finding> Find(ExecutionPlan plan)
    {
        var conversions = ImplicitConversionRule.Find(plan).ToList();
        var scans = LargeScans(plan).ToList();
        var lookups = KeyLookups(plan).ToList();
        var indexes = MissingIndexes(plan).ToList();

        // A scan whose only problem is a converted column is the implicit conversion, already reported.
        scans.RemoveAll(s => s.ScanReason == ScanReason.ConversionOnColumn &&
            conversions.Any(c => c.Table == s.Table && c.Columns.Intersect(s.Columns).Any()));

        // SQL Server suggests an index on a column it cannot seek anyway, such as one searched with a leading wildcard.
        // That index would not help, so the suggestion is dropped.
        indexes.RemoveAll(i => scans.Any(s => s.ScanReason != ScanReason.None && s.Table == i.Table && i.Columns.All(s.Columns.Contains)));

        // A plain scan of a table SQL Server has an index suggestion for is explained by that suggestion.
        scans.RemoveAll(s => s.ScanReason == ScanReason.None && indexes.Any(i => i.Table == s.Table));

        return [.. conversions.Concat(scans).Concat(lookups).Concat(indexes)
            .OrderBy(f => f.Priority).ThenByDescending(f => f.Share)];
    }

    // A scan that reads many rows and is a large part of the plan's cost, with the reason it cannot seek if the plan shows one.
    private static IEnumerable<Finding> LargeScans(ExecutionPlan plan)
    {
        foreach (var step in plan.Steps.Where(s => s.PhysicalOp is "Clustered Index Scan" or "Index Scan" or "Table Scan"))
        {
            var rowsRead = step.EstimatedRowsRead ?? step.TableRows ?? 0;
            var share = plan.ShareOfCost(step);
            if (rowsRead < LargeTableRows || share < MinimumShare || step.Element is null)
            {
                continue;
            }

            var table = step.Object is null ? "the table" : step.Object.Split(' ')[0];
            var (reason, columns, detail) = WhyNoSeek(step.Element);
            var filtered = reason == ScanReason.None ? FilterColumns(step.Element) : columns;
            var outputs = OutputColumns(step.Element).Except(filtered).ToList();
            var rows = PlanReport.Rows(rowsRead);
            var returned = PlanReport.Rows(step.EstimatedRows);

            var explanation = reason switch
            {
                ScanReason.FunctionOnColumn =>
                    $"The filter wraps {string.Join(" and ", columns)} in {detail}, so SQL Server has to work out the function for every row before it can compare. " +
                    $"An index cannot be used to seek on a function's result, so all {rows} rows of {table} are read to return about {returned}. " +
                    "Compare the column itself with a range instead, such as a start and end date.",
                ScanReason.LeadingWildcard =>
                    $"The filter searches {columns[0]} with LIKE and a pattern that starts with a wildcard, so a match can be anywhere in the text. " +
                    $"An index is sorted from the first character, so it cannot help, and all {rows} rows of {table} are read to return about {returned}. " +
                    "Search from the start of the text if you can, or use full-text search.",
                ScanReason.ConversionOnColumn =>
                    $"The filter converts {columns[0]} to another type on every row, so an index on it cannot be used to seek, and all {rows} rows of {table} are read.",
                _ =>
                    $"SQL Server reads all {rows} rows of {table} to return about {returned}, because no index lets it go straight to the rows it needs.",
            };

            yield return new Finding
            {
                Cause = Cause.LargeScan,
                Title = reason switch
                {
                    ScanReason.FunctionOnColumn => $"Scan of {table}: a function on {string.Join(", ", columns)} stops an index seek",
                    ScanReason.LeadingWildcard => $"Scan of {table}: a leading wildcard on {columns[0]} stops an index seek",
                    ScanReason.ConversionOnColumn => $"Scan of {table}: a conversion of {columns[0]} stops an index seek",
                    _ => $"Scan of {table}, {rows} rows",
                },
                Explanation = explanation,
                StepNodeId = step.NodeId,
                Table = table,
                Columns = columns,
                ScanReason = reason,
                Share = share,
                KeyColumns = filtered,
                IncludeColumns = outputs,
                Rewrite = reason switch
                {
                    ScanReason.FunctionOnColumn => DateRange(step.Element),
                    ScanReason.LeadingWildcard => StartsWith(step.Element),
                    _ => null,
                },
            };
        }
    }

    // Looks at the scan's own filter for something that would stop any index seek on a column.
    private static (ScanReason Reason, IReadOnlyList<string> Columns, string Detail) WhyNoSeek(XElement relOp)
    {
        if (PlanXml.Predicate(relOp) is not { } predicate)
        {
            return (ScanReason.None, [], "");
        }

        // LIKE whose pattern starts with %: the first constant in the pattern, in reading order.
        foreach (var like in predicate.Descendants(PlanXml.Ns + "Intrinsic").Where(i => (string?)i.Attribute("FunctionName") == "like"))
        {
            var args = PlanXml.Arguments(like);
            if (args.Count >= 2 && PlanXml.DirectColumn(args[0]) is { } column &&
                args[1].Descendants(PlanXml.Ns + "Const").FirstOrDefault() is { } first &&
                ((string?)first.Attribute("ConstValue") ?? "").TrimStart('N').TrimStart('\'').StartsWith('%'))
            {
                return (ScanReason.LeadingWildcard, [PlanXml.Clean((string?)column.Attribute("Column"))], "");
            }
        }

        // A function, other than LIKE, applied directly to a table column, such as datepart(year, OrderDate).
        var functions = predicate.Descendants(PlanXml.Ns + "Intrinsic")
            .Where(i => (string?)i.Attribute("FunctionName") is { } name && name != "like")
            .Select(i => (Name: (string)i.Attribute("FunctionName")!, Columns: PlanXml.Arguments(i).Select(PlanXml.DirectColumn).OfType<XElement>().ToList()))
            .Where(f => f.Columns.Count > 0)
            .ToList();
        if (functions.Count > 0)
        {
            var columns = functions.SelectMany(f => f.Columns).Select(c => PlanXml.Clean((string?)c.Attribute("Column"))).Distinct().ToList();
            var names = functions.Select(f => f.Name.ToUpper(CultureInfo.InvariantCulture)).Distinct();
            return (ScanReason.FunctionOnColumn, columns, string.Join(" and ", names));
        }

        // An implicit conversion of a table column.
        var converted = predicate.Descendants(PlanXml.Ns + "Convert")
            .Where(c => (string?)c.Attribute("Implicit") == "1")
            .Select(c => PlanXml.Arguments(c).Select(PlanXml.DirectColumn).OfType<XElement>().FirstOrDefault())
            .OfType<XElement>()
            .FirstOrDefault();
        if (converted is not null)
        {
            return (ScanReason.ConversionOnColumn, [PlanXml.Clean((string?)converted.Attribute("Column"))], "");
        }

        return (ScanReason.None, [], "");
    }

    // A key lookup that is a large part of the plan: it fetches each row's other columns from the table, one row at a time.
    private static IEnumerable<Finding> KeyLookups(ExecutionPlan plan)
    {
        foreach (var step in plan.Steps.Where(s => s.Operator is "Key Lookup" or "RID Lookup"))
        {
            var share = plan.ShareOfCost(step);
            if (share < MinimumShare || step.Element is null)
            {
                continue;
            }

            var table = step.Object is null ? "the table" : step.Object.Split(' ')[0];
            var columns = step.Element.Element(PlanXml.Ns + "OutputList")?.Elements(PlanXml.Ns + "ColumnReference")
                .Where(PlanXml.IsTableColumn).Select(c => PlanXml.Clean((string?)c.Attribute("Column"))).Distinct().ToList() ?? [];
            var runs = PlanReport.Rows(step.EstimatedExecutions * Math.Max(1, step.EstimatedRows));
            var seek = SeekFeeding(step.Element);

            yield return new Finding
            {
                Cause = Cause.KeyLookup,
                Title = $"Key lookup into {table}, about {runs} times",
                Explanation =
                    $"An index finds the rows, but it does not hold {(columns.Count == 0 ? "every column the query needs" : string.Join(", ", columns))}, " +
                    $"so SQL Server goes back to {table} for each row, about {runs} times, one row at a time. " +
                    "Adding those columns to the index with INCLUDE lets SQL Server answer from the index alone.",
                StepNodeId = step.NodeId,
                Table = table,
                Columns = columns,
                Share = share,
                Index = seek?.Index,
                KeyColumns = seek?.Keys ?? [],
                IncludeColumns = columns,
            };
        }
    }

    // The index seek beside a lookup, under the same join: the index that finds the rows the lookup completes.
    private static (string Index, IReadOnlyList<string> Keys)? SeekFeeding(XElement lookup)
    {
        var join = lookup.Ancestors(PlanXml.Ns + "RelOp").FirstOrDefault();
        var seek = join?.Descendants(PlanXml.Ns + "RelOp")
            .Where(r => r != lookup && r.Ancestors(PlanXml.Ns + "RelOp").First() == join)
            .FirstOrDefault(r => (string?)r.Attribute("PhysicalOp") is "Index Seek" or "Index Scan");
        var obj = seek is null ? null : ExecutionPlan.OperatorDetail(seek)?.Element(PlanXml.Ns + "Object");
        if (seek is null || obj?.Attribute("Index") is not { } index)
        {
            return null;
        }

        var keys = seek.Descendants(PlanXml.Ns + "RangeColumns").Elements(PlanXml.Ns + "ColumnReference")
            .Select(c => PlanXml.Clean((string?)c.Attribute("Column"))).Distinct().ToList();
        return (PlanXml.Clean(index.Value), keys);
    }

    // The table columns the step returns.
    private static List<string> OutputColumns(XElement relOp) =>
        relOp.Element(PlanXml.Ns + "OutputList")?.Elements(PlanXml.Ns + "ColumnReference").Where(PlanXml.IsTableColumn)
            .Select(c => PlanXml.Clean((string?)c.Attribute("Column"))).Distinct().ToList() ?? [];

    // The table columns the step's own filter compares.
    private static List<string> FilterColumns(XElement relOp) =>
        PlanXml.Predicate(relOp)?.Descendants(PlanXml.Ns + "ColumnReference").Where(PlanXml.IsTableColumn)
            .Select(c => PlanXml.Clean((string?)c.Attribute("Column"))).Distinct().ToList() ?? [];

    // YEAR(col) = @y [AND MONTH(col) = @m] rewritten as a range on the column itself, which an index can seek.
    // DATEPART's first argument in the plan is the part: 0 for year, 2 for month.
    private static string? DateRange(XElement relOp)
    {
        var parts = new Dictionary<string, string>();
        string? column = null;
        foreach (var compare in PlanXml.Predicate(relOp)!.Descendants(PlanXml.Ns + "Compare").Where(c => (string?)c.Attribute("CompareOp") == "EQ"))
        {
            var args = PlanXml.Arguments(compare);
            var datepart = args.Count == 2 ? args[0].Element(PlanXml.Ns + "Intrinsic") : null;
            var value = args.Count == 2 ? args[1].Descendants(PlanXml.Ns + "ColumnReference").FirstOrDefault() : null;
            if (datepart is null || (string?)datepart.Attribute("FunctionName") != "datepart" || value is null || PlanXml.IsTableColumn(value))
            {
                continue;
            }

            var dArgs = PlanXml.Arguments(datepart);
            var part = dArgs.Count == 2 ? (string?)dArgs[0].Descendants(PlanXml.Ns + "Const").FirstOrDefault()?.Attribute("ConstValue") : null;
            if (dArgs.Count == 2 && PlanXml.DirectColumn(dArgs[1]) is { } c && part is "(0)" or "(2)")
            {
                column = PlanXml.Clean((string?)c.Attribute("Column"));
                parts[part == "(0)" ? "year" : "month"] = (string)value.Attribute("Column")!;
            }
        }

        if (column is null || !parts.TryGetValue("year", out var year))
        {
            return null;
        }

        return parts.TryGetValue("month", out var month)
            ? $"{column} >= DATEFROMPARTS({year}, {month}, 1) AND {column} < DATEADD(month, 1, DATEFROMPARTS({year}, {month}, 1))"
            : $"{column} >= DATEFROMPARTS({year}, 1, 1) AND {column} < DATEFROMPARTS({year} + 1, 1, 1)";
    }

    // LIKE N'%' + @p + N'%' rewritten to search from the start of the text: LIKE @p + N'%'.
    private static string? StartsWith(XElement relOp)
    {
        var like = PlanXml.Predicate(relOp)!.Descendants(PlanXml.Ns + "Intrinsic").First(i => (string?)i.Attribute("FunctionName") == "like");
        var args = PlanXml.Arguments(like);
        var column = PlanXml.DirectColumn(args[0]);
        var parameter = args[1].Descendants(PlanXml.Ns + "ColumnReference")
            .FirstOrDefault(c => ((string?)c.Attribute("Column"))?.StartsWith('@') == true);
        return column is null || parameter is null
            ? null
            : $"{PlanXml.Clean((string?)column.Attribute("Column"))} LIKE {(string)parameter.Attribute("Column")!} + N'%'";
    }

    // SQL Server's own suggestion of an index that would help, when it expects a worthwhile gain.
    private static IEnumerable<Finding> MissingIndexes(ExecutionPlan plan)
    {
        if (plan.Statement is null)
        {
            yield break;
        }

        foreach (var group in plan.Statement.Descendants(PlanXml.Ns + "MissingIndexGroup"))
        {
            var impact = ExecutionPlan.Number(group, "Impact") ?? 0;
            if (impact < MinimumIndexImpact || group.Element(PlanXml.Ns + "MissingIndex") is not { } index)
            {
                continue;
            }

            string[] Columns(string usage) => index.Elements(PlanXml.Ns + "ColumnGroup")
                .Where(g => (string?)g.Attribute("Usage") == usage)
                .SelectMany(g => g.Elements(PlanXml.Ns + "Column"))
                .Select(c => PlanXml.Clean((string?)c.Attribute("Name"))).ToArray();

            var keys = Columns("EQUALITY").Concat(Columns("INEQUALITY")).ToList();
            var includes = Columns("INCLUDE");
            var table = PlanXml.TableName(index);

            yield return new Finding
            {
                Cause = Cause.MissingIndex,
                Title = $"Missing index on {table} ({string.Join(", ", keys)})",
                Explanation =
                    $"No index on {table} starts with {string.Join(", ", keys)}, so SQL Server reads far more of the table than it needs to find the rows. " +
                    $"SQL Server estimates an index on {string.Join(", ", keys)}{(includes.Length == 0 ? "" : $", including {string.Join(", ", includes)},")} " +
                    $"would cut this query's cost by about {impact.ToString("0", CultureInfo.InvariantCulture)}%.",
                // The scan of that table, the step the index would replace, if there is one.
                StepNodeId = plan.Steps.Where(s => s.PhysicalOp.EndsWith("Scan", StringComparison.Ordinal) && s.Object?.Split(' ')[0] == table)
                    .OrderByDescending(s => s.OwnCost).Select(s => (int?)s.NodeId).FirstOrDefault(),
                Table = table,
                Columns = keys,
                KeyColumns = keys,
                IncludeColumns = includes,
                Share = impact / 100,
            };
        }
    }
}
