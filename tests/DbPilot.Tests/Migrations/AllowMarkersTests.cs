using DbPilot.Migrations;

namespace DbPilot.Tests.Migrations;

public class AllowMarkersTests
{
    private static List<MigrationFinding> Check(string sql)
    {
        var (findings, errors) = MigrationChecker.Check(sql, "m.sql");
        Assert.Empty(errors);
        return findings;
    }

    [Fact]
    public void A_marker_with_the_rule_and_a_reason_allows_the_change_below_it()
    {
        var f = Assert.Single(Check("-- dbpilot-allow: drop-column Nothing has read City since v2.3.\nALTER TABLE dbo.Customers DROP COLUMN City;"));

        Assert.Equal("drop-column", f.Rule);
        Assert.Equal("Nothing has read City since v2.3.", f.AllowedBecause);
    }

    [Fact]
    public void A_marker_can_sit_anywhere_in_the_comment_lines_just_above()
    {
        var f = Assert.Single(Check("-- dbpilot-allow: drop-table Empty since March.\n-- Ticket 42.\nDROP TABLE dbo.Old;"));

        Assert.NotNull(f.AllowedBecause);
    }

    [Theory]
    [InlineData("-- dbpilot-allow: drop-table Empty since March.\n\nDROP TABLE dbo.Old;")]
    [InlineData("-- dbpilot-allow: drop-table Empty since March.\nSELECT 1;\nDROP TABLE dbo.Old;")]
    [InlineData("-- dbpilot-allow: drop-column The wrong rule.\nDROP TABLE dbo.Old;")]
    public void A_marker_after_a_gap_or_for_another_rule_allows_nothing(string sql)
    {
        Assert.Null(Assert.Single(Check(sql), f => f.Rule == "drop-table").AllowedBecause);
    }

    [Fact]
    public void A_marker_without_a_reason_is_ignored_and_reported()
    {
        var findings = Check("-- dbpilot-allow: drop-table\nDROP TABLE dbo.Old;");

        Assert.Null(Assert.Single(findings, f => f.Rule == "drop-table").AllowedBecause);
        var marker = Assert.Single(findings, f => f.Rule == "allow-marker");
        Assert.Equal(Risk.Low, marker.Risk);
        Assert.Contains("gives no reason", marker.Message);
    }

    [Fact]
    public void A_marker_naming_a_rule_that_does_not_exist_is_reported()
    {
        var marker = Assert.Single(Check("-- dbpilot-allow: drop-everything Because.\nSELECT 1;"));

        Assert.Equal("allow-marker", marker.Rule);
        Assert.Contains("'drop-everything', which is not a rule", marker.Message);
    }
}
