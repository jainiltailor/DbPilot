using System.Text;
using System.Xml.Linq;
using DbPilot.Plans;

namespace DbPilot.Prove;

// A parameter of the query, with the value SQL Server compiled the plan for.
internal sealed record QueryParameter(string Name, string Type, string Value);

// The query as the plan recorded it: the statement and its parameters with their compiled values.
// Query Store does not keep the values a query ran with, but the plan keeps the ones it was compiled for,
// which is a realistic value to measure with.
internal sealed record ProvableQuery(string Statement, IReadOnlyList<QueryParameter> Parameters)
{
    public static ProvableQuery From(ExecutionPlan plan)
    {
        var parameters = plan.Statement?
            .Descendants(ExecutionPlan.Showplan + "ParameterList")
            .Elements(ExecutionPlan.Showplan + "ColumnReference")
            .Where(c => c.Attribute("ParameterDataType") is not null)
            .Select(c => new QueryParameter(
                (string)c.Attribute("Column")!,
                (string)c.Attribute("ParameterDataType")!,
                Literal((string?)c.Attribute("ParameterCompiledValue"))))
            .DistinctBy(p => p.Name)
            .ToList() ?? [];

        return new ProvableQuery(plan.StatementText.Trim(), parameters);
    }

    // The batch that runs the statement with its parameters, optionally with some parameters' types changed.
    public string Batch(IReadOnlyDictionary<string, string>? types = null)
    {
        if (Parameters.Count == 0)
        {
            return Statement;
        }

        string TypeOf(QueryParameter p) => types is not null && types.TryGetValue(p.Name, out var t) ? t : p.Type;
        var batch = new StringBuilder()
            .Append("EXEC sys.sp_executesql N'").Append(Statement.Replace("'", "''")).Append("', N'")
            .Append(string.Join(", ", Parameters.Select(p => $"{p.Name} {TypeOf(p)}")).Replace("'", "''")).Append('\'');
        foreach (var p in Parameters)
        {
            batch.Append(", ").Append(p.Name).Append(" = ").Append(p.Value);
        }

        return batch.Append(';').ToString();
    }

    // Plans write numbers in brackets, (42), which EXEC does not accept as a parameter value; strings and NULL are fine as they are.
    internal static string Literal(string? compiled)
    {
        if (string.IsNullOrWhiteSpace(compiled))
        {
            return "NULL";
        }

        var value = compiled.Trim();
        while (value.Length > 1 && value[0] == '(' && value[^1] == ')')
        {
            value = value[1..^1].Trim();
        }

        return value;
    }
}
