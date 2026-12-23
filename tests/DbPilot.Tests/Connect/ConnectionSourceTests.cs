using DbPilot.Connect;
using Microsoft.Data.SqlClient;

namespace DbPilot.Tests.Connect;

public class ConnectionSourceTests
{
    private const string Good = "Server=db.example.com,1433;Database=Shop;User Id=reader;Password=Secret123;TrustServerCertificate=True";

    private static ConnectionResult Resolve(string? option, string? fromEnvironment = null) =>
        ConnectionSource.Resolve(option, name => name == ConnectionSource.EnvironmentVariable ? fromEnvironment : null);

    [Fact]
    public void With_no_connection_string_it_says_how_to_give_one()
    {
        var result = Resolve(null);

        Assert.Null(result.Builder);
        Assert.Contains("DBPILOT_CONNECTION", result.Error);
        Assert.Contains("--connection", result.Error);
    }

    [Fact]
    public void The_environment_variable_is_used_when_there_is_no_option()
    {
        Assert.Equal("Shop", Resolve(null, Good).Builder!.InitialCatalog);
    }

    [Fact]
    public void The_option_wins_over_the_environment_variable()
    {
        var result = Resolve(Good.Replace("Database=Shop", "Database=Other"), Good);

        Assert.Equal("Other", result.Builder!.InitialCatalog);
    }

    [Fact]
    public void A_connection_string_without_a_database_is_refused()
    {
        var result = Resolve("Server=db.example.com;User Id=reader;Password=Secret123");

        Assert.Null(result.Builder);
        Assert.Contains("Database=", result.Error);
    }

    [Fact]
    public void A_connection_string_that_cannot_be_read_is_refused_clearly()
    {
        var result = Resolve("Servr=db.example.com;Database=Shop");

        Assert.Null(result.Builder);
        Assert.StartsWith("The connection string could not be read", result.Error);
    }

    [Fact]
    public void DbPilot_names_itself_and_asks_for_read_only_access()
    {
        var builder = Resolve(Good).Builder!;

        Assert.Equal("DbPilot", builder.ApplicationName);
        Assert.Equal(ApplicationIntent.ReadOnly, builder.ApplicationIntent);
    }

    [Fact]
    public void Describing_the_connection_never_shows_the_password()
    {
        var description = ConnectionSource.Describe(Resolve(Good).Builder!);

        Assert.Equal("db.example.com,1433, database Shop, as reader", description);
        Assert.DoesNotContain("Secret123", description);
    }
}
