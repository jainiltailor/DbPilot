using DbPilot.Causes;
using static DbPilot.Tests.Causes.PlanBuilder;

namespace DbPilot.Tests.Causes;

public class CauseRulesTests
{
    private static readonly string DatePart =
        $"""<Compare CompareOp="EQ"><ScalarOperator><Intrinsic FunctionName="datepart"><ScalarOperator><Const ConstValue="(0)" /></ScalarOperator>{Column("Orders", "OrderDate")}</Intrinsic></ScalarOperator>{Parameter("@Year")}</Compare>""";

    private static string Like(string firstConst) =>
        $"""<Intrinsic FunctionName="like">{Column("Orders", "ShippingCity")}<ScalarOperator><Arithmetic Operation="ADD"><ScalarOperator><Const ConstValue="{firstConst}" /></ScalarOperator>{Parameter("@CityPart")}</Arithmetic></ScalarOperator></Intrinsic>""";

    [Fact]
    public void A_plain_scan_of_a_large_table_is_found()
    {
        var finding = Assert.Single(CauseRules.Find(Plan(Scan("Orders", 400_000))));

        Assert.Equal(Cause.LargeScan, finding.Cause);
        Assert.Equal(ScanReason.None, finding.ScanReason);
        Assert.Contains("reads all 400,000 rows of dbo.Orders", finding.Explanation);
    }

    [Fact]
    public void A_scan_of_a_small_table_is_left_out()
    {
        Assert.Empty(CauseRules.Find(Plan(Scan("Orders", CauseRules.LargeTableRows - 1))));
    }

    [Fact]
    public void A_scan_that_is_a_small_part_of_the_cost_is_left_out()
    {
        Assert.Empty(CauseRules.Find(Plan(Scan("Orders", 400_000, cost: 0.2), cost: 1)));
    }

    [Fact]
    public void A_function_on_a_column_is_named_as_the_reason()
    {
        var finding = Assert.Single(CauseRules.Find(Plan(Scan("Orders", 400_000, DatePart))));

        Assert.Equal(ScanReason.FunctionOnColumn, finding.ScanReason);
        Assert.Equal(["OrderDate"], finding.Columns);
        Assert.Contains("wraps OrderDate in DATEPART", finding.Explanation);
    }

    [Fact]
    public void A_leading_wildcard_is_named_as_the_reason()
    {
        var finding = Assert.Single(CauseRules.Find(Plan(Scan("Orders", 400_000, Like("N'%'")))));

        Assert.Equal(ScanReason.LeadingWildcard, finding.ScanReason);
        Assert.Equal(["ShippingCity"], finding.Columns);
    }

    [Fact]
    public void A_pattern_that_starts_with_text_is_not_a_leading_wildcard()
    {
        var finding = Assert.Single(CauseRules.Find(Plan(Scan("Orders", 400_000, Like("N'Lon'")))));

        Assert.Equal(ScanReason.None, finding.ScanReason);
    }

    [Fact]
    public void A_missing_index_explains_a_plain_scan_of_the_same_table()
    {
        var finding = Assert.Single(CauseRules.Find(Plan(Scan("Orders", 400_000), missingIndexes: MissingIndex("Orders", 99, "EQUALITY", "CustomerId"))));

        Assert.Equal(Cause.MissingIndex, finding.Cause);
        Assert.Equal(["CustomerId"], finding.Columns);
        Assert.Equal(1, finding.StepNodeId);
        Assert.Contains("cut this query's cost by about 99%", finding.Explanation);
    }

    [Fact]
    public void An_index_suggestion_that_cannot_help_a_leading_wildcard_is_dropped()
    {
        var finding = Assert.Single(CauseRules.Find(Plan(Scan("Orders", 400_000, Like("N'%'")), missingIndexes: MissingIndex("Orders", 81, "INEQUALITY", "ShippingCity"))));

        Assert.Equal(ScanReason.LeadingWildcard, finding.ScanReason);
    }

    [Fact]
    public void A_small_index_suggestion_is_left_out()
    {
        Assert.DoesNotContain(CauseRules.Find(Plan(Scan("Orders", 400_000), missingIndexes: MissingIndex("Orders", 10, "EQUALITY", "CustomerId"))),
            f => f.Cause == Cause.MissingIndex);
    }

    [Fact]
    public void A_costly_key_lookup_is_found_with_the_columns_it_fetches()
    {
        var plan = Plan("""
            <RelOp NodeId="0" PhysicalOp="Nested Loops" LogicalOp="Inner Join" EstimateRows="411" EstimatedTotalSubtreeCost="1.31" Parallel="0">
              <OutputList />
              <NestedLoops Optimized="0">
                <RelOp NodeId="2" PhysicalOp="Index Seek" LogicalOp="Index Seek" EstimateRows="411" EstimatedTotalSubtreeCost="0.004" Parallel="0">
                  <IndexScan><Object Database="[ShopSample]" Schema="[dbo]" Table="[Orders]" Index="[IX_Orders_Status]" /></IndexScan>
                </RelOp>
                <RelOp NodeId="4" PhysicalOp="Clustered Index Seek" LogicalOp="Clustered Index Seek" EstimateRows="1" EstimateRebinds="410" EstimatedTotalSubtreeCost="1.30" Parallel="0">
                  <OutputList>
                    <ColumnReference Database="[ShopSample]" Schema="[dbo]" Table="[Orders]" Column="OrderDate" />
                    <ColumnReference Database="[ShopSample]" Schema="[dbo]" Table="[Orders]" Column="Total" />
                  </OutputList>
                  <IndexScan Lookup="1"><Object Database="[ShopSample]" Schema="[dbo]" Table="[Orders]" Index="[PK]" /></IndexScan>
                </RelOp>
              </NestedLoops>
            </RelOp>
            """, cost: 1.31);

        var finding = Assert.Single(CauseRules.Find(plan));

        Assert.Equal(Cause.KeyLookup, finding.Cause);
        Assert.Equal(4, finding.StepNodeId);
        Assert.Equal(["OrderDate", "Total"], finding.Columns);
        Assert.Contains("about 411 times", finding.Title);
    }

    [Fact]
    public void An_implicit_conversion_comes_first_and_its_scan_is_not_reported_twice()
    {
        var convertingScan = Scan("Customers", 50_000, op: "Index Scan",
            predicate: $"""<Compare CompareOp="EQ"><ScalarOperator><Convert DataType="nvarchar" Implicit="1">{Column("Customers", "Email")}</Convert></ScalarOperator>{Parameter("@Email")}</Compare>""");
        var warning = """<PlanAffectingConvert ConvertIssue="Seek Plan" Expression="CONVERT_IMPLICIT(nvarchar(200),[ShopSample].[dbo].[Customers].[Email],0)=[@Email]" />""";

        var findings = CauseRules.Find(Plan(convertingScan, warning));

        Assert.Equal(Cause.ImplicitConversion, Assert.Single(findings).Cause);
    }
}
