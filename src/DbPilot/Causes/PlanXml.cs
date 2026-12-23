using System.Xml.Linq;
using DbPilot.Plans;

namespace DbPilot.Causes;

// Small helpers for reading the parts of showplan XML the cause rules need.
internal static class PlanXml
{
    public static readonly XNamespace Ns = ExecutionPlan.Showplan;

    // A real table column, as opposed to a parameter or SQL Server's own expression names.
    public static bool IsTableColumn(XElement columnReference) => columnReference.Attribute("Table") is not null;

    public static string Clean(string? name) => (name ?? "").Trim('[', ']');

    public static string TableName(XElement element) =>
        $"{Clean((string?)element.Attribute("Schema"))}.{Clean((string?)element.Attribute("Table"))}".Trim('.');

    // The step's own filter: the Predicate inside its operator element, not inside a step under it.
    public static XElement? Predicate(XElement relOp) =>
        ExecutionPlan.OperatorDetail(relOp)?.Elements(Ns + "Predicate").FirstOrDefault();

    // The arguments of an Intrinsic, Convert or Compare: its ScalarOperator children.
    public static IReadOnlyList<XElement> Arguments(XElement element) => element.Elements(Ns + "ScalarOperator").ToList();

    // The table column an argument is, if it is just a column.
    public static XElement? DirectColumn(XElement scalarOperator) =>
        scalarOperator.Element(Ns + "Identifier")?.Element(Ns + "ColumnReference") is { } c && IsTableColumn(c) ? c : null;
}
