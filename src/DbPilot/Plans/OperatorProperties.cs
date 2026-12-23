using System.Xml.Linq;

namespace DbPilot.Plans;

// JK's part: reading one property of an operator from the plan XML.
internal static class OperatorProperties
{
    // How many rows SQL Server expects the operator to read before its predicate filters them.
    // Comparing it with EstimateRows, the rows it returns, shows a scan that reads far more than it needs:
    // the clue task 6 uses to find a scan on a large table.
    // It is an attribute of RelOp, present from SQL Server 2016 SP1, and only on operators that read rows
    // and filter them. Missing means the plan does not say, so it is null rather than zero.
    public static double? EstimatedRowsRead(XElement relOp) =>
        ExecutionPlan.Number(relOp, "EstimatedRowsRead");
}
