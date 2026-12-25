using System.CommandLine;
using DbPilot.Reports;

namespace DbPilot.Migrations;

internal enum MigrationFormat { Table, Json, Markdown, GitHub }

// dbpilot migrations <path>: checks migration SQL for risky changes. It reads the files only, and connects to nothing.
// Exit codes: 0 passed, 1 a change blocks the merge, 2 a file or path could not be checked.
internal static class MigrationsCommand
{
    public static Command Build()
    {
        var path = new Argument<string>("path") { Description = "A migration .sql file, or a folder of them (folders inside it are checked too)." };
        var format = new Option<MigrationFormat>("--format", "-f")
        {
            Description = "How to show the results: table (the default), json, markdown, or github for annotations in GitHub Actions.",
            DefaultValueFactory = _ => MigrationFormat.Table,
        };
        var failOn = new Option<FailOn>("--fail-on")
        {
            Description = "The lowest risk that fails the check with exit code 1: high (the default), medium, low or none.",
            DefaultValueFactory = _ => BlockingPolicy.Default,
        };
        var outputFile = new Option<FileInfo?>("--output", "-o") { Description = "Write the report to this file instead of the console." };

        var command = new Command("migrations",
            "Check migration SQL for risky changes, such as dropped columns, renames and changes with no WHERE. " +
            "Exit codes: 0 passed, 1 a change blocks the merge, 2 a file could not be checked.")
        {
            path, format, failOn, outputFile,
        };

        command.SetAction((parseResult, cancellationToken) => RunAsync(
            parseResult.GetValue(path)!, parseResult.GetValue(format), parseResult.GetValue(failOn), parseResult.GetValue(outputFile),
            parseResult.InvocationConfiguration.Output, parseResult.InvocationConfiguration.Error, cancellationToken));
        return command;
    }

    private static async Task<int> RunAsync(
        string path, MigrationFormat format, FailOn failOn, FileInfo? outputFile, TextWriter output, TextWriter error,
        CancellationToken cancellationToken)
    {
        List<FileInfo> files;
        try
        {
            files = MigrationChecker.Files(path);
        }
        catch (FileNotFoundException e)
        {
            await error.WriteLineAsync(e.Message);
            return 2;
        }

        if (files.Count == 0)
        {
            await error.WriteLineAsync($"No .sql files were found in {path}.");
            return 2;
        }

        // Paths are shown from the folder that was given, so a report reads the same on any machine.
        var root = Directory.Exists(path) ? Path.GetFullPath(path) : Path.GetDirectoryName(Path.GetFullPath(path))!;
        var findings = new List<MigrationFinding>();
        var errors = new List<MigrationParseError>();
        foreach (var file in files)
        {
            var name = Path.GetRelativePath(root, file.FullName).Replace('\\', '/');
            var (found, problems) = MigrationChecker.Check(await File.ReadAllTextAsync(file.FullName, cancellationToken), name);
            findings.AddRange(found);
            errors.AddRange(problems);
        }

        var report = new MigrationReport(path, root, files.Count, findings, errors, failOn, DateTimeOffset.UtcNow);

        if (format == MigrationFormat.GitHub)
        {
            // Annotations need paths from the repository root, which is GITHUB_WORKSPACE in Actions.
            var workspace = Environment.GetEnvironmentVariable("GITHUB_WORKSPACE") is { Length: > 0 } w ? w : Environment.CurrentDirectory;
            var text = MigrationReportFormats.GitHub(report, workspace);
            if (outputFile is null)
            {
                await output.WriteAsync(text);
            }
            else
            {
                await File.WriteAllTextAsync(outputFile.FullName, text, cancellationToken);
                await output.WriteLineAsync($"Report written to {outputFile.FullName}");
            }
        }
        else
        {
            var reportFormat = format switch
            {
                MigrationFormat.Json => ReportFormat.Json,
                MigrationFormat.Markdown => ReportFormat.Markdown,
                _ => ReportFormat.Table,
            };
            await ReportWriter.WriteAsync(reportFormat, outputFile, output,
                (console, ascii) => MigrationReportFormats.WriteTable(report, console, ascii),
                () => MigrationReportFormats.Json(report),
                () => MigrationReportFormats.Markdown(report),
                cancellationToken);
        }

        return report.ExitCode;
    }
}
