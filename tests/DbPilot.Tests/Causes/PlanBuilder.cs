using DbPilot.Plans;

namespace DbPilot.Tests.Causes;

// Builds small showplan documents for the cause rule tests.
internal static class PlanBuilder
{
    public static ExecutionPlan Plan(string relOps, string warnings = "", string missingIndexes = "", double cost = 1) => ExecutionPlan.Parse($"""
        <ShowPlanXML xmlns="http://schemas.microsoft.com/sqlserver/2004/07/showplan" Version="1.564">
          <BatchSequence><Batch><Statements>
            <StmtSimple StatementText="SELECT 1" StatementSubTreeCost="{cost}">
              <QueryPlan>
                {(warnings.Length == 0 ? "" : $"<Warnings>{warnings}</Warnings>")}
                {(missingIndexes.Length == 0 ? "" : $"<MissingIndexes>{missingIndexes}</MissingIndexes>")}
                {relOps}
              </QueryPlan>
            </StmtSimple>
          </Statements></Batch></BatchSequence>
        </ShowPlanXML>
        """);

    public static string Column(string table, string column) =>
        $"""<ScalarOperator><Identifier><ColumnReference Database="[ShopSample]" Schema="[dbo]" Table="[{table}]" Column="{column}" /></Identifier></ScalarOperator>""";

    public static string Parameter(string name) =>
        $"""<ScalarOperator><Identifier><ColumnReference Column="{name}" /></Identifier></ScalarOperator>""";

    // A scan of a whole table, costing everything, with an optional filter.
    public static string Scan(string table, double rows, string predicate = "", string op = "Clustered Index Scan", string index = "PK", double cost = 1) => $"""
        <RelOp NodeId="1" PhysicalOp="{op}" LogicalOp="{op}" EstimateRows="10" EstimatedRowsRead="{rows}" TableCardinality="{rows}" EstimatedTotalSubtreeCost="{cost}" Parallel="0">
          <OutputList />
          <IndexScan Ordered="0">
            <Object Database="[ShopSample]" Schema="[dbo]" Table="[{table}]" Index="[{index}]" />
            {(predicate.Length == 0 ? "" : $"<Predicate><ScalarOperator>{predicate}</ScalarOperator></Predicate>")}
          </IndexScan>
        </RelOp>
        """;

    public static string MissingIndex(string table, double impact, string usage, params string[] columns) => $"""
        <MissingIndexGroup Impact="{impact}">
          <MissingIndex Database="[ShopSample]" Schema="[dbo]" Table="[{table}]">
            <ColumnGroup Usage="{usage}">{string.Concat(columns.Select(c => $"<Column Name=\"[{c}]\" />"))}</ColumnGroup>
          </MissingIndex>
        </MissingIndexGroup>
        """;
}
