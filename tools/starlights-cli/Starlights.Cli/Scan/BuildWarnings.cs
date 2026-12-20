using System.Text.RegularExpressions;

namespace Starlights.Cli.Scan;

internal static partial class BuildWarnings
{
    private static readonly HashSet<string> _deadCodeCodes = new(StringComparer.OrdinalIgnoreCase)
    {
        "CS0168", "CS0169", "CS0219", "CS0414", "CS0649", "CS8321", "IDE0051", "IDE0052", "IDE0060", "CA1823",
        "CS0612", "CS0618"
    };

    [GeneratedRegex(
        @"^\s*(?:\d+>)?(?<file>[^\r\n]+?)(?:\((?<line>\d+)(?:,\d+)*\))?\s*:\s+warning\s+(?<code>[A-Za-z]+\d+)\s*:\s*(?<message>.*?)(?:\s+\[(?<project>[^\]\r\n]+)\])?\s*$",
        RegexOptions.Multiline)]
    private static partial Regex WarningLine();

    /// <summary>Parses classic MSBuild console output; repeated summary lines are reported once.</summary>
    internal static IReadOnlyList<BuildWarning> Parse(string log, string root)
    {
        var warnings = new List<BuildWarning>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match match in WarningLine().Matches(log))
        {
            var warning = new BuildWarning(
                Relative(match.Groups["file"].Value.Trim(), root),
                match.Groups["line"].Success ? int.Parse(match.Groups["line"].Value) : null,
                match.Groups["code"].Value.ToUpperInvariant(),
                match.Groups["message"].Value.Trim(),
                Relative(match.Groups["project"].Value.Trim(), root));
            if (seen.Add($"{warning.File}|{warning.Line}|{warning.Code}|{warning.Message}|{warning.Project}"))
            {
                warnings.Add(warning);
            }
        }
        return warnings;
    }

    internal static IEnumerable<ScanSignal> Signals(IReadOnlyList<BuildWarning> warnings)
    {
        return warnings
            .GroupBy(warning => (warning.Code, Project: warning.Project.Length > 0 ? warning.Project : warning.File))
            .Select(group => new ScanSignal(
                TopicFor(group.Key.Code),
                $"warning-{group.Key.Code}",
                group.Key.Project,
                group.Count(),
                $"{group.First().Message} Examples: {string.Join(", ", group.Take(3).Select(Location))}"));
    }

    internal static string TopicFor(string code)
    {
        if (_deadCodeCodes.Contains(code))
        {
            return ScanTopics.DeadCode;
        }
        return code.StartsWith("NU", StringComparison.OrdinalIgnoreCase) ? ScanTopics.DependencyHygiene : ScanTopics.BuildWarnings;
    }

    private static string Location(BuildWarning warning)
    {
        return warning.Line is null ? warning.File : $"{warning.File}:{warning.Line}";
    }

    private static string Relative(string path, string root)
    {
        if (path.Length == 0 || !Path.IsPathFullyQualified(path))
        {
            return path.Replace('\\', '/');
        }
        var relative = Path.GetRelativePath(root, path);
        return (relative.StartsWith("..", StringComparison.Ordinal) ? path : relative).Replace('\\', '/');
    }
}
