namespace Starlights.Integration;

public sealed class TestConstants
{
    /// <summary>
    /// The default per-test budget, in milliseconds, for integration and acceptance tests.
    /// See the integration-testing standard for when a test may declare a longer budget.
    /// </summary>
    public const int Timeout = 120_000;
}
