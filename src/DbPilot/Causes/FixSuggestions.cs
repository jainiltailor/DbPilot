using System.Text;
using System.Text.RegularExpressions;

namespace DbPilot.Causes;

// A suggested fix: SQL to review and run by hand, and what it does in plain words. DbPilot never runs it.
internal sealed record Suggestion(string Sql, string Explanation);

internal static partial class FixSuggestions
{
    public static Suggestion For(Finding finding) => finding.Cause switch
    {
        Cause.MissingIndex => MissingIndex(finding),
        Cause.KeyLookup => KeyLookup(finding),
        Cause.ImplicitConversion => ImplicitConversion(finding),
        _ => finding.ScanReason switch
        {
            ScanReason.FunctionOnColumn => FunctionOnColumn(finding),
            ScanReason.LeadingWildcard => LeadingWildcard(finding),
            ScanReason.ConversionOnColumn => ImplicitConversion(finding),
            _ => PlainScan(finding),
        },
    };

    private static Suggestion MissingIndex(Finding f) => new(
        CreateIndex(f.Table!, f.KeyColumns, f.IncludeColumns),
        $"Lets SQL Server go straight to the rows for each {Words(f.KeyColumns)} instead of reading the table. " +
        $"Every index makes inserts and updates on {f.Table} a little slower and takes space, so add it only if this query matters.");

    private static Suggestion KeyLookup(Finding f)
    {
        if (f.Index is null || f.KeyColumns.Count == 0)
        {
            return new(
                $"-- Add INCLUDE ({Columns(f.IncludeColumns)}) to the index that finds this query's rows in {Name(f.Table!)}.",
                "With those columns in the index, SQL Server no longer goes back to the table for each row.");
        }

        var sql = new StringBuilder()
            .AppendLine($"-- This replaces {f.Index}. Check first that its key is only ({Columns(f.KeyColumns)}),")
            .AppendLine($"-- for example with: EXEC sp_helpindex N'{f.Table}';")
            .Append(CreateIndex(f.Table!, f.KeyColumns, f.IncludeColumns, f.Index, dropExisting: true));
        return new(sql.ToString(),
            $"Adds {Words(f.IncludeColumns)} to {f.Index}, so SQL Server can answer from the index alone instead of going back to {f.Table} once for every row. " +
            "The index gets bigger, and updates to those columns a little slower.");
    }

    private static Suggestion ImplicitConversion(Finding f)
    {
        var column = f.Columns.FirstOrDefault() ?? "the column";
        var toType = f.Rewrite ?? "another type";
        var parameter = f.Parameter ?? "the value";
        // The usual case is a Unicode parameter against a non-Unicode column: nvarchar against varchar.
        var likely = toType.StartsWith("nvarchar", StringComparison.OrdinalIgnoreCase) || toType.StartsWith("nchar", StringComparison.OrdinalIgnoreCase)
            ? toType[1..]
            : null;

        var sql = new StringBuilder()
            .AppendLine($"-- Give {parameter} the same type as {f.Table}.{column}. Find the column's type with:")
            .AppendLine("SELECT TYPE_NAME(c.user_type_id) AS type_name, c.max_length")
            .AppendLine("FROM sys.columns AS c")
            .AppendLine($"WHERE c.object_id = OBJECT_ID(N'{f.Table}') AND c.name = N'{column}';")
            .Append($"-- Then declare {parameter} with that type in the procedure or the application code that sends it")
            .Append(likely is null ? "." : $",\n-- for example {parameter} {likely} instead of {toType} if {column} is {likely}.");
        return new(sql.ToString(),
            $"Once {parameter} has {column}'s own type, SQL Server compares the column as it is and can seek its index. " +
            "Nothing in the database changes; the fix is in the code that declares the value.");
    }

