using System.Text.RegularExpressions;

namespace Starlights.Cli.Scan;

/// <summary>Line-based markers and file sizes in tracked source files.</summary>
internal static partial class SourceMarkers
{
    internal const int LargeFileLines = 400;

    private static readonly HashSet<string> _sourceExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".cs", ".ts", ".tsx", ".js", ".mjs", ".ps1", ".css"
    };

    [GeneratedRegex(@"(?://|/\*|^\s*\*|^\s*#|<!--).*\b(?:TODO|FIXME|HACK)\b")]
    private static partial Regex WorkMarker();

    [GeneratedRegex(@"^\s*\[\s*(?:[\w.]+(?:\([^)]*\))?\s*,\s*)*Ignore\b|\bAssert\.Inconclusive\(|\b(?:it|test|describe)\.(?:skip|todo)\(|\bx(?:it|describe)\(")]
    private static partial Regex DisabledTest();

    [GeneratedRegex(@"^\s*\[\s*(?:[\w.]+(?:\([^)]*\))?\s*,\s*)*Obsolete\b")]
    private static partial Regex ObsoleteAttribute();

    internal static bool IsSource(string path)
    {
        var normalized = path.Replace('\\', '/');
        return _sourceExtensions.Contains(Path.GetExtension(normalized))
            && !normalized.Contains("/node_modules/", StringComparison.OrdinalIgnoreCase)
            && !normalized.Contains("/dist/", StringComparison.OrdinalIgnoreCase)
            && !normalized.Contains("/generated/", StringComparison.OrdinalIgnoreCase)
            && !normalized.Contains("/Migrations/", StringComparison.Ordinal)
            && !normalized.EndsWith(".d.ts", StringComparison.OrdinalIgnoreCase)
            && !normalized.EndsWith(".Designer.cs", StringComparison.OrdinalIgnoreCase)
            && !normalized.EndsWith(".g.cs", StringComparison.OrdinalIgnoreCase)
            && !normalized.EndsWith("ModelSnapshot.cs", StringComparison.Ordinal);
    }

    internal static bool IsTest(string path)
    {
        var normalized = path.Replace('\\', '/');
        return normalized.Split('/').Any(segment => segment.EndsWith(".Tests", StringComparison.Ordinal)
                || segment.Contains(".Tests.", StringComparison.Ordinal) || segment == "tests")
            || Regex.IsMatch(normalized, @"\.(?:test|spec)\.[cm]?[jt]sx?$");
    }

    internal static IEnumerable<ScanSignal> Inspect(string path, IReadOnlyList<string> lines)
    {
        if (lines.Count >= LargeFileLines)
        {
            yield return new ScanSignal(ScanTopics.CodeQuality, "large-file", path, lines.Count,
                $"{lines.Count} lines; review for mixed responsibilities against the applicable standard.");
        }
        var isTest = IsTest(path);
        var isCSharp = path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase);
        for (var index = 0; index < lines.Count; index++)
        {
            var line = lines[index];
            var location = $"{path}:{index + 1}";
            if (WorkMarker().IsMatch(line))
            {
                yield return new ScanSignal(ScanTopics.CodeQuality, "work-marker", location, 1, line.Trim());
            }
            if (isTest && DisabledTest().IsMatch(line))
            {
                yield return new ScanSignal(ScanTopics.ObsoleteTests, "disabled-test", location, 1, line.Trim());
            }
            if (isCSharp && ObsoleteAttribute().IsMatch(line))
            {
                yield return new ScanSignal(ScanTopics.DeadCode, "obsolete-member", location, 1, line.Trim());
            }
        }
    }

    internal static IEnumerable<ScanSignal> Signals(string root, IEnumerable<string> trackedFiles)
    {
        foreach (var file in trackedFiles.Where(IsSource))
        {
            var fullPath = Path.Combine(root, file);
            if (!File.Exists(fullPath))
            {
                continue;
            }
            foreach (var signal in Inspect(file, File.ReadAllLines(fullPath)))
            {
                yield return signal;
            }
        }
    }
}
