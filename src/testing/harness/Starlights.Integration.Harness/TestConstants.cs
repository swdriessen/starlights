namespace Starlights.Integration;

public sealed class TestConstants
{
    /// <summary>
    /// The default per-test budget, in milliseconds, for integration and acceptance tests.
    /// See the integration-testing standard for when a test may declare a longer budget.
    /// </summary>
    public const int Timeout = 120_000;

    /// <summary>
    /// The extended per-test budget, in milliseconds, for integration and acceptance tests that require more time. 
    /// Using aspire and playwright may require this longer timeout.
    /// </summary>
    public const int ExtendedTimeout = 300_000;
}
