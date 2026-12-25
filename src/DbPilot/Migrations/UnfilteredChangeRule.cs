using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace DbPilot.Migrations;

// JK's rule: an UPDATE or DELETE with no WHERE changes every row of the table, and TRUNCATE TABLE
// empties it. In a migration that is sometimes meant, such as filling a new column, but it is
// the change most likely to destroy data by mistake, so it is always reported. Filling a column the
// same migration has just added is the expected case, so it is reported as medium: it loses no data,
// but on a big table it holds locks for as long as it runs.
internal sealed partial class MigrationRules
{
    public override void ExplicitVisit(UpdateStatement node)
    {
        var update = node.UpdateSpecification;
        if (update.WhereClause is null && Table(update.Target) is { } table)
        {
            if (FillsNewColumns(update) is { } columns)
            {
                Add("unfiltered-change", Risk.Medium, node, table,
                    $"Fills new {(columns.Count == 1 ? "column" : "columns")} {string.Join(", ", columns)} on every row of {table}.",
                    "Expected after adding a column. On a big table, run it in batches so it does not hold locks for long.");
            }
            else
            {
                Unfiltered(node, table, "Updates", update.FromClause, update.TopRowFilter);
            }
        }

        base.ExplicitVisit(node);
    }

    public override void ExplicitVisit(DeleteStatement node)
    {
        var delete = node.DeleteSpecification;
        if (delete.WhereClause is null && Table(delete.Target) is { } table)
        {
            Unfiltered(node, table, "Deletes", delete.FromClause, delete.TopRowFilter);
        }

        base.ExplicitVisit(node);
    }

    public override void ExplicitVisit(TruncateTableStatement node)
    {
        if (!IsTemporary(node.TableName))
        {
            Add("unfiltered-change", Risk.High, node, Name(node.TableName),
                $"Empties {Name(node.TableName)} with TRUNCATE TABLE.",
                "Every row is removed. Check this is meant and the data is backed up or no longer needed.");
        }

        base.ExplicitVisit(node);
    }

    // The columns an UPDATE sets, when every one of them was added earlier in the same migration; otherwise null.
    private List<string>? FillsNewColumns(UpdateSpecification update)
    {
        if (update.Target is not NamedTableReference { SchemaObject: var target } || update.FromClause is not null)
        {
            return null;
        }

        var columns = update.SetClauses
            .Select(c => c is AssignmentSetClause { Column.MultiPartIdentifier.Identifiers: { Count: > 0 } parts } ? parts[^1].Value : null)
            .ToList();
        return columns.Count > 0 && columns.All(c => c is not null && IsNewColumn(target, c)) ? columns.Select(c => c!).ToList() : null;
    }

    // Temporary tables and table variables belong to the migration itself, so changing all their rows is fine.
    private static string? Table(TableReference target) => target switch
    {
        NamedTableReference named when !IsTemporary(named.SchemaObject) => Name(named.SchemaObject),
        _ => null,
    };

    private void Unfiltered(TSqlStatement node, string table, string verb, FromClause? from, TopRowFilter? top)
    {
        var changes = verb == "Updates" ? "change" : "go";

        // A join in the FROM clause can limit the rows, and TOP limits how many; both still deserve a look.
        if (from?.TableReferences.Any(t => t is QualifiedJoin) == true)
        {
            Add("unfiltered-change", Risk.Medium, node, table,
                $"{verb} {table} with no WHERE: only the join decides which rows {changes}.",
                "Check the join matches only the rows you mean, or add a WHERE that says so.");
            return;
        }

        if (top is not null)
        {
            Add("unfiltered-change", Risk.Medium, node, table,
                $"{verb} {table} with TOP and no WHERE, so which rows {changes} is not defined.",
                "Add a WHERE, and an ORDER BY in a subquery if the order matters.");
            return;
        }

        var all = verb == "Updates" ? "Updates every row of" : "Deletes every row of";
        Add("unfiltered-change", Risk.High, node, table,
            $"{all} {table}: there is no WHERE.",
            "If every row is meant, say so in a comment and run it in batches on a big table. Otherwise add the WHERE.");
    }
}
