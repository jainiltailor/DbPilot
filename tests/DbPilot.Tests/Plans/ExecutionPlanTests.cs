using DbPilot.Plans;

namespace DbPilot.Tests.Plans;

public class ExecutionPlanTests
{
    // A cut-down copy of the pending orders plan: a nested loop over an index seek and a key lookup.
    private const string KeyLookupPlan = """
        <ShowPlanXML xmlns="http://schemas.microsoft.com/sqlserver/2004/07/showplan" Version="1.564">
          <BatchSequence><Batch><Statements>
            <StmtSimple StatementText="SELECT OrderId FROM dbo.Orders WHERE Status = 'Pending'" StatementSubTreeCost="1.31224">
              <QueryPlan>
                <RelOp NodeId="0" PhysicalOp="Nested Loops" LogicalOp="Inner Join" EstimateRows="411" EstimatedTotalSubtreeCost="1.31224" Parallel="0">
                  <OutputList />
                  <NestedLoops Optimized="0">
                    <RelOp NodeId="2" PhysicalOp="Index Seek" LogicalOp="Index Seek" EstimateRows="411" EstimatedRowsRead="411" EstimatedTotalSubtreeCost="0.00389451" Parallel="0">
                      <IndexScan Ordered="1"><Object Database="[ShopSample]" Schema="[dbo]" Table="[Orders]" Index="[IX_Orders_Status]" /></IndexScan>
                    </RelOp>
                    <RelOp NodeId="4" PhysicalOp="Clustered Index Seek" LogicalOp="Clustered Index Seek" EstimateRows="1" EstimateRebinds="410" EstimateRewinds="0" EstimatedTotalSubtreeCost="1.30662" Parallel="0">
                      <IndexScan Lookup="1" Ordered="1"><Object Database="[ShopSample]" Schema="[dbo]" Table="[Orders]" Index="[PK_Orders]" /></IndexScan>
                    </RelOp>
                  </NestedLoops>
                </RelOp>
              </QueryPlan>
            </StmtSimple>
          </Statements></Batch></BatchSequence>
        </ShowPlanXML>
        """;

    private static readonly ExecutionPlan Plan = ExecutionPlan.Parse(KeyLookupPlan);

    private static PlanStep Step(int node) => Plan.Steps.Single(s => s.NodeId == node);

    [Fact]
    public void Every_step_is_read_with_the_statement_cost()
    {
        Assert.Equal([0, 2, 4], Plan.Steps.Select(s => s.NodeId));
        Assert.Equal(1.31224, Plan.StatementCost);
        Assert.StartsWith("SELECT OrderId", Plan.StatementText);
    }

    [Fact]
    public void A_steps_own_cost_leaves_out_the_steps_under_it()
    {
        // The join's subtree includes both seeks; on its own it costs only the difference.
        Assert.Equal(1.31224 - 0.00389451 - 1.30662, Step(0).OwnCost, precision: 9);
        Assert.Equal(1.30662, Step(4).OwnCost, precision: 9);
    }

    [Fact]
    public void A_clustered_index_seek_marked_as_a_lookup_is_a_key_lookup()
    {
        Assert.Equal("Key Lookup", Step(4).Operator);
        Assert.Equal("Clustered Index Seek", Step(4).PhysicalOp);
        Assert.Equal("Index Seek", Step(2).Operator);
    }

    [Fact]
    public void The_table_and_index_are_named_without_brackets()
    {
        Assert.Equal("dbo.Orders (IX_Orders_Status)", Step(2).Object);
        Assert.Null(Step(0).Object);
    }

    [Fact]
    public void A_step_inside_a_loop_runs_once_plus_its_rebinds_and_rewinds()
    {
        Assert.Equal(411, Step(4).EstimatedExecutions);
        Assert.Equal(1, Step(2).EstimatedExecutions);
    }

    [Fact]
    public void The_costliest_steps_come_first_with_their_share_of_the_cost()
    {
        var costliest = Plan.Costliest(2);

        Assert.Equal([4, 2], costliest.Select(s => s.NodeId));
        Assert.Equal(0.9957, Plan.ShareOfCost(costliest[0]), precision: 4);
    }

    [Fact]
    public void A_plan_without_a_statement_is_refused()
    {
        Assert.Throws<FormatException>(() => ExecutionPlan.Parse("""<ShowPlanXML xmlns="http://schemas.microsoft.com/sqlserver/2004/07/showplan" />"""));
    }
}
