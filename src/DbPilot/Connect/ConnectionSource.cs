using Microsoft.Data.SqlClient;

namespace DbPilot.Connect;

// Where the connection string comes from, and the settings DbPilot always adds to it.
internal static class ConnectionSource
{
    public const string EnvironmentVariable = "DBPILOT_CONNECTION";

    // The --connection option wins; otherwise the environment variable, which keeps the password
    // out of the shell's command history.
    public static ConnectionResult Resolve(string? option, Func<string, string?> environment)
    {
        var text = string.IsNullOrWhiteSpace(option) ? environment(EnvironmentVariable) : option;
        if (string.IsNullOrWhiteSpace(text))
        {
            return ConnectionResult.Failed(
                $"No connection string. Set the {EnvironmentVariable} environment variable, or pass --connection.");
        }

        SqlConnectionStringBuilder builder;
        try
        {
            builder = new SqlConnectionStringBuilder(text);
        }
        catch (Exception e) when (e is ArgumentException or FormatException or KeyNotFoundException)
        {
            return ConnectionResult.Failed($"The connection string could not be read: {e.Message}");
        }

        if (string.IsNullOrWhiteSpace(builder.InitialCatalog))
        {
            return ConnectionResult.Failed(
                "The connection string does not name a database. Add Database=YourDatabase, because DbPilot analyses one database at a time.");
        }

        // Shows up in SQL Server's own views, so a DBA can see what is connected.
        builder.ApplicationName = "DbPilot";
        // Asks for a read-only replica where the server has one. It is not the safety guarantee:
        // that comes from DbPilot only reading, and from using a read-only login.
        builder.ApplicationIntent = ApplicationIntent.ReadOnly;
        builder.CommandTimeout = 30;

        return ConnectionResult.Succeeded(builder);
    }

    // Says where DbPilot is connecting without ever showing the password.
    public static string Describe(SqlConnectionStringBuilder builder)
    {
        var login = builder.IntegratedSecurity ? "Windows login"
            : builder.Authentication != SqlAuthenticationMethod.NotSpecified ? builder.Authentication.ToString()
            : string.IsNullOrEmpty(builder.UserID) ? "default login"
            : builder.UserID;
        return $"{builder.DataSource}, database {builder.InitialCatalog}, as {login}";
    }
}

internal sealed record ConnectionResult(SqlConnectionStringBuilder? Builder, string? Error)
{
    public static ConnectionResult Succeeded(SqlConnectionStringBuilder builder) => new(builder, null);

    public static ConnectionResult Failed(string error) => new(null, error);
}
