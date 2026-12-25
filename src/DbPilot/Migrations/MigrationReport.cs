using System.Reflection;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Spectre.Console;

namespace DbPilot.Migrations;

// What dbpilot migrations found in the files it checked, and whether that fails the build.
// Root is the folder file names are relative to.
internal sealed record MigrationReport(
    string Path, string Root, int Files, IReadOnlyList<MigrationFinding> Findings, IReadOnlyList<MigrationParseError> Errors,
    FailOn FailOn, DateTimeOffset GeneratedAt)
{
    private IEnumerable<MigrationFinding> Open => Findings.Where(f => f.AllowedBecause is null);

    public int Count(Risk risk) => Open.Count(f => f.Risk == risk);

    public int Allowed => Findings.Count(f => f.AllowedBecause is not null);

    public bool Blocks(MigrationFinding finding) => BlockingPolicy.Blocks(finding, FailOn);

    public int Blocking => Findings.Count(Blocks);

    public bool CheckedEverything => Errors.Count == 0;

    // 0: passed. 1: a change blocks the merge. 2: a file could not be checked, so the result is not known.
    public int ExitCode => !CheckedEverything ? 2 : Blocking > 0 ? 1 : 0;

    public string Summary
    {
        get
        {
            var unread = Errors.Select(e => e.File).Distinct().Count();
            var read = Files - unread;
            var files = $"{read} {(read == 1 ? "file" : "files")}";
            var open = Open.Count();
            var found = open == 0
                ? $"No risky changes found in {files}."
                : $"{open} risky {(open == 1 ? "change" : "changes")} in {files}: " +
                  $"{Count(Risk.High)} high, {Count(Risk.Medium)} medium, {Count(Risk.Low)} low.";
            if (Allowed > 0)
            {
                found += $" {Allowed} more {(Allowed == 1 ? "was" : "were")} allowed by a dbpilot-allow marker.";
            }

            return unread == 0 ? found
                : $"{found} {unread} {(unread == 1 ? "file" : "files")} could not be read as T-SQL, so {(unread == 1 ? "it was" : "they were")} not checked.";
        }
    }

    public string Result => ExitCode switch
    {
        2 => "Result: not checked. A file could not be read, so the check fails.",
        1 => $"Result: fails. {Blocking} {(Blocking == 1 ? "change blocks" : "changes block")} the merge ({FailOnText}).",
        _ => FailOn == FailOn.None ? "Result: passes (--fail-on none)." : $"Result: passes ({FailOnText}).",
    };

    private string FailOnText => FailOn switch
    {
        FailOn.High => "--fail-on high: high risk blocks",
        FailOn.Medium => "--fail-on medium: high and medium risk block",
        _ => "--fail-on low: every finding blocks",
    };

    public static string Version =>
        typeof(MigrationReport).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";

    public string RiskText(MigrationFinding f) => f.AllowedBecause is not null ? $"{f.Risk}, allowed" : f.Risk.ToString();
}

internal static class MigrationReportFormats
{
    public static void WriteTable(MigrationReport report, IAnsiConsole console, bool ascii)
    {
        console.WriteLine($"Migration check of {report.Path}");
        foreach (var error in report.Errors)
        {
            console.WriteLine($"Not checked: {error.File} line {error.Line}: {error.Message}");
        }

        if (report.Findings.Count > 0)
        {
            var table = new Table().Border(ascii ? TableBorder.Ascii : TableBorder.Rounded);
            table.AddColumn(new TableColumn("Risk").NoWrap());
            table.AddColumn(new TableColumn("Where").NoWrap());
            table.AddColumn(new TableColumn("Change"));
            table.AddColumn(new TableColumn("Advice"));
            foreach (var f in report.Findings)
            {
                var advice = f.AllowedBecause is not null ? $"Allowed: {f.AllowedBecause}" : f.Advice;
                table.AddRow(Markup.Escape(report.RiskText(f)), Markup.Escape($"{f.File}:{f.Line}"), Markup.Escape(f.Message), Markup.Escape(advice));
            }

            console.Write(table);
        }

        console.WriteLine(report.Summary);
        console.WriteLine(report.Result);
    }

