using DbPilot.Migrations;

namespace DbPilot.Tests.Migrations;

// JK's rule: UPDATE or DELETE without a WHERE, and TRUNCATE TABLE.
public class UnfilteredChangeRuleTests
{
    private static List<MigrationFinding> Check(string sql)
    {
        var (findings, errors) = MigrationChecker.Check(sql, "test.sql");
        Assert.Empty(errors);
        return findings.Where(f => f.Rule == "unfiltered-change").ToList();
    }

    [Theory]
    [InlineData("UPDATE dbo.Orders SET Status = 'Pending';", "Updates every row of dbo.Orders")]
    [InlineData("DELETE FROM dbo.OrderLines;", "Deletes every row of dbo.OrderLines")]
    [InlineData("DELETE dbo.OrderLines;", "Deletes every row of dbo.OrderLines")]
    [InlineData("TRUNCATE TABLE dbo.AuditEntries;", "Empties dbo.AuditEntries")]
    public void Changing_every_row_is_high_risk(string sql, string message)
    {
        var f = Assert.Single(Check(sql));
        Assert.Equal(Risk.High, f.Risk);
        Assert.Contains(message, f.Message);
    }

    [Theory]
    [InlineData("UPDATE dbo.Orders SET Status = 'Cancelled' WHERE Status = 'Abandoned';")]
    [InlineData("DELETE FROM dbo.OrderLines WHERE OrderId = 7;")]
    [InlineData("UPDATE #Work SET Done = 1;")]
    [InlineData("DELETE FROM #Work;")]
    [InlineData("TRUNCATE TABLE #Work;")]
    [InlineData("DECLARE @t TABLE (Id int); UPDATE @t SET Id = 1; DELETE FROM @t;")]
    public void Filtered_changes_and_the_migrations_own_work_tables_are_not_reported(string sql)
    {
        Assert.Empty(Check(sql));
    }

    [Fact]
    public void When_only_a_join_limits_the_rows_it_is_medium_risk()
    {
        var f = Assert.Single(Check("UPDATE o SET o.Status = 'Late' FROM dbo.Orders AS o JOIN dbo.Late AS l ON l.OrderId = o.OrderId;"));

        Assert.Equal(Risk.Medium, f.Risk);
        Assert.Contains("only the join decides which rows change", f.Message);
    }

    [Fact]
    public void Top_without_a_where_is_medium_risk()
    {
        var f = Assert.Single(Check("DELETE TOP (1000) FROM dbo.AuditEntries;"));

        Assert.Equal(Risk.Medium, f.Risk);
        Assert.Contains("which rows go is not defined", f.Message);
    }

    [Fact]
    public void Filling_a_column_the_migration_just_added_is_medium_risk()
    {
        var f = Assert.Single(Check("""
            ALTER TABLE [Reservations] ADD [ExpiresAt] datetimeoffset NOT NULL DEFAULT '0001-01-01T00:00:00.0000000+00:00';
            UPDATE Reservations SET ExpiresAt = DATEADD(minute, 15, CreatedAt)
            """));

        Assert.Equal(Risk.Medium, f.Risk);
        Assert.Equal("Fills new column ExpiresAt on every row of Reservations.", f.Message);
    }

    [Theory]
    [InlineData("ALTER TABLE dbo.Orders ADD Channel varchar(20) NULL; UPDATE dbo.Orders SET Channel = 'web', Status = 'Pending';")]
    [InlineData("ALTER TABLE dbo.Customers ADD Channel varchar(20) NULL; UPDATE dbo.Orders SET Channel = 'web';")]
    public void Changing_any_existing_column_on_every_row_is_still_high_risk(string sql)
    {
        Assert.Equal(Risk.High, Assert.Single(Check(sql)).Risk);
    }
}
