using DbPilot.Connect;

namespace DbPilot.Tests.Connect;

public class ConnectionReportTests
{
    private static readonly ServerFacts ReadOnlyLogin = new()
    {
        ProductVersion = "16.0.4255.2",
        Edition = "Developer Edition (64-bit)",
        EngineEdition = 3,
        DatabaseName = "Shop",
        LoginName = "dbpilot_reader",
        DatabaseUser = "reader_user",
        CanViewDatabaseState = true,
        CanViewServerState = false,
        IsSysadmin = false,
        WritePermissions = [],
        QueryStoreState = "READ_WRITE",
    };

    private static CheckResult Check(ServerFacts facts, string name) =>
        ConnectionReport.Evaluate(facts).Single(c => c.Name == name);

    [Fact]
    public void A_read_only_login_with_query_store_on_passes_every_check()
    {
        Assert.All(ConnectionReport.Evaluate(ReadOnlyLogin), c => Assert.Equal(CheckStatus.Ok, c.Status));
    }

    [Fact]
    public void Missing_view_database_state_stops_dbpilot_and_gives_the_exact_grant()
    {
        var check = Check(ReadOnlyLogin with { CanViewDatabaseState = false }, "Query statistics");

        Assert.Equal(CheckStatus.Missing, check.Status);
        // Granted to the database user, which can have a different name from the login.
        Assert.Contains("USE [Shop]; GRANT VIEW DATABASE STATE TO [reader_user];", check.Detail);
        Assert.Contains("does not let the login read or change any table", check.Detail);
    }

    [Fact]
    public void Names_are_bracketed_so_the_statement_can_be_pasted()
    {
        var check = Check(ReadOnlyLogin with { CanViewDatabaseState = false, DatabaseName = "Shop]Live", DatabaseUser = "odd user" }, "Query statistics");

        Assert.Contains("USE [Shop]]Live]; GRANT VIEW DATABASE STATE TO [odd user];", check.Detail);
    }

    [Fact]
    public void Query_store_off_is_a_warning_with_the_statement_to_turn_it_on()
    {
        var check = Check(ReadOnlyLogin with { QueryStoreState = "OFF", CanViewServerState = true }, "Query Store");

        Assert.Equal(CheckStatus.Warning, check.Status);
        Assert.Contains("ALTER DATABASE [Shop] SET QUERY_STORE = ON;", check.Detail);
    }

    [Fact]
    public void Server_statistics_are_only_asked_for_when_query_store_is_off()
    {
        Assert.Equal(CheckStatus.Ok, Check(ReadOnlyLogin, "Server statistics").Status);

        var check = Check(ReadOnlyLogin with { QueryStoreState = "OFF" }, "Server statistics");
        Assert.Equal(CheckStatus.Warning, check.Status);
        Assert.Contains("USE [master]; GRANT VIEW SERVER PERFORMANCE STATE TO [dbpilot_reader];", check.Detail);
    }

    [Fact]
    public void Before_sql_server_2022_the_older_server_permission_is_named()
    {
        var check = Check(ReadOnlyLogin with { QueryStoreState = "OFF", ProductVersion = "15.0.4355.3" }, "Server statistics");

        Assert.Contains("GRANT VIEW SERVER STATE TO [dbpilot_reader];", check.Detail);
    }

    [Fact]
    public void Azure_sql_database_has_no_server_permission_check()
    {
        var checks = ConnectionReport.Evaluate(ReadOnlyLogin with { EngineEdition = 5, QueryStoreState = "OFF" });

        Assert.DoesNotContain(checks, c => c.Name == "Server statistics");
    }

    [Fact]
    public void A_login_that_can_write_is_warned_and_told_what_it_can_do()
    {
        var check = Check(ReadOnlyLogin with { IsSysadmin = true, WritePermissions = ["INSERT", "CONTROL"] }, "Read-only login");

        Assert.Equal(CheckStatus.Warning, check.Status);
        Assert.Contains("(it has: sysadmin, INSERT, CONTROL)", check.Detail);
    }

    [Fact]
    public void Sql_server_2014_is_too_old_for_query_store()
    {
        var check = Check(ReadOnlyLogin with { ProductVersion = "12.0.6024.0" }, "SQL Server version");

        Assert.Equal(CheckStatus.Missing, check.Status);
        Assert.Contains("SQL Server 2016 or later", check.Detail);
    }
}
