namespace Starlights.Integration;

/// <summary>
/// Registers Starlights application integration hosting.
/// </summary>
public static class StarlightsApplicationExtensions
{
    /// <summary>Registers the Starlights application factory.</summary>
    public static IntegrationHostBuilder WithStarlightsApplication(this IntegrationHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder.WithStarlightsApplication(new StarlightsApplicationIntegrationHostFactory());
    }
}
