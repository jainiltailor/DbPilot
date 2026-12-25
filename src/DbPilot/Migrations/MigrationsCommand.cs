using System.CommandLine;
using DbPilot.Reports;

namespace DbPilot.Migrations;

// dbpilot migrations <path>: checks migration SQL for risky changes. It reads the files only, and connects to nothing.
internal static class MigrationsCommand
{
    public static Command Build()
    {
        var path = new Argument<string>("path") { Description = "A migration .sql file, or a folder of them (folders inside it are checked too)." };
        var format = new Option<ReportFormat>("--format", "-f")
        {
            Description = "How to show the results: table (the default), json or markdown.",
            DefaultValueFactory = _ => ReportFormat.Table,
        };
        var outputFile = new Option<FileInfo?>("--output", "-o") { Description = "Write the report to this file instead of the console." };

        var command = new Command("migrations", "Check migration SQL for risky changes, such as dropped columns, renames and changes with no WHERE.")
        {
            path, format, outputFile,
        };

        command.SetAction((parseResult, cancellationToken) => RunAsync(
            parseResult.GetValue(path)!, parseResult.GetValue(format), parseResult.GetValue(outputFile),
            parseResult.InvocationConfiguration.Output, parseResult.InvocationConfiguration.Error, cancellationToken));
        return command;
    }

    private static async Task<int> RunAsync(
        string path, ReportFormat format, FileInfo? outputFile, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        List<FileInfo> files;
        try
        {
            files = MigrationChecker.Files(path);
        }
        catch (FileNotFoundException e)
        {
            await error.WriteLineAsync(e.Message);
            return 1;
        }

        if (files.Count == 0)
        {
            await error.WriteLineAsync($"No .sql files were found in {path}.");
            return 1;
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

        var report = new MigrationReport(path, files.Count, findings, errors, DateTimeOffset.UtcNow);
        await ReportWriter.WriteAsync(format, outputFile, output,
            (console, ascii) => MigrationReportFormats.WriteTable(report, console, ascii),
            () => MigrationReportFormats.Json(report),
            () => MigrationReportFormats.Markdown(report),
            cancellationToken);

        // A file that could not be read was not checked, so the check did not finish. Which findings
        // fail a CI build is decided in task 10.
        return errors.Count > 0 ? 2 : 0;
    }
}
