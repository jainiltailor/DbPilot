using System.Security.Cryptography;
using DotNet.Testcontainers.Builders;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Data.SqlClient;
using Testcontainers.MsSql;

namespace DbPilot.Prove;

// A SQL Server in a Docker container that DbPilot creates, loads with a copy of the data, and removes afterwards.
// It is the only place DbPilot ever writes.
internal sealed class ThrowawayCopy : IAsyncDisposable
{
    private readonly MsSqlContainer container;

    private ThrowawayCopy(MsSqlContainer container, string database)
    {
        this.container = container;
        ConnectionString = new SqlConnectionStringBuilder(container.GetConnectionString())
        {
            InitialCatalog = database,
            ApplicationName = "DbPilot (throwaway copy)",
        }.ConnectionString;
    }

    public string ConnectionString { get; }

    public static async Task<ThrowawayCopy> CreateAsync(string image, string database, FileInfo? script, FileInfo? backup, TextWriter progress, CancellationToken cancellationToken)
    {
        // A new random password for each copy, and Testcontainers' own log kept out of DbPilot's output.
        var container = new MsSqlBuilder(image)
            .WithPassword("Dp1-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(16)))
            .WithLabel("dbpilot", "throwaway-copy")
            .WithLogger(NullLogger.Instance)
            .Build();
        try
        {
            progress.WriteLine($"Starting a throwaway SQL Server ({image}) in Docker...");
            await container.StartAsync(cancellationToken);

            if (script is not null)
            {
                progress.WriteLine($"Building the copy from {script.Name}...");
                await container.CopyAsync(script, "/dbpilot/");
                await Sqlcmd(container, "/dbpilot/" + script.Name, cancellationToken);
            }
            else if (backup is not null)
            {
                progress.WriteLine($"Restoring the copy from {backup.Name}...");
                await container.CopyAsync(backup, "/dbpilot/");
                await RestoreAsync(container, "/dbpilot/" + backup.Name, database, cancellationToken);
            }

            var copy = new ThrowawayCopy(container, database);
            await using var sql = new SqlConnection(copy.ConnectionString);
            await sql.OpenAsync(cancellationToken);
            return copy;
        }
        catch
        {
            await container.DisposeAsync();
            throw;
        }
    }

    public ValueTask DisposeAsync() => container.DisposeAsync();

    private static async Task Sqlcmd(MsSqlContainer container, string path, CancellationToken cancellationToken)
    {
        var password = new SqlConnectionStringBuilder(container.GetConnectionString()).Password;
        var result = await container.ExecAsync(["/opt/mssql-tools18/bin/sqlcmd", "-C", "-S", "localhost", "-U", "sa", "-P", password, "-b", "-i", path], cancellationToken);
        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException($"The script failed in the copy: {(result.Stdout + " " + result.Stderr).Trim()}");
        }
    }

    // Restores the backup under the analysed database's name, moving its files into the container's data folder.
    private static async Task RestoreAsync(MsSqlContainer container, string path, string database, CancellationToken cancellationToken)
    {
        await using var sql = new SqlConnection(container.GetConnectionString());
        await sql.OpenAsync(cancellationToken);

        var files = new List<(string Logical, string Type)>();
        await using (var list = new SqlCommand("RESTORE FILELISTONLY FROM DISK = @Path;", sql))
        {
            list.Parameters.AddWithValue("@Path", path);
            await using var reader = await list.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                files.Add(((string)reader["LogicalName"], (string)reader["Type"]));
            }
        }

        await using var restore = new SqlCommand(RestoreSql(database, files), sql) { CommandTimeout = 0 };
        restore.Parameters.AddWithValue("@Path", path);
        await restore.ExecuteNonQueryAsync(cancellationToken);
    }

    internal static string RestoreSql(string database, IReadOnlyList<(string Logical, string Type)> files)
    {
        var moves = files.Select((f, i) =>
            $"MOVE N'{f.Logical.Replace("'", "''")}' TO N'/var/opt/mssql/data/dbpilot_{i}{(f.Type == "L" ? ".ldf" : ".mdf")}'");
        return $"RESTORE DATABASE [{database.Replace("]", "]]")}] FROM DISK = @Path WITH {string.Join(", ", moves)}, REPLACE, RECOVERY;";
    }

    // True when the exception says Docker could not be reached.
    public static bool IsDockerMissing(Exception e) => e is DockerUnavailableException || e.InnerException is DockerUnavailableException;
}
