namespace Starlights.Cli.Scan;

internal static class GitActivity
{
    private const int _maxChurnFiles = 25;

    internal static async Task<string> GitAsync(string root, CancellationToken cancellationToken, params string[] arguments)
    {
        var output = await ProcessRunner.RunAsync(
            new ProcessRequest("git", ["-c", "core.quotepath=false", "--no-pager", .. arguments], root), cancellationToken);
        if (output.ExitCode != 0)
        {
            throw new InvalidOperationException($"git {arguments[0]} failed: {output.StandardError.Trim()}");
        }
        return output.StandardOutput;
    }

    internal static async Task<IReadOnlyList<string>> TrackedFilesAsync(string root, CancellationToken cancellationToken)
    {
        var output = await GitAsync(root, cancellationToken, "ls-files", "--cached", "--others", "--exclude-standard", "-z");
        return output.Split('\0', StringSplitOptions.RemoveEmptyEntries).Select(path => path.Trim('\r', '\n')).Distinct().ToArray();
    }

    /// <summary>Counts non-merge commits per path in the window; paths no longer present are dropped by the caller.</summary>
    internal static Dictionary<string, int> ParseChurn(string log)
    {
        var churn = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var line in log.Split('\n').Select(line => line.Trim()))
        {
            if (line.Length == 0 || line == "commit")
            {
                continue;
            }
            churn[line] = churn.GetValueOrDefault(line) + 1;
        }
        return churn;
    }

    internal static async Task<Dictionary<string, int>> ChurnAsync(string root, int sinceDays, CancellationToken cancellationToken)
    {
        return ParseChurn(await GitAsync(root, cancellationToken,
            "log", $"--since={sinceDays}.days.ago", "--no-merges", "--name-only", "--format=tformat:commit"));
    }

    internal static IEnumerable<ScanSignal> ChurnSignals(Dictionary<string, int> churn, ISet<string> trackedFiles, int sinceDays)
    {
        return churn
            .Where(entry => trackedFiles.Contains(entry.Key) && SourceMarkers.IsSource(entry.Key))
            .OrderByDescending(entry => entry.Value).ThenBy(entry => entry.Key, StringComparer.Ordinal)
            .Take(_maxChurnFiles)
            .Select(entry => new ScanSignal(ScanTopics.CodeQuality, "recent-churn", entry.Key, entry.Value,
                $"{entry.Value} commits in {sinceDays} days; review recent changes for cleanup and standards adherence."));
    }

    internal static IEnumerable<ScanSignal> TestGapSignals(IReadOnlyCollection<string> trackedFiles, Dictionary<string, int> churn, int sinceDays)
    {
        var projects = trackedFiles.Where(path => path.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))
            .Select(path => (Name: Path.GetFileNameWithoutExtension(path), Directory: DirectoryOf(path), IsTest: SourceMarkers.IsTest(path)))
            .ToArray();
        var directories = projects.Select(project => project.Directory).ToArray();
        var sourceOwners = trackedFiles.Where(path => path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
            .Select(path => OwningProject(path, directories)).ToArray();
        var changedOwners = churn.Keys.Where(path => path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
            .Select(path => OwningProject(path, directories)).ToArray();
        foreach (var project in projects.Where(project => !project.IsTest))
        {
            var tests = projects.Where(test => test.IsTest && Covers(test.Name, project.Name)).ToArray();
            var sources = sourceOwners.Count(owner => owner == project.Directory);
            if (tests.Length == 0)
            {
                yield return new ScanSignal(ScanTopics.TestCoverageGaps, "no-test-project", project.Directory, sources,
                    $"{project.Name} has {sources} C# files and no matching {project.Name}.Tests project.");
                continue;
            }
            var changedSources = changedOwners.Count(owner => owner == project.Directory);
            var changedTests = changedOwners.Count(owner => tests.Any(test => owner == test.Directory));
            if (changedSources > 0 && changedTests == 0)
            {
                yield return new ScanSignal(ScanTopics.TestCoverageGaps, "changed-without-tests", project.Directory, changedSources,
                    $"{changedSources} C# file changes in {sinceDays} days; no changes in {string.Join(", ", tests.Select(test => test.Name))}.");
            }
        }
    }

    /// <summary>
    /// A test project covers its namesake (A.Tests covers A) and, as a module-level suite, the projects below its base
    /// (Modules.Characters.Tests covers Modules.Characters.Domain). Single-segment bases such as Starlights are too broad.
    /// </summary>
    internal static bool Covers(string testProject, string project)
    {
        if (testProject.StartsWith(project + ".", StringComparison.Ordinal))
        {
            return true;
        }
        var segments = testProject.Split('.').ToList();
        while (segments.Count > 0 && segments[^1] is "Tests" or "Integration" or "Unit")
        {
            segments.RemoveAt(segments.Count - 1);
        }
        var testBase = string.Join('.', segments);
        return segments.Count >= 2 && (project == testBase || project.StartsWith(testBase + ".", StringComparison.Ordinal));
    }

    private static string DirectoryOf(string path)
    {
        var index = path.LastIndexOf('/');
        return index < 0 ? "" : path[..index];
    }

    private static string? OwningProject(string path, IEnumerable<string> projectDirectories)
    {
        return projectDirectories
            .Where(directory => directory.Length == 0 || path.StartsWith(directory + "/", StringComparison.Ordinal))
            .OrderByDescending(directory => directory.Length)
            .FirstOrDefault();
    }
}
