using System.Text.Json;

namespace Starlights.Cli.Scan;

/// <summary>Parses JSON reports from oxlint, dotnet list package and npm outdated.</summary>
internal static class ExternalReports
{
    internal static IEnumerable<ScanSignal> OxlintSignals(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var diagnostics = root.ValueKind == JsonValueKind.Array ? root : root.GetProperty("diagnostics");
        return diagnostics.EnumerateArray()
            .Select(diagnostic => (
                Code: Text(diagnostic, "code") ?? "unknown",
                File: (Text(diagnostic, "filename") ?? "").Replace('\\', '/'),
                Message: Text(diagnostic, "message") ?? ""))
            .GroupBy(diagnostic => diagnostic.Code)
            .Select(group => new ScanSignal(ScanTopics.FrontendLint, "lint-rule", group.Key, group.Count(),
                $"{group.First().Message} Files: {string.Join(", ", group.Select(item => item.File).Distinct().Take(3))}"))
            .ToArray();
    }

    internal static IEnumerable<ScanSignal> NuGetSignals(string json, bool vulnerable)
    {
        using var document = JsonDocument.Parse(json);
        var packages = new Dictionary<string, (int Projects, string Detail, double Severity)>(StringComparer.OrdinalIgnoreCase);
        foreach (var project in Array(document.RootElement, "projects"))
        {
            foreach (var package in Array(project, "frameworks").SelectMany(framework =>
                         Array(framework, "topLevelPackages").Concat(Array(framework, "transitivePackages"))))
            {
                var id = Text(package, "id") ?? "unknown";
                var severity = vulnerable ? Array(package, "vulnerabilities").Select(item => SeverityRank(Text(item, "severity"))).DefaultIfEmpty(0).Max() : 0;
                var detail = vulnerable
                    ? $"{Text(package, "resolvedVersion")} has {string.Join(", ", Array(package, "vulnerabilities").Select(item => $"{Text(item, "severity")} {Text(item, "advisoryurl")}"))}"
                    : $"{Text(package, "resolvedVersion")} -> {Text(package, "latestVersion")}";
                var current = packages.GetValueOrDefault(id);
                packages[id] = (current.Projects + 1, detail, Math.Max(current.Severity, severity));
            }
        }
        return packages.Select(entry => vulnerable
            ? new ScanSignal(ScanTopics.DependencyHygiene, "vulnerable-package", entry.Key, entry.Value.Severity, entry.Value.Detail)
            : new ScanSignal(ScanTopics.DependencyHygiene, "outdated-package", entry.Key, entry.Value.Projects,
                $"{entry.Value.Detail} in {entry.Value.Projects} project/framework entries.")).ToArray();
    }

    internal static IEnumerable<ScanSignal> NpmOutdatedSignals(string json, IReadOnlySet<string> workspacePackages)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }
        using var document = JsonDocument.Parse(json);
        return document.RootElement.EnumerateObject()
            .Where(package => !workspacePackages.Contains(package.Name))
            .Select(package =>
            {
                var entries = package.Value.ValueKind == JsonValueKind.Array ? package.Value.EnumerateArray().ToArray() : [package.Value];
                var first = entries[0];
                return new ScanSignal(ScanTopics.DependencyHygiene, "outdated-npm-package", package.Name, entries.Length,
                    $"{Text(first, "current")} -> wanted {Text(first, "wanted")}, latest {Text(first, "latest")}");
            })
            .ToArray();
    }

    private static double SeverityRank(string? severity)
    {
        return severity?.ToLowerInvariant() switch
        {
            "critical" => 4,
            "high" => 3,
            "moderate" => 2,
            "low" => 1,
            _ => 0
        };
    }

    private static IEnumerable<JsonElement> Array(JsonElement element, string name)
    {
        return element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Array
            ? value.EnumerateArray().ToArray()
            : [];
    }

    private static string? Text(JsonElement element, string name)
    {
        return element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
    }
}
