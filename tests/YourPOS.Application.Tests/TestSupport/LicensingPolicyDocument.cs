using System.Text.RegularExpressions;

namespace YourPOS.Application.Tests.TestSupport;

/// <summary>One row of the LICENSING.md §6.2 policy table; a row may list several commands.</summary>
internal sealed record PolicyTableRow(IReadOnlyList<string> Commands, string PermissionCell, bool IsAllowed, int LineNumber);

/// <summary>
/// Parses the command classification table in docs/LICENSING.md §6.2 (R9). Column 2 holds one or more backticked
/// command names; column 3 the permission/declaration; column 4 "Allow" or "Block". Backticked identifiers in other
/// columns (for example the Note column) are ignored.
/// </summary>
internal static partial class LicensingPolicyDocument
{
    private const string SectionHeadingPrefix = "### 6.2";

    public static IReadOnlyList<PolicyTableRow> Rows { get; } = Parse();

    public static IReadOnlyDictionary<string, PolicyTableRow> ByCommand { get; } = Rows
        .SelectMany(row => row.Commands.Select(command => (command, row)))
        .ToDictionary(entry => entry.command, entry => entry.row, StringComparer.Ordinal);

    private static List<PolicyTableRow> Parse()
    {
        var path = RepositoryPaths.Combine("docs", "LICENSING.md");
        var lines = File.ReadAllLines(path);
        var headingIndex = Array.FindIndex(lines, line => line.StartsWith(SectionHeadingPrefix, StringComparison.Ordinal));
        if (headingIndex < 0)
        {
            throw new InvalidOperationException($"'{SectionHeadingPrefix}' heading not found in docs/LICENSING.md.");
        }

        var rows = new List<PolicyTableRow>();
        var inTable = false;
        for (var i = headingIndex + 1; i < lines.Length; i++)
        {
            var line = lines[i].Trim();
            if (line.StartsWith('#'))
            {
                break;
            }

            if (!line.StartsWith('|'))
            {
                if (inTable)
                {
                    break;
                }

                continue;
            }

            inTable = true;
            var cells = line.Trim('|').Split('|').Select(cell => cell.Trim()).ToArray();
            if (cells.Length < 4 || cells[0] is "Module" || cells[0].StartsWith("---", StringComparison.Ordinal))
            {
                continue;
            }

            var commands = BacktickedIdentifier().Matches(cells[1])
                .Select(match => match.Groups[1].Value)
                .Where(name => name.EndsWith("Command", StringComparison.Ordinal))
                .ToList();
            if (commands.Count == 0)
            {
                continue; // the "(any) | a command not listed here" fail-closed row
            }

            var decision = cells[3];
            var isAllowed = decision.Contains("Allow", StringComparison.Ordinal);
            var isBlocked = decision.Contains("Block", StringComparison.Ordinal);
            if (isAllowed == isBlocked)
            {
                throw new InvalidOperationException($"LICENSING.md line {i + 1}: cannot read Allow/Block from '{decision}'.");
            }

            rows.Add(new PolicyTableRow(commands, cells[2], isAllowed, i + 1));
        }

        return rows;
    }

    [GeneratedRegex(@"`([A-Za-z_][A-Za-z0-9_]*)`")]
    private static partial Regex BacktickedIdentifier();
}
