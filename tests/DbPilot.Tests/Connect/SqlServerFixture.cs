using Microsoft.Data.SqlClient;
using Testcontainers.MsSql;

namespace DbPilot.Tests.Connect;

// One real SQL Server in Docker for the connection tests, with logins that have different permissions.
// Needs Docker to be running. The container is removed when the tests finish.
public sealed class SqlServerFixture : IAsyncLifetime
{
    public const string Password = "Test-Passw0rd-Only";

    // The same image compose.yaml uses.
    private readonly MsSqlContainer container = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest").Build();

    public async Task InitializeAsync()
    {
        await container.StartAsync();

        await using var sql = new SqlConnection(container.GetConnectionString());
        await sql.OpenAsync();
        foreach (var statement in Setup)
        {
            await using var command = new SqlCommand(statement, sql);
            await command.ExecuteNonQueryAsync();
        }
    }

    public Task DisposeAsync() => container.DisposeAsync().AsTask();

    // A connection string for one of the logins below. sa is the server administrator.
    public string ConnectionString(string login, string database = "Shop", string? password = null)
    {
        var builder = new SqlConnectionStringBuilder(container.GetConnectionString())
        {
            InitialCatalog = database,
            UserID = login,
            Password = password ?? (login == "sa" ? new SqlConnectionStringBuilder(container.GetConnectionString()).Password : Password),
        };
        return builder.ConnectionString;
    }

    private static readonly string[] Setup =
    [
        "CREATE DATABASE Shop",
        "ALTER DATABASE Shop SET QUERY_STORE = ON (OPERATION_MODE = READ_WRITE)",
        "CREATE DATABASE NoHistory",
        "ALTER DATABASE NoHistory SET QUERY_STORE = OFF",
        // reader: what docs/READ_ONLY_LOGIN.md sets up.
        $"CREATE LOGIN reader WITH PASSWORD = '{Password}'",
        "GRANT VIEW SERVER PERFORMANCE STATE TO reader",
        "USE Shop; CREATE USER reader FOR LOGIN reader; GRANT VIEW DATABASE STATE TO reader",
        // nostats: can connect to Shop and nothing more. Its user has a different name from the login.
        $"CREATE LOGIN nostats WITH PASSWORD = '{Password}'",
        "USE Shop; CREATE USER nostats_user FOR LOGIN nostats",
        // writer: can read statistics, but can also change data.
        $"CREATE LOGIN writer WITH PASSWORD = '{Password}'",
        "USE Shop; CREATE USER writer FOR LOGIN writer; GRANT VIEW DATABASE STATE TO writer; ALTER ROLE db_datawriter ADD MEMBER writer",
        // historyless: reads a database without Query Store and has no server permission.
        $"CREATE LOGIN historyless WITH PASSWORD = '{Password}'",
        "USE NoHistory; CREATE USER historyless FOR LOGIN historyless; GRANT VIEW DATABASE STATE TO historyless",
    ];
}

[CollectionDefinition(Name)]
public sealed class SqlServerCollection : ICollectionFixture<SqlServerFixture>
{
    public const string Name = "SQL Server";
}
