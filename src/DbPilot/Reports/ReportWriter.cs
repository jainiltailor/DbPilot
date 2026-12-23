using Spectre.Console;

namespace DbPilot.Reports;

// Sends a report where it was asked to go, in the format asked for.
internal static class ReportWriter
{
    public static async Task WriteAsync(
        ReportFormat format, FileInfo? file, TextWriter output,
        Action<IAnsiConsole, bool> table, Func<string> json, Func<string> markdown, CancellationToken cancellationToken)
    {
        // In a terminal the table uses its width and styles; in a file or a pipe it is plain text, 160 columns wide.
        if (format == ReportFormat.Table && file is null && ReferenceEquals(output, Console.Out) && !Console.IsOutputRedirected)
        {
            table(AnsiConsole.Console, false);
            return;
        }

        var text = format switch
        {
            ReportFormat.Json => json(),
            ReportFormat.Markdown => markdown(),
            _ => PlainTable(table),
        };

        if (file is null)
        {
            output.Write(text);
            return;
        }

        await File.WriteAllTextAsync(file.FullName, text, cancellationToken);
        output.WriteLine($"Report written to {file.FullName}");
    }

    public static string PlainTable(Action<IAnsiConsole, bool> table)
    {
        var writer = new StringWriter();
        var console = AnsiConsole.Create(new AnsiConsoleSettings
        {
            Ansi = AnsiSupport.No,
            ColorSystem = ColorSystemSupport.NoColors,
            Interactive = InteractionSupport.No,
            Out = new AnsiConsoleOutput(writer),
            // Spectre turns styles back on when it detects a CI service such as GitHub Actions,
            // which would put escape codes in a file. A file never gets them.
            Enrichment = new ProfileEnrichment { UseDefaultEnrichers = false },
        });
        console.Profile.Capabilities.Ansi = false;
        console.Profile.Width = 160;
        table(console, true);
        return writer.ToString();
    }
}
