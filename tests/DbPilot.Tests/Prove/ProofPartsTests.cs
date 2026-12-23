using DbPilot.Causes;
using DbPilot.Prove;

namespace DbPilot.Tests.Prove;

public class ProofPartsTests
{
    [Fact]
    public void Logical_reads_are_added_up_across_tables_without_lob_reads()
    {
        const string message =
            "Table 'Orders'. Scan count 1, logical reads 4512, physical reads 0, page server reads 0, read-ahead reads 0, lob logical reads 7, lob physical reads 0.\n" +
            "Table 'Worktable'. Scan count 0, logical reads 3, physical reads 0.";

        Assert.Equal(4515, Measurement.LogicalReads(message));
        Assert.Equal(0, Measurement.LogicalReads("SQL Server Execution Times: CPU time = 0 ms"));
    }

    [Fact]
    public void The_median_is_the_middle_run()
    {
        Assert.Equal(3, Measurement.Median([1, 3, 100]));
        Assert.Equal(2.5, Measurement.Median([1, 2, 3, 100]));
    }

    [Theory]
    [InlineData(100, 2, "faster", "98% faster")]
    [InlineData(100, 110, "faster", "10% slower")]
    [InlineData(4512, 3, "fewer", "99.9% fewer")]
    [InlineData(5, 5, "fewer", "no change")]
    public void The_change_is_a_percentage_in_words(double before, double after, string less, string expected)
    {
        Assert.Equal(expected, ProofReport.Change(before, after, less, less == "faster" ? "slower" : "more"));
    }

    [Theory]
    [InlineData("varchar", 200, 0, 0, "varchar(200)")]
    [InlineData("nvarchar", 400, 0, 0, "nvarchar(200)")]
    [InlineData("nvarchar", -1, 0, 0, "nvarchar(max)")]
    [InlineData("decimal", 9, 10, 2, "decimal(10, 2)")]
    [InlineData("datetime2", 8, 27, 7, "datetime2(7)")]
    [InlineData("int", 4, 10, 0, "int")]
    public void A_columns_type_is_written_as_it_is_declared(string name, short maxLength, byte precision, byte scale, string expected)
    {
        Assert.Equal(expected, ProofFix.TypeName(name, maxLength, precision, scale));
    }

    [Fact]
    public void A_restore_moves_every_file_into_the_copy()
    {
        var sql = ThrowawayCopy.RestoreSql("Shop]Sample", [("Shop_Data", "D"), ("Shop_Log", "L")]);

        Assert.Equal(
            "RESTORE DATABASE [Shop]]Sample] FROM DISK = @Path WITH MOVE N'Shop_Data' TO N'/var/opt/mssql/data/dbpilot_0.mdf', " +
            "MOVE N'Shop_Log' TO N'/var/opt/mssql/data/dbpilot_1.ldf', REPLACE, RECOVERY;", sql);
    }

    private static Finding F(Cause cause, ScanReason reason = ScanReason.None) =>
        new() { Cause = cause, ScanReason = reason, Title = "", Explanation = "", Table = "dbo.Orders" };

    [Fact]
    public void Index_fixes_and_parameter_types_can_be_proved()
    {
        Assert.NotNull(ProofFix.For(F(Cause.MissingIndex) with { KeyColumns = ["CustomerId"] }, out _));
        Assert.NotNull(ProofFix.For(F(Cause.KeyLookup) with { Index = "IX_Orders_Status", KeyColumns = ["Status"], IncludeColumns = ["Total"] }, out _));

        var conversion = ProofFix.For(F(Cause.ImplicitConversion) with { Columns = ["Email"], Parameter = "@Email", Rewrite = "nvarchar(200)" }, out _);
        Assert.NotNull(conversion);
        Assert.Null(conversion.Sql);
        Assert.Equal("@Email", conversion.Parameter);
    }

    [Theory]
    [InlineData("FunctionOnColumn")]
    [InlineData("LeadingWildcard")]
    public void A_fix_that_rewrites_the_query_cannot_be_proved_and_says_why(string reason)
    {
        Assert.Null(ProofFix.For(F(Cause.LargeScan, Enum.Parse<ScanReason>(reason)) with { Columns = ["OrderDate"] }, out var whyNot));
        Assert.Contains("rewrites the query itself", whyNot);
    }
}
