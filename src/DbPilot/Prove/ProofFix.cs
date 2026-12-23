using DbPilot.Causes;
using Microsoft.Data.SqlClient;

namespace DbPilot.Prove;

// How a suggested fix is tried on the copy. Index changes are run as they are; an implicit conversion is fixed
// by giving the parameter the column's own type. Fixes that rewrite the query cannot be measured automatically.
internal sealed record ProofFix(string Description, string? Sql, string? Parameter, string? Table, string? Column)
{
    public static ProofFix? For(Finding finding, out string? whyNot)
    {
        whyNot = null;
        var suggestion = FixSuggestions.For(finding);
        switch (finding.Cause)
        {
            case Cause.MissingIndex:
            case Cause.KeyLookup when finding.Index is not null && finding.KeyColumns.Count > 0:
            case Cause.LargeScan when finding.ScanReason == ScanReason.None && finding.KeyColumns.Count > 0:
                return new ProofFix(suggestion.Sql, suggestion.Sql, null, null, null);

            case Cause.ImplicitConversion when finding.Parameter is not null && finding.Columns.Count > 0:
                return new ProofFix(
                    $"{finding.Parameter} declared with the type of {finding.Table}.{finding.Columns[0]}, instead of {finding.Rewrite}",
                    null, finding.Parameter, finding.Table, finding.Columns[0]);

            default:
                whyNot = finding.Cause == Cause.LargeScan && finding.ScanReason is ScanReason.FunctionOnColumn or ScanReason.LeadingWildcard
                    ? "Its fix rewrites the query itself, so DbPilot cannot measure it for you. Run your rewritten query on a copy to compare."
                    : "DbPilot cannot work out an exact change to measure for it.";
                return null;
        }
    }

    // Applies the fix to the copy and returns the parameter types the "after" run should use.
    public async Task<IReadOnlyDictionary<string, string>> ApplyAsync(SqlConnection copy, CancellationToken cancellationToken)
    {
        if (Sql is not null)
        {
            await using var command = new SqlCommand(Sql, copy) { CommandTimeout = 0 };
            await command.ExecuteNonQueryAsync(cancellationToken);
            return new Dictionary<string, string>();
        }

        await using var lookup = new SqlCommand("""
            SELECT TYPE_NAME(c.user_type_id), c.max_length, c.precision, c.scale
            FROM sys.columns AS c
            WHERE c.object_id = OBJECT_ID(@Table) AND c.name = @Column;
            """, copy);
        lookup.Parameters.AddWithValue("@Table", Table);
        lookup.Parameters.AddWithValue("@Column", Column);
        await using var reader = await lookup.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            throw new InvalidOperationException($"The copy has no column {Table}.{Column}.");
        }

        var type = TypeName(reader.GetString(0), reader.GetInt16(1), reader.GetByte(2), reader.GetByte(3));
        return new Dictionary<string, string> { [Parameter!] = type };
    }

    // Writes a column's type as it is declared, such as varchar(200), nvarchar(max) or decimal(10, 2).
    internal static string TypeName(string name, short maxLength, byte precision, byte scale) => name switch
    {
        "varchar" or "char" or "varbinary" or "binary" => $"{name}({(maxLength == -1 ? "max" : maxLength.ToString())})",
        "nvarchar" or "nchar" => $"{name}({(maxLength == -1 ? "max" : (maxLength / 2).ToString())})",
        "decimal" or "numeric" => $"{name}({precision}, {scale})",
        "datetime2" or "time" or "datetimeoffset" => $"{name}({scale})",
        _ => name,
    };
}
