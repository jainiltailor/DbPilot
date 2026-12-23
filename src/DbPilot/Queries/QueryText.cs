using System.Text.RegularExpressions;

namespace DbPilot.Queries;

// Makes a query's text short enough for one line of a table.
internal static partial class QueryText
{
    public static string Summarise(string text, int width)
    {
        // Parameterised statements start with their parameter list, such as "(@Id int)SELECT ...".
        var body = ParameterList().Replace(text, "", 1);
        body = Whitespace().Replace(body, " ").Trim();
        return body.Length <= width ? body : body[..(width - 3)].TrimEnd() + "...";
    }

    [GeneratedRegex(@"^\s*\((@\w+\s+[^()]*(\([^()]*\))?[^()]*,?\s*)+\)")]
    private static partial Regex ParameterList();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
