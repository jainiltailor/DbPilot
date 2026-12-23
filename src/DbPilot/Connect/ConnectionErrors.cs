using Microsoft.Data.SqlClient;

namespace DbPilot.Connect;

// Plain explanations for the connection errors people hit most. None of them repeat the password.
internal static class ConnectionErrors
{
    public static string Explain(SqlException e, SqlConnectionStringBuilder builder) => e.Number switch
    {
        18456 => $"SQL Server refused the login {Login(builder)}. Check the user name and password, and that the server allows SQL Server logins.",
        4060 => $"The database {builder.InitialCatalog} does not exist, or the login {Login(builder)} has no access to it.",
        // Network errors: the server name or port is wrong, or SQL Server is not running.
        -2 or -1 or 2 or 53 or 258 or 1225 or 10060 or 10061 or 11001 =>
            $"Could not reach {builder.DataSource} within {builder.ConnectTimeout} seconds. Check the server name and port, and that SQL Server is running." +
            LocalhostHint(builder),
        _ => $"SQL Server error {e.Number}: {e.Message}",
    };

    // On Windows, localhost can mean the IPv6 address ::1, and SqlClient keeps trying it when SQL Server
    // only listens on IPv4, as a Docker container published on 127.0.0.1 does.
    private static string LocalhostHint(SqlConnectionStringBuilder builder) =>
        builder.DataSource.Replace("tcp:", "", StringComparison.OrdinalIgnoreCase).StartsWith("localhost", StringComparison.OrdinalIgnoreCase)
            ? " If SQL Server runs in Docker, try 127.0.0.1 instead of localhost."
            : "";

    private static string Login(SqlConnectionStringBuilder builder) =>
        string.IsNullOrEmpty(builder.UserID) ? "(Windows or Entra login)" : builder.UserID;
}