    private static Suggestion FunctionOnColumn(Finding f)
    {
        var column = f.Columns.FirstOrDefault() ?? "the column";
        var sql = new StringBuilder();
        if (f.Rewrite is not null)
        {
            sql.AppendLine($"-- Compare {column} itself instead of a function of it, so an index on {column} can be used:")
               .AppendLine($"WHERE {f.Rewrite}");
        }
        else
        {
            sql.AppendLine($"-- Rewrite the filter so {column} is compared on its own, not inside a function, for example as a range.");
        }

        sql.AppendLine($"-- If no index on {Name(f.Table!)} starts with {column}, add one. If one does, use its name and add WITH (DROP_EXISTING = ON).")
           .Append(CreateIndex(f.Table!, [column], f.IncludeColumns));
        return new(sql.ToString(),
            $"The range finds the same rows, but SQL Server can now seek an index on {column} to reach them instead of working out the function for every row of {f.Table}.");
    }

    private static Suggestion LeadingWildcard(Finding f)
    {
        var column = f.Columns.FirstOrDefault() ?? "the column";
        var sql = new StringBuilder()
            .AppendLine("-- If searching from the start of the text is enough:");
        if (f.Rewrite is not null)
        {
            sql.AppendLine($"WHERE {f.Rewrite}");
        }

        sql.AppendLine(CreateIndex(f.Table!, [column], f.IncludeColumns))
           .Append($"-- If a match really can be anywhere in {column}, use a full-text index and CONTAINS instead of LIKE.");
        return new(sql.ToString(),
            $"Without the leading wildcard, SQL Server can seek an index on {column}, because the start of the text is known. " +
            "This changes the results: it only finds text that starts with the search, so check that is what users need.");
    }

    private static Suggestion PlainScan(Finding f) => f.KeyColumns.Count == 0
        ? new($"-- The query reads all of {Name(f.Table!)} with no filter. If it does not need every row, add a WHERE clause or TOP.",
            "With no filter, no index can help; reading less means asking for less.")
        : new(CreateIndex(f.Table!, f.KeyColumns, f.IncludeColumns),
            $"An index on {Words(f.KeyColumns)} lets SQL Server reach the rows this query filters on without reading all of {f.Table}. " +
            "Every index makes inserts and updates a little slower, so add it only if this query matters.");

    // CREATE NONCLUSTERED INDEX IX_Orders_CustomerId ON dbo.Orders (CustomerId) INCLUDE (...);
    internal static string CreateIndex(string table, IReadOnlyList<string> keys, IReadOnlyList<string> includes, string? name = null, bool dropExisting = false)
    {
        var include = includes.Except(keys).ToList();
        name ??= IndexName(table, keys);
        var sql = new StringBuilder()
            .AppendLine($"CREATE NONCLUSTERED INDEX {Quote(name)}")
            .Append($"    ON {Name(table)} ({Columns(keys)})");
        if (include.Count > 0)
        {
            sql.AppendLine().Append($"    INCLUDE ({Columns(include)})");
        }

        if (dropExisting)
        {
            sql.AppendLine().Append("    WITH (DROP_EXISTING = ON)");
        }

        return sql.Append(';').ToString();
    }

    // IX_<table>_<key columns>, within SQL Server's 128-character limit.
    internal static string IndexName(string table, IReadOnlyList<string> keys)
    {
        var name = $"IX_{table.Split('.')[^1]}_{string.Join("_", keys)}";
        return name.Length <= 128 ? name : name[..128];
    }

    // A two-part name such as dbo.Orders, each part bracketed only if it needs to be.
    private static string Name(string table) => string.Join(".", table.Split('.').Select(Quote));

    private static string Columns(IEnumerable<string> columns) => string.Join(", ", columns.Select(Quote));

    // CustomerId, OrderDate and Total
    private static string Words(IReadOnlyList<string> columns) => columns.Count switch
    {
        0 => "these columns",
        1 => columns[0],
        _ => string.Join(", ", columns.Take(columns.Count - 1)) + " and " + columns[^1],
    };

    internal static string Quote(string name) => PlainName().IsMatch(name) ? name : "[" + name.Replace("]", "]]") + "]";

    [GeneratedRegex("^[A-Za-z_][A-Za-z0-9_]*$")]
    private static partial Regex PlainName();
}
