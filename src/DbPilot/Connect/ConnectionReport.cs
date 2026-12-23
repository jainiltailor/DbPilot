namespace DbPilot.Connect;

internal enum CheckStatus { Ok, Warning, Missing }

internal sealed record CheckResult(string Name, CheckStatus Status, string Detail);

// Turns what DbPilot learned into checks. A Missing check stops DbPilot from working; a Warning does not.
internal static class ConnectionReport
{
    // Query Store arrived in SQL Server 2016, which is version 13.
    public const int OldestSupportedVersion = 13;

    public static IReadOnlyList<CheckResult> Evaluate(ServerFacts facts)
    {
        var checks = new List<CheckResult>();

        checks.Add(facts.IsAzureSqlDatabase || facts.MajorVersion >= OldestSupportedVersion
            ? new("SQL Server version", CheckStatus.Ok, $"{facts.ProductVersion}, {facts.Edition}.")
            : new("SQL Server version", CheckStatus.Missing, PermissionMessages.VersionTooOld(facts)));

        checks.Add(facts.CanViewDatabaseState
            ? new("Query statistics", CheckStatus.Ok, $"The login can read query statistics in {facts.DatabaseName}.")
            : new("Query statistics", CheckStatus.Missing, PermissionMessages.MissingViewDatabaseState(facts)));

        var queryStoreOn = facts.QueryStoreState is "READ_WRITE" or "READ_ONLY";
        if (!facts.CanViewDatabaseState)
        {
            checks.Add(new("Query Store", CheckStatus.Warning, "Not checked, because the login cannot read query statistics yet."));
        }
        else if (queryStoreOn)
        {
            checks.Add(new("Query Store", CheckStatus.Ok, $"On ({facts.QueryStoreState}), so DbPilot can see each query's history."));
        }
        else
        {
            checks.Add(new("Query Store", CheckStatus.Warning, PermissionMessages.QueryStoreOff(facts)));
        }

        // Only needed for the fallback when Query Store is off, and not available on Azure SQL Database.
        if (!facts.IsAzureSqlDatabase)
        {
            if (facts.CanViewServerState)
            {
                checks.Add(new("Server statistics", CheckStatus.Ok, "The login can read server-wide query statistics."));
            }
            else if (queryStoreOn)
            {
                checks.Add(new("Server statistics", CheckStatus.Ok, "Not granted, and not needed while Query Store is on."));
            }
            else
            {
                checks.Add(new("Server statistics", CheckStatus.Warning, PermissionMessages.MissingViewServerState(facts)));
            }
        }

        var writes = facts.IsSysadmin ? ["sysadmin", .. facts.WritePermissions] : facts.WritePermissions.ToList();
        checks.Add(writes.Count == 0
            ? new("Read-only login", CheckStatus.Ok, "The login cannot change data or schema.")
            : new("Read-only login", CheckStatus.Warning, PermissionMessages.LoginCanWrite(facts, writes)));

        return checks;
    }
}
