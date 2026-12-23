using DotNet.Testcontainers.Builders;
using Microsoft.Data.SqlClient;
using Testcontainers.MsSql;

namespace DbPilot.Tests.Queries;

// The real sample shop from sample/, created in its own SQL Server container, with the read-only login
// and one run of the sample workload. Creating it takes a few minutes, so all its tests share it.
public sealed class SampleShopFixture : IAsyncLifetime
{
    private const string ReaderPassword = "Reader-Passw0rd-Only";

    private readonly MsSqlContainer container = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest").Build();

    public string ReaderConnectionString { get; private set; } = "";

    // For tests that check what DbPilot left unchanged. DbPilot itself only ever uses the reader.
    public string AdminConnectionString { get; private set; } = "";

    public async Task InitializeAsync()
    {
        await container.StartAsync();

        var sample = Path.Combine(RepositoryRoot(), "sample");
        foreach (var file in new[] { "create-shop.sql", "create-reader.sql", "workload.sql" })
        {
            await container.CopyAsync(await File.ReadAllBytesAsync(Path.Combine(sample, file)), "/sample/" + file);
        }

        var saPassword = new SqlConnectionStringBuilder(container.GetConnectionString()).Password;
        await Sqlcmd(saPassword, "/sample/create-shop.sql");
        await Sqlcmd(saPassword, "/sample/create-reader.sql", "-v", $"ReaderPassword={ReaderPassword}");
        await Sqlcmd(saPassword, "/sample/workload.sql");

        ReaderConnectionString = new SqlConnectionStringBuilder(container.GetConnectionString())
        {
            InitialCatalog = "ShopSample",
            UserID = "dbpilot_reader",
            Password = ReaderPassword,
        }.ConnectionString;
        AdminConnectionString = new SqlConnectionStringBuilder(container.GetConnectionString()) { InitialCatalog = "ShopSample" }.ConnectionString;
    }

    public Task DisposeAsync() => container.DisposeAsync().AsTask();

    // Runs a script with sqlcmd inside the container, the same way compose.yaml's seed step does.
    private async Task Sqlcmd(string saPassword, string script, params string[] extra)
    {
        string[] command = ["/opt/mssql-tools18/bin/sqlcmd", "-C", "-S", "localhost", "-U", "sa", "-P", saPassword, "-b", "-i", script, .. extra];
        var result = await container.ExecAsync(command);
        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException($"{script} failed: {result.Stdout} {result.Stderr}");
        }
    }

    internal static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "DbPilot.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Could not find the repository root.");
    }
}

[CollectionDefinition(Name)]
public sealed class SampleShopCollection : ICollectionFixture<SampleShopFixture>
{
    public const string Name = "Sample shop";
}
