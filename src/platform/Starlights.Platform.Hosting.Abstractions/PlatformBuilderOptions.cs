using System.Reflection;

namespace Starlights.Platform.Hosting;

public class PlatformBuilderOptions
{
    private readonly List<Type> _components = [];

    /// <summary>
    /// Gets or sets a value indicating whether to enable discovery of platform modules and extensions. (default: true)
    /// </summary>
    public bool IsDiscoveryEnabled { get; set; } = true;

    /// <summary>
    /// Gets the list of additional assemblies to be loaded for the platform.
    /// </summary>
    public List<Assembly> AdditionalAssemblies { get; } = [];

    /// <summary>
    /// Gets the explicitly selected components.
    /// </summary>
    public IReadOnlyList<Type> Components => _components.AsReadOnly();

    /// <summary>
    /// Selects a component for both platform lifecycle phases.
    /// </summary>
    public void AddComponent<TComponent>() where TComponent : class, IExplicitPlatformComponent, new()
    {
        var type = typeof(TComponent);
        if (_components.Contains(type))
        {
            throw new InvalidOperationException($"Platform component '{type.FullName}' was selected more than once.");
        }

        _components.Add(type);
    }
}