    public static string Json(MigrationReport report) => JsonSerializer.Serialize(new
    {
        tool = "DbPilot",
        version = MigrationReport.Version,
        generatedAt = report.GeneratedAt,
        path = report.Path,
        files = report.Files,
        failOn = report.FailOn.ToString().ToLowerInvariant(),
        passed = report.ExitCode == 0,
        exitCode = report.ExitCode,
        summary = new
        {
            high = report.Count(Risk.High),
            medium = report.Count(Risk.Medium),
            low = report.Count(Risk.Low),
            allowed = report.Allowed,
            blocking = report.Blocking,
        },
        findings = report.Findings.Select(f => new
        {
            rule = f.Rule,
            risk = f.Risk.ToString(),
            file = f.File,
            line = f.Line,
            @object = f.Object,
            message = f.Message,
            advice = f.Advice,
            blocks = report.Blocks(f),
            allowed = f.AllowedBecause is not null,
            allowedBecause = f.AllowedBecause,
        }),
        notChecked = report.Errors.Select(e => new { file = e.File, line = e.Line, message = e.Message }),
    }, new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }) + Environment.NewLine;

    public static string Markdown(MigrationReport report)
    {
        var md = new StringBuilder();
        md.AppendLine("# Migration check");
        md.AppendLine();
        md.AppendLine($"**{report.Result}**");
        md.AppendLine();
        md.AppendLine($"{report.Summary} Checked by DbPilot {MigrationReport.Version} on {report.GeneratedAt:yyyy-MM-dd HH:mm} UTC.");
        md.AppendLine();

        if (report.Errors.Count > 0)
        {
            md.AppendLine("## Not checked");
            md.AppendLine();
            foreach (var e in report.Errors)
            {
                md.AppendLine($"- `{Cell(e.File)}` line {e.Line}: {Cell(e.Message)}");
            }

            md.AppendLine();
        }

        if (report.Findings.Count > 0)
        {
            md.AppendLine("| Risk | Blocks | Where | Change | Advice |");
            md.AppendLine("|---|---|---|---|---|");
            foreach (var f in report.Findings)
            {
                var risk = f.AllowedBecause is not null ? $"{f.Risk}, allowed" : $"**{f.Risk}**";
                var advice = f.AllowedBecause is not null ? $"Allowed: {f.AllowedBecause}" : f.Advice;
                md.AppendLine($"| {risk} | {(report.Blocks(f) ? "Yes" : "No")} | `{Cell(f.File)}:{f.Line}` | {Cell(f.Message)} | {Cell(advice)} |");
            }

            md.AppendLine();
        }

        md.AppendLine("DbPilot only reads the SQL: nothing was run.");
        return md.ToString();
    }

    // GitHub Actions workflow commands: each finding shows on its line of the pull request.
    // Blocking findings are errors, others warnings, and allowed ones notices.
    public static string GitHub(MigrationReport report, string workspace)
    {
        string FileOf(string file) =>
            System.IO.Path.GetRelativePath(workspace, System.IO.Path.Combine(report.Root, file)).Replace('\\', '/');

        var text = new StringBuilder();
        foreach (var e in report.Errors)
        {
            text.AppendLine($"::error file={Property(FileOf(e.File))},line={e.Line},title={Property("DbPilot: not checked")}::{Data(e.Message)}");
        }

        foreach (var f in report.Findings)
        {
            var level = f.AllowedBecause is not null ? "notice" : report.Blocks(f) ? "error" : "warning";
            var message = f.AllowedBecause is not null ? $"{f.Message} Allowed: {f.AllowedBecause}" : $"{f.Message} {f.Advice}";
            text.AppendLine($"::{level} file={Property(FileOf(f.File))},line={f.Line},title={Property($"DbPilot: {f.Rule} ({f.Risk.ToString().ToLowerInvariant()} risk)")}::{Data(message)}");
        }

        text.AppendLine(report.Summary);
        text.AppendLine(report.Result);
        return text.ToString();
    }

    internal static string Data(string text) => text.Replace("%", "%25").Replace("\r", "%0D").Replace("\n", "%0A");

    internal static string Property(string text) => Data(text).Replace(":", "%3A").Replace(",", "%2C");

    private static string Cell(string text) => text.Replace("|", "\\|").Replace("\r", " ").Replace("\n", " ");
}
