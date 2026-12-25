using System.CommandLine;
using System.Reflection;
using DbPilot.Connect;
using DbPilot.Migrations;
using DbPilot.Plans;
using DbPilot.Prove;
using DbPilot.Queries;

namespace DbPilot;

// The commands DbPilot offers.
public static class Cli
{
    // environment is how commands read environment variables, so tests can supply their own.
    public static RootCommand Build(Func<string, string?>? environment = null)
    {
        environment ??= Environment.GetEnvironmentVariable;
        var root = new RootCommand(
            "Finds a SQL Server database's slowest queries, explains why they are slow, proves fixes on a " +
            "throwaway copy and checks migrations for risk. DbPilot never changes the database it analyses.");

        root.Subcommands.Add(ConnectCommand.Build(environment));
        root.Subcommands.Add(QueriesCommand.Build(environment));

        root.Subcommands.Add(ExplainCommand.Build(environment));

        root.Subcommands.Add(ProveCommand.Build(environment));

        root.Subcommands.Add(MigrationsCommand.Build());

        // The built-in --version reads the program that started it. Reading DbPilot's own assembly
        // gives the same answer when installed, and the right one when the tests run it.
        var version = typeof(Cli).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";
        root.Options.OfType<VersionOption>().Single().Action = new PrintVersion(version);

        return root;
    }

    // A mistake on the command line, such as an unknown option, exits with 2, the same as "could not check",
    // so CI can tell it apart from a migration that blocks a merge (1).
    public static int ExitCode(ParseResult parseResult, int exitCode) => parseResult.Errors.Count > 0 ? 2 : exitCode;

    private sealed class PrintVersion(string version) : System.CommandLine.Invocation.SynchronousCommandLineAction
    {
        public override int Invoke(ParseResult parseResult)
        {
            parseResult.InvocationConfiguration.Output.WriteLine(version);
            return 0;
        }
    }
}
