using DbPilot.Causes;

namespace DbPilot.Tests.Causes;

public class FixSuggestionsTests
{
    private static Finding F(Cause cause, ScanReason reason = ScanReason.None) =>
        new() { Cause = cause, ScanReason = reason, Title = "", Explanation = "", Table = "dbo.Orders" };

    [Fact]
    public void A_missing_index_becomes_a_create_index_statement()
    {
        var fix = FixSuggestions.For(F(Cause.MissingIndex) with { KeyColumns = ["CustomerId"], IncludeColumns = ["Total"] });

        Assert.Equal("CREATE NONCLUSTERED INDEX IX_Orders_CustomerId\n    ON dbo.Orders (CustomerId)\n    INCLUDE (Total);", fix.Sql.ReplaceLineEndings("\n"));
        Assert.Contains("a little slower", fix.Explanation);
    }

    [Fact]
    public void A_key_lookup_extends_the_index_that_finds_the_rows_after_a_check()
    {
        var fix = FixSuggestions.For(F(Cause.KeyLookup) with { Index = "IX_Orders_Status", KeyColumns = ["Status"], IncludeColumns = ["OrderDate", "Total"] });

        Assert.Contains("Check first that its key is only (Status)", fix.Sql);
        Assert.Contains("CREATE NONCLUSTERED INDEX IX_Orders_Status", fix.Sql);
        Assert.Contains("INCLUDE (OrderDate, Total)", fix.Sql);
        Assert.Contains("WITH (DROP_EXISTING = ON);", fix.Sql);
        Assert.Contains("Adds OrderDate and Total to IX_Orders_Status", fix.Explanation);
    }

    [Fact]
    public void A_key_lookup_without_its_index_says_what_to_add()
    {
        var fix = FixSuggestions.For(F(Cause.KeyLookup) with { IncludeColumns = ["Total"] });

        Assert.StartsWith("-- Add INCLUDE (Total)", fix.Sql);
    }

    [Fact]
    public void An_implicit_conversion_is_fixed_in_the_code_with_the_likely_type()
    {
        var fix = FixSuggestions.For(F(Cause.ImplicitConversion) with { Table = "dbo.Customers", Columns = ["Email"], Rewrite = "nvarchar(200)", Parameter = "@Email" });

        Assert.Contains("OBJECT_ID(N'dbo.Customers') AND c.name = N'Email'", fix.Sql);
        Assert.Contains("@Email varchar(200) instead of nvarchar(200)", fix.Sql);
        Assert.Contains("Nothing in the database changes", fix.Explanation);
    }

    [Fact]
    public void A_function_on_a_date_becomes_a_range_and_an_index()
    {
        var fix = FixSuggestions.For(F(Cause.LargeScan, ScanReason.FunctionOnColumn) with
        {
            Columns = ["OrderDate"],
            IncludeColumns = ["Total"],
            Rewrite = "OrderDate >= DATEFROMPARTS(@Year, 1, 1) AND OrderDate < DATEFROMPARTS(@Year + 1, 1, 1)",
        });

        Assert.Contains("WHERE OrderDate >= DATEFROMPARTS(@Year, 1, 1)", fix.Sql);
        Assert.Contains("ON dbo.Orders (OrderDate)\n    INCLUDE (Total);", fix.Sql.ReplaceLineEndings("\n"));
    }

    [Fact]
    public void A_leading_wildcard_suggests_searching_from_the_start_and_says_the_results_change()
    {
        var fix = FixSuggestions.For(F(Cause.LargeScan, ScanReason.LeadingWildcard) with { Columns = ["ShippingCity"], Rewrite = "ShippingCity LIKE @CityPart + N'%'" });

        Assert.Contains("WHERE ShippingCity LIKE @CityPart + N'%'", fix.Sql);
        Assert.Contains("full-text index", fix.Sql);
        Assert.Contains("This changes the results", fix.Explanation);
    }

    [Fact]
    public void A_scan_with_no_filter_suggests_asking_for_less()
    {
        Assert.Contains("add a WHERE clause or TOP", FixSuggestions.For(F(Cause.LargeScan)).Sql);
    }

    [Fact]
    public void Names_that_need_brackets_get_them()
    {
        Assert.Equal("[Ship City]", FixSuggestions.Quote("Ship City"));
        Assert.Equal("[a]]b]", FixSuggestions.Quote("a]b"));
        Assert.Equal("Total", FixSuggestions.Quote("Total"));
    }

    [Fact]
    public void Index_names_stay_within_sql_servers_limit()
    {
        Assert.Equal(128, FixSuggestions.IndexName("dbo.Orders", [new string('x', 200)]).Length);
    }
}
