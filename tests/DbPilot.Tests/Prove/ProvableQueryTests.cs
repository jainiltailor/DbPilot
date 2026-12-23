using DbPilot.Plans;
using DbPilot.Prove;

namespace DbPilot.Tests.Prove;

public class ProvableQueryTests
{
    private static ExecutionPlan PlanWith(string statement, string parameters) => ExecutionPlan.Parse($"""
        <ShowPlanXML xmlns="http://schemas.microsoft.com/sqlserver/2004/07/showplan" Version="1.564">
          <BatchSequence><Batch><Statements>
            <StmtSimple StatementText="{statement}" StatementSubTreeCost="1">
              <QueryPlan>
                <RelOp NodeId="0" PhysicalOp="Index Seek" LogicalOp="Index Seek" EstimateRows="1" EstimatedTotalSubtreeCost="1" Parallel="0"><OutputList /></RelOp>
                <ParameterList>{parameters}</ParameterList>
              </QueryPlan>
            </StmtSimple>
          </Statements></Batch></BatchSequence>
        </ShowPlanXML>
        """);

    [Fact]
    public void Parameters_come_from_the_plan_with_their_compiled_values()
    {
        var query = ProvableQuery.From(PlanWith("SELECT 1 WHERE Email = @Email AND Id = @Id",
            """
            <ColumnReference Column="@Email" ParameterDataType="nvarchar(200)" ParameterCompiledValue="N'sophie@example.com'" />
            <ColumnReference Column="@Id" ParameterDataType="int" ParameterCompiledValue="(42)" />
            """));

        Assert.Equal([new QueryParameter("@Email", "nvarchar(200)", "N'sophie@example.com'"), new QueryParameter("@Id", "int", "42")], query.Parameters);
    }

    [Fact]
    public void The_batch_runs_the_statement_with_sp_executesql()
    {
        var query = new ProvableQuery("SELECT * FROM dbo.Orders WHERE Status = 'Pending' AND CustomerId = @CustomerId", [new QueryParameter("@CustomerId", "int", "1")]);

        Assert.Equal(
            "EXEC sys.sp_executesql N'SELECT * FROM dbo.Orders WHERE Status = ''Pending'' AND CustomerId = @CustomerId', N'@CustomerId int', @CustomerId = 1;",
            query.Batch());
    }

    [Fact]
    public void A_parameter_can_be_given_another_type_for_the_after_run()
    {
        var query = new ProvableQuery("SELECT 1 WHERE Email = @Email", [new QueryParameter("@Email", "nvarchar(200)", "N'a@b.c'")]);

        Assert.Contains("N'@Email varchar(200)'", query.Batch(new Dictionary<string, string> { ["@Email"] = "varchar(200)" }));
    }

    [Fact]
    public void A_statement_without_parameters_runs_as_it_is()
    {
        Assert.Equal("SELECT 1", new ProvableQuery("SELECT 1", []).Batch());
    }

    [Theory]
    [InlineData("(42)", "42")]
    [InlineData("((-1.5))", "-1.5")]
    [InlineData("N'(not a number)'", "N'(not a number)'")]
    [InlineData(null, "NULL")]
    public void Compiled_values_become_values_exec_accepts(string? compiled, string expected)
    {
        Assert.Equal(expected, ProvableQuery.Literal(compiled));
    }
}
