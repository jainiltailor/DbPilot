namespace DbPilot.Connect;

// JK's part: what DbPilot says when something it needs is missing. Each message says what is
// missing, why DbPilot needs it, what it does not allow, and the exact statement that fixes it.
internal static class PermissionMessages
{
    public static string MissingViewDatabaseState(ServerFacts facts) =>
        $"The login {facts.LoginName} cannot read query statistics in {facts.DatabaseName}. " +
        "DbPilot needs the VIEW DATABASE STATE permission to read Query Store, where SQL Server records how each query performed. " +
        "It does not let the login read or change any table. " +
        $"Ask a database owner to run: USE {Quote(facts.DatabaseName)}; GRANT VIEW DATABASE STATE TO {Quote(facts.DatabaseUser)};";

    public static string MissingViewServerState(ServerFacts facts) =>
        $"Query Store is off, and the login {facts.LoginName} cannot read server-wide query statistics either, so DbPilot cannot see any slow queries. " +
        $"The {facts.ServerStatePermission} permission lets it read them; it does not let the login read or change any table. " +
        $"Either turn on Query Store, or ask a server administrator to run: USE [master]; GRANT {facts.ServerStatePermission} TO {Quote(facts.LoginName)};";

    public static string QueryStoreOff(ServerFacts facts) =>
        $"Query Store is {(facts.QueryStoreState ?? "OFF").ToLowerInvariant()} in {facts.DatabaseName}, so SQL Server is not recording query history there. " +
        "DbPilot finds slow queries much more reliably with it on, and it is on by default from SQL Server 2022. " +
        $"A database owner can turn it on with: ALTER DATABASE {Quote(facts.DatabaseName)} SET QUERY_STORE = ON;";

    public static string VersionTooOld(ServerFacts facts) =>
        $"This server runs SQL Server {facts.ProductVersion}. DbPilot needs SQL Server 2016 or later, because it reads Query Store, which older versions do not have.";

    public static string LoginCanWrite(ServerFacts facts, IReadOnlyList<string> writes) =>
        $"The login {facts.LoginName} can change {facts.DatabaseName} (it has: {string.Join(", ", writes)}). " +
        "DbPilot only reads, but use a login that can only read, so that a mistake can never change anything. " +
        "docs/READ_ONLY_LOGIN.md shows how to create one.";

    // Brackets a SQL Server name, the same way QUOTENAME does, so the statement can be pasted as it is.
    internal static string Quote(string name) => "[" + name.Replace("]", "]]") + "]";
}
