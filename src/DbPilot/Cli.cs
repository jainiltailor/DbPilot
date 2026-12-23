using System.CommandLine;
using System.Reflection;
using DbPilot.Connect;

namespace DbPilot;

// The commands DbPilot offers. Each later task fills one in; until then it says which task will.
public static class Cli
{
    // environment is how commands read environment variables, so tests can supply their own.
    public static RootCommand Build(Func<string, string?>? environment = null)
    {
        var root = new RootCommand(
            "Finds a SQL Server database's slowest queries, explains why they are slow, proves fixes on a " +
            "throwaway copy and checks migrations for risk. DbPilot never changes the database it analyses.");

        root.Subcommands.Add(ConnectCommand.Build(environment ?? Environment.GetEnvironmentVariable));
        root.Subcommands.Add(Planned("queries", "List the slowest queries by duration, CPU or reads.", task: 3));

        var explainId = new Argument<string>("query-id") { Description = "The query id shown by dbpilot queries." };
        root.Subcommands.Add(Planned("explain", "Read a query's execution plan, name the cause and suggest a fix.", task: 5, explainId));

        var proveId = new Argument<string>("query-id") { Description = "The query id shown by dbpilot queries." };
        root.Subcommands.Add(Planned("prove", "Measure a suggested fix before and after, on a throwaway copy of the data.", task: 8, proveId));

        var path = new Argument<string>("path") { Description = "A migration .sql file, or a folder of them." };
        root.Subcommands.Add(Planned("migrations", "Check migration SQL for risky changes, with exit codes for CI.", task: 9, path));

        // The built-in --version reads the program that started it. Reading DbPilot's own assembly
        // gives the same answer when installed, and the right one when the tests run it.
        var version = typeof(Cli).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";
        root.Options.OfType<VersionOption>().Single().Action = new PrintVersion(version);

        return root;
    }

    private sealed class PrintVersion(string version) : System.CommandLine.Invocation.SynchronousCommandLineAction
    {
        public override int Invoke(ParseResult parseResult)
        {
            parseResult.InvocationConfiguration.Output.WriteLine(version);
            return 0;
        }
    }

    private static Command Planned(string name, string description, int task, params Argument[] arguments)
    {
        var command = new Command(name, description);
        foreach (var argument in arguments)
        {
            command.Arguments.Add(argument);
        }

        command.SetAction(parseResult =>
        {
            parseResult.InvocationConfiguration.Output.WriteLine($"dbpilot {name} is not built yet. It arrives in task {task}.");
            return 0;
        });
        return command;
    }
}
