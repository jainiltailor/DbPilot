using System.Reflection;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Spectre.Console;

namespace DbPilot.Migrations;

// What dbpilot migrations found in the files it checked.
internal sealed record MigrationReport(
    string Path, int Files, IReadOnlyList<MigrationFinding> Findings, IReadOnlyList<MigrationParseError> Errors, DateTimeOffset GeneratedAt)
{
    public int Count(Risk risk) => Findings.Count(f => f.Risk == risk);

    public string Summary
    {
        get
        {
            var unread = Errors.Select(e => e.File).Distinct().Count();
            var read = Files - unread;
            var files = $"{read} {(read == 1 ? "file" : "files")}";
            var found = Findings.Count == 0
                ? $"No risky changes found in {files}."
                : $"{Findings.Count} risky {(Findings.Count == 1 ? "change" : "changes")} in {files}: " +
                  $"{Count(Risk.High)} high, {Count(Risk.Medium)} medium, {Count(Risk.Low)} low.";
            return unread == 0 ? found
                : $"{found} {unread} {(unread == 1 ? "file" : "files")} could not be read as T-SQL, so {(unread == 1 ? "it was" : "they were")} not checked.";
        }
    }

    public static string Version =>
        typeof(MigrationReport).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";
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
                table.AddRow(f.Risk.ToString(), Markup.Escape($"{f.File}:{f.Line}"), Markup.Escape(f.Message), Markup.Escape(f.Advice));
            }

            console.Write(table);
        }

        console.WriteLine(report.Summary);
    }

    public static string Json(MigrationReport report) => JsonSerializer.Serialize(new
    {
        tool = "DbPilot",
        version = MigrationReport.Version,
        generatedAt = report.GeneratedAt,
        path = report.Path,
        files = report.Files,
        summary = new { high = report.Count(Risk.High), medium = report.Count(Risk.Medium), low = report.Count(Risk.Low) },
        findings = report.Findings.Select(f => new
        {
            rule = f.Rule,
            risk = f.Risk.ToString(),
            file = f.File,
            line = f.Line,
            @object = f.Object,
            message = f.Message,
            advice = f.Advice,
        }),
        notChecked = report.Errors.Select(e => new { file = e.File, line = e.Line, message = e.Message }),
    }, new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }) + Environment.NewLine;

    public static string Markdown(MigrationReport report)
    {
        var md = new StringBuilder();
        md.AppendLine("# Migration check");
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
            md.AppendLine("| Risk | Where | Change | Advice |");
            md.AppendLine("|---|---|---|---|");
            foreach (var f in report.Findings)
            {
                md.AppendLine($"| **{f.Risk}** | `{Cell(f.File)}:{f.Line}` | {Cell(f.Message)} | {Cell(f.Advice)} |");
            }

            md.AppendLine();
        }

        md.AppendLine("DbPilot only reads the SQL: nothing was run.");
        return md.ToString();
    }

    private static string Cell(string text) => text.Replace("|", "\\|").Replace("\r", " ").Replace("\n", " ");
}
