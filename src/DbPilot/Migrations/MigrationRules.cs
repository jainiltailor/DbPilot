using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace DbPilot.Migrations;

// Walks one parsed migration and records each risky change. Nothing is run: it only reads the SQL text.
// The rule for UPDATE, DELETE and TRUNCATE without a WHERE is in UnfilteredChangeRule.cs.
internal sealed partial class MigrationRules(string file, int lineOffset = 0) : TSqlFragmentVisitor
{
    // Tables created earlier in the same file are new and empty, so building indexes on them
    // or adding NOT NULL columns to them is safe.
    private readonly HashSet<string> newTables = new(StringComparer.OrdinalIgnoreCase);

    // Columns added earlier in the same migration, as "dbo.Table.Column". Filling one on every row is expected.
    private readonly HashSet<string> newColumns = new(StringComparer.OrdinalIgnoreCase);

    public List<MigrationFinding> Findings { get; } = [];

    // SQL inside EXEC(N'...') belongs to the same file, so it knows the tables the file created.
    internal void KnowNewTables(IEnumerable<string> tables) => newTables.UnionWith(tables);

    private bool IsNewColumn(SchemaObjectName table, string column) => newColumns.Contains($"{Key(table)}.{column}");

    private void Add(string rule, Risk risk, TSqlFragment where, string target, string message, string advice) =>
        Findings.Add(new MigrationFinding(rule, risk, file, where.StartLine + lineOffset, target, message, advice));

    internal static string Name(SchemaObjectName name) => string.Join(".", name.Identifiers.Select(i => i.Value));

    // dbo.Orders, [dbo].[Orders] and Orders are the same table.
    private static string Key(SchemaObjectName name) =>
        $"{name.SchemaIdentifier?.Value ?? "dbo"}.{name.BaseIdentifier.Value}";

    internal static bool IsTemporary(SchemaObjectName name) => name.BaseIdentifier.Value.StartsWith('#');

    // EF Core writes all its migrations into one script, each ending with a row in __EFMigrationsHistory.
    // A table created by an earlier migration has data by the time the next one runs, so it is no longer new.
    public override void ExplicitVisit(InsertStatement node)
    {
        if (node.InsertSpecification.Target is NamedTableReference { SchemaObject.BaseIdentifier.Value: var name }
            && name.Equals("__EFMigrationsHistory", StringComparison.OrdinalIgnoreCase))
        {
            newTables.Clear();
            newColumns.Clear();
        }

        base.ExplicitVisit(node);
    }

    public override void ExplicitVisit(CreateTableStatement node)
    {
        newTables.Add(Key(node.SchemaObjectName));
        base.ExplicitVisit(node);
    }

    public override void ExplicitVisit(DropTableStatement node)
    {
        foreach (var table in node.Objects.Where(t => !IsTemporary(t)))
        {
            Add("drop-table", Risk.High, node, Name(table),
                $"Drops table {Name(table)} and all of its data.",
                "Check nothing still uses it and its data is backed up or no longer needed. Safer: stop using it in one release, drop it in a later one.");
        }

        base.ExplicitVisit(node);
    }

    public override void ExplicitVisit(AlterTableDropTableElementStatement node)
    {
        var table = Name(node.SchemaObjectName);
        foreach (var element in node.AlterTableDropTableElements.Where(e => e.TableElementType == TableElementType.Column))
        {
            Add("drop-column", Risk.High, node, $"{table}.{element.Name.Value}",
                $"Drops column {element.Name.Value} from {table}, and its data.",
                "Running code that still reads the column fails as soon as this runs. Release code that no longer uses it first, then drop it in a later migration.");
        }

        base.ExplicitVisit(node);
    }

