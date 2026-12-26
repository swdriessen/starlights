using Starlights.Cli.Scan;

namespace Starlights.Cli.Tests;

[TestClass]
public sealed class ScanTests
{
    [TestMethod]
    public void Options_SelectBaselineAndValidateValues()
    {
        // act / assert
        Assert.AreEqual(new ScanOptions(ScanOptions.RunTests, null, 14, false, null), ParseOptions(["scan"]));
        Assert.AreEqual(new ScanOptions(ScanOptions.BuildOnly, null, 30, true, "out"),
            ParseOptions(["scan", "--no-tests", "--since-days", "30", "--dependencies", "--output", "out"]));
        Assert.AreEqual(new ScanOptions(ScanOptions.ReuseBenchmark, "run", 14, false, null), ParseOptions(["scan", "--benchmark", "run"]));
        Assert.AreEqual(new ScanOptions(ScanOptions.RunTests, null, 30, false, null), ParseOptions(["scan", "--since-days=30"]));
    }

    [TestMethod]
    [DataRow("--no-tests", "--benchmark", "run")]
    [DataRow("--since-days", "0")]
    [DataRow("--since-days", "366")]
    [DataRow("--benchmark")]
    [DataRow("--output", "--no-tests")]
    [DataRow("--unknown")]
    public void Options_RejectInvalidCombinations(params string[] args)
    {
        // act / assert
        Assert.ThrowsExactly<ArgumentException>(() => ParseOptions(["scan", .. args]));
    }

    private static ScanOptions ParseOptions(string[] args)
    {
        var parser = new CliParser();
        var result = parser.Root.Parse(args);
        if (result.Errors.Count > 0)
        {
            throw new ArgumentException(result.Errors[0].Message);
        }
        return parser.GetScanOptions(result);
    }

    [TestMethod]
    public void BuildWarnings_DeduplicateSummaryLinesAndGroupByCodeAndProject()
    {
        // arrange
        var root = Path.GetFullPath("repo");
        var file = Path.Combine(root, "src", "A.cs");
        var project = Path.Combine(root, "src", "A.csproj");
        var log = $"""
            {file}(3,5): warning CS8618: Non-nullable property 'Name'. [{project}]
            {file}(9,1): warning CS8618: Non-nullable property 'Id'. [{project}]
            {file}(12,9): warning IDE0051: Private member 'X' is unused [{project}]
            {project} : warning NU1506: Duplicate 'PackageVersion' items found. [{project}]
            Warning summary:
            {file}(3,5): warning CS8618: Non-nullable property 'Name'. [{project}]
            """;

        // act
        var warnings = BuildWarnings.Parse(log, root);
        var signals = BuildWarnings.Signals(warnings).ToDictionary(signal => signal.Kind);

        // assert
        Assert.HasCount(4, warnings);
        Assert.AreEqual("src/A.cs", warnings[0].File);
        Assert.AreEqual(3, warnings[0].Line);
        Assert.AreEqual(2, signals["warning-CS8618"].Metric);
        Assert.AreEqual("src/A.csproj", signals["warning-CS8618"].Location);
        Assert.AreEqual(ScanTopics.BuildWarnings, signals["warning-CS8618"].Topic);
        Assert.AreEqual(ScanTopics.DeadCode, signals["warning-IDE0051"].Topic);
        Assert.AreEqual(ScanTopics.DependencyHygiene, signals["warning-NU1506"].Topic);
    }

