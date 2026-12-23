using System.Globalization;
using System.Xml.Linq;

namespace DbPilot.Plans;

// One step of an execution plan: an operator such as a scan, a seek or a join.
// Costs are SQL Server's own estimates, in its unitless cost units.
internal sealed record PlanStep
{
    public required int NodeId { get; init; }
    public required string Operator { get; init; }
    public required string PhysicalOp { get; init; }
    public required string LogicalOp { get; init; }
    public string? Object { get; init; }
    public required double SubtreeCost { get; init; }
    public required double OwnCost { get; init; }
    public required double EstimatedRows { get; init; }
    public required double EstimatedExecutions { get; init; }
    public double? EstimatedRowsRead { get; init; }
    public required bool Parallel { get; init; }
    public double? TableRows { get; init; }

    // The RelOp element itself, for the cause rules that look deeper into the plan.
    internal XElement? Element { get; init; }
}

internal sealed record ExecutionPlan(string StatementText, double StatementCost, IReadOnlyList<PlanStep> Steps)
{
    // The statement element, for the cause rules that read its warnings and missing indexes.
    internal XElement? Statement { get; init; }

    public static readonly XNamespace Showplan = "http://schemas.microsoft.com/sqlserver/2004/07/showplan";

    // Reads the first statement of a showplan XML document. Query Store keeps one plan per statement.
    public static ExecutionPlan Parse(string xml)
    {
        var document = XDocument.Parse(xml);
        var statement = document.Descendants(Showplan + "StmtSimple").FirstOrDefault()
            ?? throw new FormatException("The plan has no statement in it.");

        var steps = statement.Descendants(Showplan + "RelOp").Select(ReadStep).ToList();
        var cost = Number(statement, "StatementSubTreeCost") ?? steps.FirstOrDefault()?.SubtreeCost ?? 0;
        return new ExecutionPlan((string?)statement.Attribute("StatementText") ?? "", cost, steps) { Statement = statement };
    }

    // The steps that cost the most on their own, costliest first.
    public IReadOnlyList<PlanStep> Costliest(int count) =>
        Steps.OrderByDescending(s => s.OwnCost).ThenBy(s => s.NodeId).Take(count).ToList();

    public double ShareOfCost(PlanStep step) => StatementCost <= 0 ? 0 : step.OwnCost / StatementCost;

    private static PlanStep ReadStep(XElement relOp)
    {
        var subtree = Number(relOp, "EstimatedTotalSubtreeCost") ?? 0;

        // A step's own cost is its subtree's cost less the steps directly under it.
        var children = ChildSteps(relOp).Sum(child => Number(child, "EstimatedTotalSubtreeCost") ?? 0);

        var physical = (string?)relOp.Attribute("PhysicalOp") ?? "Unknown";
        // SQL Server records a key lookup as a clustered index seek marked Lookup="1"; SSMS shows it as a Key Lookup.
        var lookup = OperatorDetail(relOp)?.Attribute("Lookup")?.Value == "1";
        var name = lookup && physical == "Clustered Index Seek" ? "Key Lookup" : physical;

        return new PlanStep
        {
            NodeId = (int?)Number(relOp, "NodeId") ?? 0,
            Operator = name,
            PhysicalOp = physical,
            LogicalOp = (string?)relOp.Attribute("LogicalOp") ?? "",
            Object = ObjectName(relOp),
            SubtreeCost = subtree,
            OwnCost = Math.Max(0, subtree - children),
            EstimatedRows = Number(relOp, "EstimateRows") ?? 0,
            // An operator inside a loop runs once, plus once for each rebind and rewind.
            EstimatedExecutions = 1 + (Number(relOp, "EstimateRebinds") ?? 0) + (Number(relOp, "EstimateRewinds") ?? 0),
            EstimatedRowsRead = OperatorProperties.EstimatedRowsRead(relOp),
            Parallel = (string?)relOp.Attribute("Parallel") is "1" or "true",
            TableRows = Number(relOp, "TableCardinality"),
            Element = relOp,
        };
    }

    // The RelOps directly under this one: inside its operator element, but not inside a deeper RelOp.
    private static IEnumerable<XElement> ChildSteps(XElement relOp) =>
        relOp.Descendants(Showplan + "RelOp").Where(d => d.Ancestors(Showplan + "RelOp").First() == relOp);

    // The element that describes what the operator does, such as IndexScan or NestedLoops.
    internal static XElement? OperatorDetail(XElement relOp) =>
        relOp.Elements().FirstOrDefault(e => e.Name.LocalName is not ("OutputList" or "Warnings" or "MemoryFractions" or "RunTimeInformation" or "RunTimeCountersPerThread" or "InternalInfo"));

    // The table and index the operator reads, such as dbo.Orders (IX_Orders_Status).
    private static string? ObjectName(XElement relOp)
    {
        var detail = OperatorDetail(relOp);
        var obj = detail?.Elements(Showplan + "Object").FirstOrDefault();
        if (obj is null)
        {
            return null;
        }

        static string Clean(string? name) => (name ?? "").Trim('[', ']');
        var table = $"{Clean((string?)obj.Attribute("Schema"))}.{Clean((string?)obj.Attribute("Table"))}".Trim('.');
        var index = Clean((string?)obj.Attribute("Index"));
        return index.Length == 0 ? table : $"{table} ({index})";
    }

    internal static double? Number(XElement element, string attribute) =>
        double.TryParse((string?)element.Attribute(attribute), NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : null;
}
