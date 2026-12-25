using System.Text.RegularExpressions;

namespace DbPilot.Migrations;

// A risky change that is meant can be marked in the comment lines just above it:
//   -- dbpilot-allow: drop-column Nothing has read City since v2.3.
// The marker must name the finding's rule and give a reason. The finding is still reported, as allowed,
// so a reviewer sees it and the reason; it no longer blocks a merge.
internal static partial class AllowMarkers
{
    public static readonly string[] Rules =
        ["drop-table", "drop-column", "not-null-without-default", "rename", "blocking-index-build", "unfiltered-change"];

    public static List<MigrationFinding> Apply(string sql, string file, List<MigrationFinding> findings)
    {
        var lines = sql.Split('\n').Select(l => l.TrimEnd('\r')).ToArray();
        var result = new List<MigrationFinding>();

        foreach (var finding in findings)
        {
            var marker = MarkersAbove(lines, finding.Line).FirstOrDefault(m => m.Rule == finding.Rule);
            result.Add(marker is { Reason.Length: > 0 } ? finding with { AllowedBecause = marker.Reason } : finding);
        }

        // Markers that cannot do anything are reported, so a typo never silently fails to allow a change.
        for (var i = 0; i < lines.Length; i++)
        {
            if (Marker().Match(lines[i]) is not { Success: true } match)
            {
                continue;
            }

            var rule = match.Groups["rule"].Value;
            var line = i + 1;
            string? problem = null;
            if (!Rules.Contains(rule))
            {
                problem = $"The dbpilot-allow marker on line {line} names '{rule}', which is not a rule, so it was ignored.";
            }
            else if (match.Groups["reason"].Value.Trim().Length == 0)
            {
                problem = $"The dbpilot-allow marker on line {line} gives no reason, so it was ignored.";
            }

            if (problem is not null)
            {
                result.Add(new MigrationFinding("allow-marker", Risk.Low, file, line, rule, problem,
                    $"Write it as: -- dbpilot-allow: <rule> <reason>. The rules are {string.Join(", ", Rules)}."));
            }
        }

        return result.OrderBy(f => f.Line).ToList();
    }

    // The comment lines directly above a statement, nearest first. A blank line or code ends the block.
    private static IEnumerable<(string Rule, string Reason)> MarkersAbove(string[] lines, int line)
    {
        for (var i = line - 2; i >= 0 && lines[i].TrimStart().StartsWith("--", StringComparison.Ordinal); i--)
        {
            if (Marker().Match(lines[i]) is { Success: true } match)
            {
                yield return (match.Groups["rule"].Value, match.Groups["reason"].Value.Trim());
            }
        }
    }

    [GeneratedRegex(@"^\s*--\s*dbpilot-allow:\s*(?<rule>[A-Za-z-]+)(?<reason>.*)$")]
    private static partial Regex Marker();
}
