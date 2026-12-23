using Dapper;
using Microsoft.Data.SqlClient;

namespace DbPilot.Connect;

// What DbPilot learns about the server, database and login, read in one query that changes nothing.
internal sealed record ServerFacts
{
    public required string ProductVersion { get; init; }
    public required string Edition { get; init; }
    public required int EngineEdition { get; init; }
    public required string DatabaseName { get; init; }
    public required string LoginName { get; init; }
    public required string DatabaseUser { get; init; }
    public required bool CanViewDatabaseState { get; init; }
    public required bool CanViewServerState { get; init; }
    public required bool IsSysadmin { get; init; }
    public required IReadOnlyList<string> WritePermissions { get; init; }
    public string? QueryStoreState { get; init; }

    // Azure SQL Database has no server-level permissions; everything is granted in the database.
    public bool IsAzureSqlDatabase => EngineEdition == 5;

    public int MajorVersion => int.TryParse(ProductVersion.Split('.')[0], out var major) ? major : 0;

    // SQL Server 2022 (version 16) has a narrower permission for performance views.
    public string ServerStatePermission => MajorVersion >= 16 ? "VIEW SERVER PERFORMANCE STATE" : "VIEW SERVER STATE";

    // Permissions that would let the login change data or schema. DbPilot needs none of them.
    public static readonly string[] WritePermissionNames = ["INSERT", "UPDATE", "DELETE", "ALTER", "CREATE TABLE", "CONTROL"];

    // The tags let dbpilot queries leave DbPilot's own queries out of its results. Each statement has its own,
    // because Query Store records every statement of a batch separately, with only that statement's text.
    private const string Sql = """
        SELECT /* DbPilot: server facts */
            CAST(SERVERPROPERTY('ProductVersion') AS nvarchar(50)) AS ProductVersion,
            CAST(SERVERPROPERTY('Edition') AS nvarchar(100)) AS Edition,
            CAST(SERVERPROPERTY('EngineEdition') AS int) AS EngineEdition,
            DB_NAME() AS DatabaseName,
            SUSER_SNAME() AS LoginName,
            USER_NAME() AS DatabaseUser,
            ISNULL(HAS_PERMS_BY_NAME(DB_NAME(), 'DATABASE', 'VIEW DATABASE STATE'), 0) AS CanViewDatabaseState,
            ISNULL(HAS_PERMS_BY_NAME(NULL, NULL, 'VIEW SERVER STATE'), 0) AS ViewServerState,
            ISNULL(HAS_PERMS_BY_NAME(NULL, NULL, 'VIEW SERVER PERFORMANCE STATE'), 0) AS ViewServerPerformanceState,
            ISNULL(IS_SRVROLEMEMBER('sysadmin'), 0) AS IsSysadmin,
            (SELECT actual_state_desc FROM sys.database_query_store_options) AS QueryStoreState;

        SELECT /* DbPilot: write permissions */ p.Name
        FROM (VALUES ('INSERT'), ('UPDATE'), ('DELETE'), ('ALTER'), ('CREATE TABLE'), ('CONTROL')) AS p (Name)
        WHERE HAS_PERMS_BY_NAME(DB_NAME(), 'DATABASE', p.Name) = 1;
        """;

    public static async Task<ServerFacts> ReadAsync(SqlConnection connection, CancellationToken cancellationToken)
    {
        using var results = await connection.QueryMultipleAsync(new CommandDefinition(Sql, cancellationToken: cancellationToken));
        var row = await results.ReadSingleAsync<Row>();
        var writes = (await results.ReadAsync<string>()).ToList();

        var major = int.TryParse(row.ProductVersion.Split('.')[0], out var m) ? m : 0;
        return new ServerFacts
        {
            ProductVersion = row.ProductVersion,
            Edition = row.Edition,
            EngineEdition = row.EngineEdition,
            DatabaseName = row.DatabaseName,
            LoginName = row.LoginName,
            DatabaseUser = row.DatabaseUser,
            CanViewDatabaseState = row.CanViewDatabaseState == 1,
            // VIEW SERVER STATE includes the performance permission, so either is enough.
            CanViewServerState = row.ViewServerState == 1 || (major >= 16 && row.ViewServerPerformanceState == 1),
            IsSysadmin = row.IsSysadmin == 1,
            WritePermissions = writes,
            QueryStoreState = row.QueryStoreState,
        };
    }

    private sealed record Row(
        string ProductVersion, string Edition, int EngineEdition, string DatabaseName, string LoginName, string DatabaseUser,
        int CanViewDatabaseState, int ViewServerState, int ViewServerPerformanceState, int IsSysadmin, string? QueryStoreState);
}
