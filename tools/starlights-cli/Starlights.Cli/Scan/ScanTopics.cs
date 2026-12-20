namespace Starlights.Cli.Scan;

internal static class ScanTopics
{
    internal const string CodeQuality = "code-quality";
    internal const string ObsoleteTests = "obsolete-tests";
    internal const string SlowTests = "slow-tests";
    internal const string Performance = "performance";
    internal const string Documentation = "documentation";
    internal const string BuildWarnings = "build-warnings";
    internal const string FrontendLint = "frontend-lint";
    internal const string DeadCode = "dead-code";
    internal const string DependencyHygiene = "dependency-hygiene";
    internal const string AgentWorkflowDocs = "agent-workflow-docs";
    internal const string TestCoverageGaps = "test-coverage-gaps";

    internal static IReadOnlyList<string> All { get; } =
    [
        CodeQuality, ObsoleteTests, SlowTests, Performance, Documentation, BuildWarnings,
        FrontendLint, DeadCode, DependencyHygiene, AgentWorkflowDocs, TestCoverageGaps
    ];
}