    [TestMethod]
    public void MarkdownLinks_ReportMissingTargetsAndAnchorsOutsideCode()
    {
        // arrange
        var root = Directory.CreateTempSubdirectory("scout-links-").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "docs"));
            Directory.CreateDirectory(Path.Combine(root, ".agents"));
            File.WriteAllText(Path.Combine(root, "docs", "target.md"), "# Title\n## Setup & run\n## Setup & run\n```\n## Fenced\n```\n");
            File.WriteAllText(Path.Combine(root, "docs", "source.md"), """
                [ok](target.md#setup--run-1) [ok](target.md#title) [web](https://example.com) [self](#local) [record](../.agent-work/x.md)
                [bad anchor](target.md#fenced) [missing](missing.md) `[code](missing.md)`
                ```
                [fenced](missing.md)
                ```
                [ref]: ./target.md#nope
                <a id="local"></a>
                """);
            File.WriteAllText(Path.Combine(root, ".agents", "skill.md"), "[gone](../nowhere.md)\n");

            // act
            var signals = MarkdownLinks.Signals(root, ["docs/source.md", "docs/target.md", ".agents/skill.md"]).ToArray();

            // assert
            AssertSameItems(
                new[] { "docs/source.md:2 target.md#fenced", "docs/source.md:2 missing.md", "docs/source.md:6 ./target.md#nope", ".agents/skill.md:1 ../nowhere.md" },
                signals.Select(signal => $"{signal.Location} {signal.Detail[..signal.Detail.IndexOf(':')]}").ToArray());
            Assert.AreEqual(ScanTopics.AgentWorkflowDocs, signals.Single(signal => signal.Location.StartsWith(".agents")).Topic);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [TestMethod]
    public void MarkdownLinks_ReportTargetsWhoseCaseDiffersFromTheFileSystem()
    {
        // arrange
        var root = Directory.CreateTempSubdirectory("scout-case-").FullName;
        try
        {
            File.WriteAllText(Path.Combine(root, "Guide.md"), "# Guide\n");
            File.WriteAllText(Path.Combine(root, "source.md"), "[ok](Guide.md) [wrong case](guide.md)\n");

            // act
            var signal = MarkdownLinks.Signals(root, ["source.md"]).Single();

            // assert
            Assert.StartsWith("guide.md: target path case differs", signal.Detail);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [TestMethod]
    [DataRow("Setup & run", "setup--run")]
    [DataRow("`dotnet test` options", "dotnet-test-options")]
    [DataRow("[Linked](other.md) heading", "linked-heading")]
    [DataRow("Ünïcode_names 2", "ünïcode_names-2")]
    public void MarkdownLinks_SlugHeadingsLikeGitHub(string heading, string slug)
    {
        // act / assert
        Assert.AreEqual(slug, MarkdownLinks.Slug(heading));
    }

    [TestMethod]
    public void BenchmarkRun_ReadsCollapsedArraysAndReportsSlowSkippedAndModuleSignals()
    {
        // arrange
        const string runJson = """
            {
              "SchemaVersion": 1, "Status": "Failed", "Error": "Test execution failed.",
              "Build": { "ExitCode": 0, "Seconds": 40.5 }, "Test": { "ExitCode": 1, "Seconds": 90.25 },
              "Modules": { "Name": "Module.Tests", "Seconds": 88 },
              "Tests": [
                { "Module": "Module.Tests", "Class": "A", "Name": "Slow", "Seconds": 12.5, "Outcome": "Passed" },
                { "Module": "Module.Tests", "Class": "A", "Name": "Fast", "Seconds": 0.2, "Outcome": "Passed" },
                { "Module": "Module.Tests", "Class": "A", "Name": "Off", "Seconds": 0, "Outcome": "Skipped" },
                { "Module": "Module.Tests", "Class": "A", "Name": "Broken", "Seconds": 1, "Outcome": "Failed" }
              ]
            }
            """;

        // act
        var run = BenchmarkRun.Read(runJson);
        var signals = BenchmarkRun.Signals(run).Select(signal => $"{signal.Kind} {signal.Location}").ToArray();

        // assert
        Assert.IsTrue(run.BuildPassed);
        Assert.IsFalse(run.Passed);
        Assert.AreEqual(40.5, run.BuildSeconds);
        AssertSameItems(["slow-test A.Slow", "skipped-test A.Off", "slow-test-module Module.Tests"], signals);
    }

    [TestMethod]
    [DataRow(ScanOptions.RunTests, "passed", "passed", "completed")]
    [DataRow(ScanOptions.BuildOnly, "passed", "not-run", "completed")]
    [DataRow(ScanOptions.RunTests, "passed", "not-run", "incomplete")]
    [DataRow(ScanOptions.ReuseBenchmark, "passed", "not-run", "incomplete")]
    [DataRow(ScanOptions.RunTests, "passed", "failed", "baseline-failed")]
    [DataRow(ScanOptions.BuildOnly, "failed", "not-run", "baseline-failed")]
    public void Status_CountsMissingTestsAsGreenOnlyForBuildOnlyScans(string mode, string build, string tests, string status)
    {
        // arrange
        var baseline = new ScanBaseline { Mode = mode, Build = build, Tests = tests };

        // act / assert
        Assert.AreEqual(status, RepositoryScan.StatusOf(baseline));
    }

    [TestMethod]
    public void GitActivity_CountsCommitsPerPath()
    {
        // arrange
        const string log = "commit\n\nsrc/A.cs\nsrc/B.cs\ncommit\n\nsrc/A.cs\n";

        // act
        var churn = GitActivity.ParseChurn(log);

        // assert
        Assert.AreEqual(2, churn["src/A.cs"]);
        Assert.AreEqual(1, churn["src/B.cs"]);
        Assert.HasCount(2, churn);
    }

    [TestMethod]
    public void TestGaps_ReportProjectsWithoutTestsAndChangesWithoutTestChanges()
    {
        // arrange
        string[] files =
        [
            "src/A/A.csproj", "src/A/One.cs", "src/A.Tests/A.Tests.csproj", "src/A.Tests/OneTests.cs",
            "src/B/B.csproj", "src/B/Two.cs", "src/B.Tests/B.Tests.csproj", "src/B.Tests/TwoTests.cs",
            "src/C/C.csproj", "src/C/Three.cs"
        ];
        var churn = new Dictionary<string, int> { ["src/A/One.cs"] = 3, ["src/B/Two.cs"] = 1, ["src/B.Tests/TwoTests.cs"] = 1 };

        // act
        var signals = GitActivity.TestGapSignals(files, churn, 14).ToArray();

        // assert
        AssertSameItems(
            new[] { "changed-without-tests src/A", "no-test-project src/C" },
            signals.Select(signal => $"{signal.Kind} {signal.Location}").ToArray());
    }

    [TestMethod]
    [DataRow("A.Tests", "A", true)]
    [DataRow("A.Integration.Tests", "A", true)]
    [DataRow("Modules.Characters.Tests", "Modules.Characters.Domain", true)]
    [DataRow("Modules.Characters.Tests", "Modules.CharactersExtra", false)]
    [DataRow("Starlights.Integration.Tests", "Starlights.Platform", false)]
    public void TestGaps_MatchNamesakeAndModuleLevelTestProjects(string testProject, string project, bool covers)
    {
        // act / assert
        Assert.AreEqual(covers, GitActivity.Covers(testProject, project));
    }

    [TestMethod]
    public void SourceMarkers_FlagDisabledTestsOnlyInTestCode()
    {
        // arrange
        string[] lines = ["[TestMethod, Ignore]", "[Obsolete(\"old\")]", "// TODO: remove", "var text = \"[Obsolete] TODO\";"];

        // act
        var test = SourceMarkers.Inspect("src/A.Tests/ATests.cs", lines).Select(signal => signal.Kind).ToArray();
        var production = SourceMarkers.Inspect("src/A/A.cs", lines).Select(signal => signal.Kind).ToArray();

        // assert
        AssertSameItems(new[] { "disabled-test", "obsolete-member", "work-marker" }, test);
        AssertSameItems(new[] { "obsolete-member", "work-marker" }, production);
    }

    [TestMethod]
    public void ExternalReports_GroupLintRulesAndRankVulnerabilities()
    {
        // arrange
        const string oxlint = """
            { "diagnostics": [
              { "code": "eslint(no-unused-vars)", "filename": "apps/a.ts", "message": "unused" },
              { "code": "eslint(no-unused-vars)", "filename": "apps/b.ts", "message": "unused" } ] }
            """;
        const string nuget = """
            { "projects": [ { "path": "a.csproj", "frameworks": [ { "framework": "net11.0",
              "transitivePackages": [ { "id": "Pkg", "resolvedVersion": "1.0.0",
                "vulnerabilities": [ { "severity": "Moderate", "advisoryurl": "u1" }, { "severity": "High", "advisoryurl": "u2" } ] } ] } ] } ] }
            """;

        // act
        var lint = ExternalReports.OxlintSignals(oxlint).Single();
        var vulnerability = ExternalReports.NuGetSignals(nuget, vulnerable: true).Single();

        // assert
        Assert.AreEqual(2, lint.Metric);
        Assert.AreEqual("eslint(no-unused-vars)", lint.Location);
        Assert.AreEqual("vulnerable-package", vulnerability.Kind);
        Assert.AreEqual(3, vulnerability.Metric);
    }

    [TestMethod]
    public void NpmOutdated_IgnoresLocalWorkspacePackages()
    {
        // arrange
        const string outdated = """
            {
              "vite": { "current": "8.3.8", "wanted": "8.4.4", "latest": "8.4.4" },
              "ui-framework": [ { "current": "0.0.1", "wanted": "0.1.3", "latest": "0.1.3" } ]
            }
            """;

        // act
        var signal = ExternalReports.NpmOutdatedSignals(outdated, new HashSet<string> { "ui-framework" }).Single();

        // assert
        Assert.AreEqual("vite", signal.Location);
    }

    [TestMethod]
    public void Summary_RanksWithinEachKindAndListsVulnerabilitiesFirst()
    {
        // arrange
        ScanSignal[] signals =
        [
            new(ScanTopics.DependencyHygiene, "outdated-npm-package", "big", 6, ""),
            new(ScanTopics.DependencyHygiene, "outdated-npm-package", "small", 1, ""),
            new(ScanTopics.DependencyHygiene, "vulnerable-package", "risky", 3, "")
        ];

        // act
        var rows = ScanSummary.Rows(signals).Select(signal => signal.Location).ToArray();

        // assert
        Assert.AreSequenceEqual(new[] { "risky", "big", "small" }, rows);
    }

    private static void AssertSameItems(IEnumerable<string> expected, IEnumerable<string> actual)
    {
        Assert.AreSequenceEqual(expected.Order(StringComparer.Ordinal).ToArray(), actual.Order(StringComparer.Ordinal).ToArray());
    }
}