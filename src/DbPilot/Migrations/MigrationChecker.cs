using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace DbPilot.Migrations;

// Reads migration SQL with Microsoft's own T-SQL parser and applies the rules. Nothing is connected to or run.
internal static class MigrationChecker
{
    public static (List<MigrationFinding> Findings, List<MigrationParseError> Errors) Check(
        string sql, string file, int lineOffset = 0, ISet<string>? newTables = null)
    {
        // The SQL Server 2022 parser; QUOTED_IDENTIFIER ON, as SQL Server tools use by default.
        var parser = new TSql160Parser(initialQuotedIdentifiers: true);
        var script = parser.Parse(new StringReader(sql), out var errors);
        if (errors.Count > 0)
        {
            return ([], errors.Select(e => new MigrationParseError(file, e.Line + lineOffset, e.Message)).ToList());
        }

        var rules = new MigrationRules(file, lineOffset);
        if (newTables is not null)
        {
            rules.KnowNewTables(newTables);
        }

        script.Accept(rules);

        // Markers are read from the file itself, not from SQL inside EXEC(N'...').
        return (newTables is null ? AllowMarkers.Apply(sql, file, rules.Findings) : rules.Findings, []);
    }

    // A file, or every .sql file in a folder and the folders inside it, in name order.
    public static List<FileInfo> Files(string path)
    {
        if (File.Exists(path))
        {
            return [new FileInfo(path)];
        }

        if (Directory.Exists(path))
        {
            return new DirectoryInfo(path).EnumerateFiles("*.sql", SearchOption.AllDirectories)
                .OrderBy(f => f.FullName, StringComparer.OrdinalIgnoreCase).ToList();
        }

        throw new FileNotFoundException($"{path} is not a file or a folder.");
    }
}
