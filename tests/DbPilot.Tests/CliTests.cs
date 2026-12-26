using System.CommandLine;

namespace DbPilot.Tests;

public class CliTests
{
    private static (int ExitCode, string Output) Run(params string[] args)
    {
        var output = new StringWriter();
        var exitCode = Cli.Build().Parse(args).Invoke(new InvocationConfiguration { Output = output, Error = output });
        return (exitCode, output.ToString());
    }

    [Fact]
    public void Version_prints_the_package_version()
    {
        var (exitCode, output) = Run("--version");

        // The version is set in one place, the project file, and --version must report exactly that.
        var project = System.Xml.Linq.XDocument.Load(Path.Combine(Queries.SampleShopFixture.RepositoryRoot(), "src", "DbPilot", "DbPilot.csproj"));
        var version = project.Descendants("Version").Single().Value;

        Assert.Equal(0, exitCode);
        Assert.Equal(version, output.Trim());
    }

    [Fact]
    public void Help_lists_every_command()
    {
        var (exitCode, output) = Run("--help");

        Assert.Equal(0, exitCode);
        foreach (var command in new[] { "connect", "queries", "explain", "prove", "migrations" })
        {
            Assert.Contains(command, output);
        }
    }

    [Fact]
    public void The_command_names_are_exactly_these()
    {
        var names = Cli.Build().Subcommands.Select(c => c.Name);

        Assert.Equal(["connect", "queries", "explain", "prove", "migrations"], names);
    }

    [Theory]
    [InlineData("explain")]
    [InlineData("prove")]
    [InlineData("migrations")]
    public void Commands_that_need_a_target_refuse_to_run_without_one(string command)
    {
        var (exitCode, output) = Run(command);

        Assert.NotEqual(0, exitCode);
        Assert.Contains("Required argument", output);
        Assert.Contains("missing", output);
    }

    [Fact]
    public void An_unknown_command_is_refused()
    {
        var (exitCode, _) = Run("delete-everything");

        Assert.NotEqual(0, exitCode);
    }
}
