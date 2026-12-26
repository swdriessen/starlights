namespace Starlights.Integration;

/// <summary>
/// Registers Starlights Aspire AppHost integration hosting.
/// </summary>
public static class StarlightsAspireAppHostExtensions
{
    /// <summary>Registers the Starlights Aspire AppHost factory.</summary>
    public static IntegrationHostBuilder WithStarlightsAspireAppHost(this IntegrationHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder.WithStarlightsAspireAppHost(new StarlightsAspireAppHostIntegrationHostFactory());
    }
}
