using DbPilot.Migrations;

namespace DbPilot.Tests.Migrations;

public class MigrationRulesTests
{
    private static List<MigrationFinding> Check(string sql)
    {
        var (findings, errors) = MigrationChecker.Check(sql, "test.sql");
        Assert.Empty(errors);
        return findings;
    }

    private static MigrationFinding Single(string sql, string rule) => Assert.Single(Check(sql), f => f.Rule == rule);

    [Fact]
    public void A_dropped_table_is_high_risk()
    {
        var f = Single("DROP TABLE IF EXISTS dbo.OldInvoices;", "drop-table");
        Assert.Equal(Risk.High, f.Risk);
        Assert.Equal("dbo.OldInvoices", f.Object);
    }

    [Fact]
    public void A_dropped_column_is_high_risk_but_a_dropped_constraint_is_not_reported()
    {
        var f = Single("ALTER TABLE dbo.Customers DROP CONSTRAINT DF_City, COLUMN City;", "drop-column");
        Assert.Equal(Risk.High, f.Risk);
        Assert.Equal("dbo.Customers.City", f.Object);
        Assert.Empty(Check("ALTER TABLE dbo.Customers DROP CONSTRAINT DF_City;"));
    }

    [Fact]
    public void A_not_null_column_without_a_default_is_high_risk()
    {
        var f = Single("ALTER TABLE dbo.Orders ADD Channel varchar(20) NOT NULL;", "not-null-without-default");
        Assert.Equal(Risk.High, f.Risk);
        Assert.Equal("dbo.Orders.Channel", f.Object);
    }

    [Theory]
    [InlineData("ALTER TABLE dbo.Orders ADD IsGift bit NOT NULL DEFAULT 0;")]
    [InlineData("ALTER TABLE dbo.Orders ADD IsGift bit NOT NULL CONSTRAINT DF_Orders_IsGift DEFAULT 0;")]
    [InlineData("ALTER TABLE dbo.Orders ADD Note nvarchar(200) NULL;")]
    [InlineData("ALTER TABLE dbo.Orders ADD Note nvarchar(200);")]
    [InlineData("ALTER TABLE dbo.Orders ADD Doubled AS (Total * 2);")]
    [InlineData("CREATE TABLE dbo.Returns (Id int); ALTER TABLE dbo.Returns ADD Reason nvarchar(200) NOT NULL;")]
    public void Safe_new_columns_are_not_reported(string sql)
    {
        Assert.Empty(Check(sql));
    }

    [Fact]
    public void Renaming_a_column_or_table_is_high_risk_and_renaming_an_index_is_low()
    {
        var column = Single("EXEC sp_rename N'dbo.Orders.Total', N'OrderTotal', 'COLUMN';", "rename");
        Assert.Equal(Risk.High, column.Risk);
        Assert.Contains("Renames column dbo.Orders.Total to OrderTotal", column.Message);

        Assert.Equal(Risk.High, Single("EXEC sys.sp_rename 'dbo.Invoices', 'Bills';", "rename").Risk);
        Assert.Equal(Risk.Low, Single("EXECUTE sp_rename N'dbo.Orders.IX_Old', N'IX_New', N'INDEX';", "rename").Risk);
    }

    [Fact]
    public void An_offline_index_on_an_existing_table_is_medium_risk()
    {
        var f = Single("CREATE INDEX IX_Orders_Total ON dbo.Orders (Total);", "blocking-index-build");
        Assert.Equal(Risk.Medium, f.Risk);
        Assert.Contains("writes to the table wait", f.Message);

        var clustered = Single("CREATE CLUSTERED INDEX CX_Log ON dbo.Log (At);", "blocking-index-build");
        Assert.Contains("reads and writes of the table wait", clustered.Message);
    }

    [Theory]
    [InlineData("CREATE INDEX IX_Orders_Total ON dbo.Orders (Total) WITH (ONLINE = ON);")]
    [InlineData("CREATE TABLE dbo.Returns (Id int, OrderId int); CREATE INDEX IX_Returns_OrderId ON dbo.Returns (OrderId);")]
    [InlineData("CREATE TABLE [Returns] ([Id] int); CREATE INDEX [IX_Returns_Id] ON [dbo].[Returns] ([Id]);")]
    [InlineData("CREATE INDEX IX_Temp ON #Work (Id);")]
    [InlineData("ALTER INDEX IX_Orders_Total ON dbo.Orders REBUILD WITH (ONLINE = ON);")]
    [InlineData("ALTER INDEX IX_Orders_Total ON dbo.Orders REORGANIZE;")]
    public void Online_index_builds_and_indexes_on_new_tables_are_not_reported(string sql)
    {
        Assert.Empty(Check(sql));
    }

    [Fact]
    public void An_offline_rebuild_is_medium_risk()
    {
        Assert.Equal(Risk.Medium, Single("ALTER INDEX ALL ON dbo.Orders REBUILD;", "blocking-index-build").Risk);
    }

    [Fact]
    public void Each_finding_has_the_line_of_its_statement()
    {
        var findings = Check("-- line 1\nGO\nALTER TABLE dbo.Orders ADD Channel varchar(20) NOT NULL;\nGO\n\nDROP TABLE dbo.Old;");

        Assert.Equal([3, 6], findings.Select(f => f.Line));
        Assert.All(findings, f => Assert.Equal("test.sql", f.File));
    }

    [Fact]
    public void Sql_inside_exec_is_checked_too()
    {
        var f = Single("IF 1 = 1\nBEGIN\n    EXEC(N'DROP TABLE dbo.Old');\nEND;", "drop-table");
        Assert.Equal(3, f.Line);
    }

    [Fact]
    public void A_table_from_an_earlier_ef_core_migration_is_no_longer_new()
    {
        const string script = """
            CREATE TABLE [Reservations] ([Id] int NOT NULL, [CreatedAt] datetimeoffset NOT NULL);
            CREATE INDEX [IX_Reservations_Id] ON [Reservations] ([Id]);
            INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion]) VALUES (N'1_AddReservations', N'10.0.16');
            GO
            CREATE INDEX [IX_Reservations_CreatedAt] ON [Reservations] ([CreatedAt]);
            """;

        var f = Single(script, "blocking-index-build");
        Assert.Equal(5, f.Line);
    }

    [Fact]
    public void Sql_that_is_not_valid_t_sql_is_not_checked_and_says_where()
    {
        var (findings, errors) = MigrationChecker.Check("DROP TABLE dbo.Old;\nSELEC * FORM x;", "bad.sql");

        Assert.Empty(findings);
        var error = Assert.Single(errors);
        Assert.Equal("bad.sql", error.File);
        Assert.Equal(2, error.Line);
    }

    [Fact]
    public void A_folder_is_checked_with_the_folders_inside_it_in_name_order()
    {
        var root = Directory.CreateTempSubdirectory("dbpilot-migrations-");
        try
        {
            Directory.CreateDirectory(Path.Combine(root.FullName, "b"));
            File.WriteAllText(Path.Combine(root.FullName, "b", "2.sql"), "");
            File.WriteAllText(Path.Combine(root.FullName, "1.sql"), "");
            File.WriteAllText(Path.Combine(root.FullName, "notes.txt"), "");

            var names = MigrationChecker.Files(root.FullName).Select(f => Path.GetRelativePath(root.FullName, f.FullName).Replace('\\', '/'));

            Assert.Equal(["1.sql", "b/2.sql"], names);
            Assert.Throws<FileNotFoundException>(() => MigrationChecker.Files(Path.Combine(root.FullName, "missing")));
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }
}
