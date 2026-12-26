#pragma warning disable IDE0130 // Namespace does not match folder structure
namespace Starlights.AppHost.Extensions;
#pragma warning restore IDE0130 // Namespace does not match folder structure

public static class IntegrationContextExtensions
{
    public static IResourceBuilder<T> ConfigureWhen<T>(this IResourceBuilder<T> resource, bool condition, Action<IResourceBuilder<T>> configure)
        where T : IResource
    {
        if (condition)
        {
            configure(resource);
        }

        return resource;
    }
}

internal class IntegrationContext
{
    private readonly string[] _args;

    public IntegrationContext(string[] args)
    {
        Mode = args.Contains("--integration-testing")
            ? IntegrationMode.IntegrationTesting
            : args.Contains("--verification") ? IntegrationMode.IntegrationTesting : IntegrationMode.Normal;

        _args = args;
    }

    public IntegrationMode Mode { get; set; } = IntegrationMode.Normal;

    public bool IsNormalMode => Mode == IntegrationMode.Normal;
    public bool IsIntegrationMode => Mode == IntegrationMode.IntegrationTesting;

    public string[] SanitizeArgs()
    {
        return _args
            .Where(arg => !string.Equals(arg, "--integration-testing", StringComparison.Ordinal))
            .Where(arg => !string.Equals(arg, "--verification", StringComparison.Ordinal))
            .ToArray();
    }
}

internal enum IntegrationMode
{
    Normal,
    IntegrationTesting
}