    public override void ExplicitVisit(AlterTableAddTableElementStatement node)
    {
        foreach (var column in node.Definition.ColumnDefinitions)
        {
            newColumns.Add($"{Key(node.SchemaObjectName)}.{column.ColumnIdentifier.Value}");
        }

        if (!newTables.Contains(Key(node.SchemaObjectName)))
        {
            var table = Name(node.SchemaObjectName);
            foreach (var column in node.Definition.ColumnDefinitions)
            {
                var notNull = column.Constraints.OfType<NullableConstraintDefinition>().Any(n => !n.Nullable);
                if (notNull && column.DefaultConstraint is null && column.IdentityOptions is null && column.ComputedColumnExpression is null)
                {
                    Add("not-null-without-default", Risk.High, node, $"{table}.{column.ColumnIdentifier.Value}",
                        $"Adds column {column.ColumnIdentifier.Value} to {table} as NOT NULL, without a default.",
                        "This fails on a table that has rows. Add a DEFAULT, or add the column as NULL, fill it, then make it NOT NULL.");
                }
            }
        }

        base.ExplicitVisit(node);
    }

    public override void ExplicitVisit(CreateIndexStatement node)
    {
        if (!newTables.Contains(Key(node.OnName)) && !IsTemporary(node.OnName) && !IsOnline(node.IndexOptions))
        {
            var table = Name(node.OnName);
            var locks = node.Clustered == true
                ? "reads and writes of the table wait until it finishes"
                : "writes to the table wait until it finishes";
            Add("blocking-index-build", Risk.Medium, node, $"{table}.{node.Name.Value}",
                $"Builds index {node.Name.Value} on {table} offline, so {locks}.",
                "On a big table, run it at a quiet time, or add WITH (ONLINE = ON), which needs Enterprise edition or Azure SQL.");
        }

        base.ExplicitVisit(node);
    }

    public override void ExplicitVisit(AlterIndexStatement node)
    {
        if (node.AlterIndexType == AlterIndexType.Rebuild && !IsOnline(node.IndexOptions))
        {
            var table = Name(node.OnName);
            var index = node.All ? "every index" : $"index {node.Name.Value}";
            Add("blocking-index-build", Risk.Medium, node, node.All ? table : $"{table}.{node.Name.Value}",
                $"Rebuilds {index} on {table} offline, which locks the table until it finishes.",
                "On a big table, run it at a quiet time, or add WITH (ONLINE = ON), which needs Enterprise edition or Azure SQL.");
        }

        base.ExplicitVisit(node);
    }

    private static bool IsOnline(IList<IndexOption> options) =>
        options.OfType<IndexStateOption>().Any(o => o.OptionKind == IndexOptionKind.Online && o.OptionState == OptionState.On);

    public override void ExplicitVisit(ExecuteStatement node)
    {
        switch (node.ExecuteSpecification?.ExecutableEntity)
        {
            case ExecutableProcedureReference { ProcedureReference.ProcedureReference.Name: { } procedure } call
                when procedure.BaseIdentifier.Value.Equals("sp_rename", StringComparison.OrdinalIgnoreCase):
                Rename(node, call.Parameters);
                break;

            // EF Core and others wrap some statements in EXEC(N'...'). The SQL inside is checked too.
            case ExecutableStringList list when list.Strings.All(s => s is StringLiteral):
                var inner = string.Concat(list.Strings.Cast<StringLiteral>().Select(s => s.Value));
                var (findings, _) = MigrationChecker.Check(inner, file, node.StartLine + lineOffset - 1, newTables);
                Findings.AddRange(findings);
                break;
        }

        base.ExplicitVisit(node);
    }

    private void Rename(ExecuteStatement node, IList<ExecuteParameter> parameters)
    {
        string? Text(int i) => i < parameters.Count && parameters[i].ParameterValue is StringLiteral s ? s.Value : null;
        var oldName = Text(0) ?? "an object";
        var newName = Text(1) ?? "a new name";
        var kind = Text(2)?.ToUpperInvariant();

        if (kind == "INDEX" || kind == "STATISTICS")
        {
            Add("rename", Risk.Low, node, oldName,
                $"Renames {kind.ToLowerInvariant()} {oldName} to {newName}.",
                "Only queries with an index hint that names it break.");
            return;
        }

        var what = kind == "COLUMN" ? "column" : "object";
        Add("rename", Risk.High, node, oldName,
            $"Renames {what} {oldName} to {newName}.",
            "Code and queries that use the old name fail as soon as this runs. Add the new name alongside the old one, move the code over, then remove the old one.");
    }
}
