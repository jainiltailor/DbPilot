using DbPilot.Causes;
using static DbPilot.Tests.Causes.PlanBuilder;

namespace DbPilot.Tests.Causes;

// JK's part: the implicit conversion rule.
public class ImplicitConversionRuleTests
{
    private const string Expression = "CONVERT_IMPLICIT(nvarchar(200),[ShopSample].[dbo].[Customers].[Email],0)=[@Email]";

    private static readonly string ConvertingScan = Scan("Customers", 50_000, op: "Index Scan", index: "IX_Customers_Email",
        predicate: $"""<Compare CompareOp="EQ"><ScalarOperator><Convert DataType="nvarchar" Length="400" Style="0" Implicit="1">{Column("Customers", "Email")}</Convert></ScalarOperator>{Parameter("@Email")}</Compare>""");

    private static string Warning(string issue, string expression = Expression) =>
        $"""<PlanAffectingConvert ConvertIssue="{issue}" Expression="{expression}" />""";

    [Fact]
    public void A_conversion_that_stops_a_seek_is_found_with_its_column_and_type()
    {
        var finding = Assert.Single(ImplicitConversionRule.Find(Plan(ConvertingScan, Warning("Seek Plan"))));

        Assert.Equal(Cause.ImplicitConversion, finding.Cause);
        Assert.Equal("dbo.Customers", finding.Table);
        Assert.Equal(["Email"], finding.Columns);
        Assert.Equal("Implicit conversion of dbo.Customers.Email to nvarchar(200)", finding.Title);
    }

    [Fact]
    public void The_finding_points_at_the_step_that_converts_and_says_how_many_rows_it_reads()
    {
        var finding = Assert.Single(ImplicitConversionRule.Find(Plan(ConvertingScan, Warning("Seek Plan"))));

        Assert.Equal(1, finding.StepNodeId);
        Assert.Contains("Here that is 50,000 rows.", finding.Explanation);
        Assert.Contains("converts Email to nvarchar(200) on every row", finding.Explanation);
    }

    [Fact]
    public void A_conversion_that_only_affects_a_row_estimate_is_left_out()
    {
        Assert.Empty(ImplicitConversionRule.Find(Plan(ConvertingScan, Warning("Cardinality Estimate", "CONVERT_IMPLICIT(int,[globalagg1007],0)"))));
    }

    [Fact]
    public void A_plan_without_the_warning_has_no_finding()
    {
        Assert.Empty(ImplicitConversionRule.Find(Plan(ConvertingScan)));
    }

    [Fact]
    public void The_same_warning_twice_is_one_finding()
    {
        Assert.Single(ImplicitConversionRule.Find(Plan(ConvertingScan, Warning("Seek Plan") + Warning("Seek Plan"))));
    }

    [Fact]
    public void A_conversion_of_something_other_than_a_table_column_is_left_out()
    {
        Assert.Empty(ImplicitConversionRule.Find(Plan(ConvertingScan, Warning("Seek Plan", "CONVERT_IMPLICIT(int,[Expr1004],0)"))));
    }
}
