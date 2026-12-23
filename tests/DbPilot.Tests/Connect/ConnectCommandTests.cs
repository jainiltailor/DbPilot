using System.CommandLine;

namespace DbPilot.Tests.Connect;

// dbpilot connect against a real SQL Server, run the way a user runs it.
[Collection(SqlServerCollection.Name)]
public class ConnectCommandTests(SqlServerFixture server)
{
    private static async Task<(int ExitCode, string Output)> Connect(string connectionString)
    {
        var output = new StringWriter();
        var exitCode = await Cli.Build(_ => null)
            .Parse(["connect", "--connection", connectionString])
            .InvokeAsync(new InvocationConfiguration { Output = output, Error = output });
        return (exitCode, output.ToString());
    }

    [Fact]
    public async Task A_read_only_login_is_ready()
    {
        var (exitCode, output) = await Connect(server.ConnectionString("reader"));

        Assert.Equal(0, exitCode);
        Assert.Contains("database Shop, as reader", output);
        Assert.Contains("The login cannot change data or schema.", output);
        Assert.Contains("Ready: DbPilot can analyse Shop.", output);
        Assert.DoesNotContain("WARNING", output);
    }

    [Fact]
    public async Task A_login_without_view_database_state_is_told_exactly_what_to_grant()
    {
        var (exitCode, output) = await Connect(server.ConnectionString("nostats"));

        Assert.Equal(1, exitCode);
        Assert.Contains("MISSING  Query statistics", output);
        Assert.Contains("USE [Shop]; GRANT VIEW DATABASE STATE TO [nostats_user];", output);
        Assert.Contains("Not ready: 1 check must be fixed", output);
    }

    [Fact]
    public async Task A_login_that_can_change_data_is_warned()
    {
        var (exitCode, output) = await Connect(server.ConnectionString("writer"));

        Assert.Equal(0, exitCode);
        Assert.Contains("WARNING  Read-only login", output);
        Assert.Contains("INSERT", output);
        Assert.Contains("DELETE", output);
    }

    [Fact]
    public async Task The_server_administrator_is_warned_too()
    {
        var (exitCode, output) = await Connect(server.ConnectionString("sa"));

        Assert.Equal(0, exitCode);
        Assert.Contains("(it has: sysadmin", output);
    }

    [Fact]
    public async Task A_database_without_query_store_is_warned_and_server_statistics_are_asked_for()
    {
        var (exitCode, output) = await Connect(server.ConnectionString("historyless", database: "NoHistory"));

        Assert.Equal(0, exitCode);
        Assert.Contains("ALTER DATABASE [NoHistory] SET QUERY_STORE = ON;", output);
        Assert.Contains("GRANT VIEW SERVER PERFORMANCE STATE TO [historyless];", output);
        Assert.Contains("Ready, with 2 warnings", output);
    }

    [Fact]
    public async Task A_wrong_password_is_explained_without_showing_it()
    {
        var (exitCode, output) = await Connect(server.ConnectionString("reader", password: "Wrong-Passw0rd-123"));

        Assert.Equal(1, exitCode);
        Assert.Contains("SQL Server refused the login reader.", output);
        Assert.DoesNotContain("Wrong-Passw0rd-123", output);
    }

    [Fact]
    public async Task A_database_that_does_not_exist_is_explained()
    {
        var (exitCode, output) = await Connect(server.ConnectionString("reader", database: "Missing"));

        Assert.Equal(1, exitCode);
        Assert.Contains("The database Missing does not exist, or the login reader has no access to it.", output);
    }

    [Fact]
    public async Task A_server_that_cannot_be_reached_is_explained()
    {
        var (exitCode, output) = await Connect("Server=127.0.0.1,1;Database=Shop;User Id=reader;Password=x;Connect Timeout=2;TrustServerCertificate=True");

        Assert.Equal(1, exitCode);
        Assert.Contains("Could not reach 127.0.0.1,1 within 2 seconds.", output);
    }

    [Fact]
    public async Task Localhost_that_cannot_be_reached_suggests_127_0_0_1()
    {
        var (exitCode, output) = await Connect("Server=localhost,1;Database=Shop;User Id=reader;Password=x;Connect Timeout=2;TrustServerCertificate=True");

        Assert.Equal(1, exitCode);
        Assert.Contains("try 127.0.0.1 instead of localhost", output);
    }

    [Fact]
    public async Task Queries_stops_with_the_fix_when_query_store_is_off()
    {
        var output = new StringWriter();
        var exitCode = await Cli.Build(_ => null)
            .Parse(["queries", "--connection", server.ConnectionString("historyless", database: "NoHistory")])
            .InvokeAsync(new InvocationConfiguration { Output = output, Error = output });

        Assert.Equal(1, exitCode);
        Assert.Contains("ALTER DATABASE [NoHistory] SET QUERY_STORE = ON;", output.ToString());
    }

    [Fact]
    public async Task Queries_stops_with_the_grant_when_the_login_cannot_read_statistics()
    {
        var output = new StringWriter();
        var exitCode = await Cli.Build(_ => null)
            .Parse(["queries", "--connection", server.ConnectionString("nostats")])
            .InvokeAsync(new InvocationConfiguration { Output = output, Error = output });

        Assert.Equal(1, exitCode);
        Assert.Contains("GRANT VIEW DATABASE STATE TO [nostats_user];", output.ToString());
    }
}
