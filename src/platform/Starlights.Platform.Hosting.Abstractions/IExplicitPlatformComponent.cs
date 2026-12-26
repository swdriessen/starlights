namespace Starlights.Platform.Hosting;

/// <summary>
/// Defines a platform component that must be selected explicitly for both lifecycle phases.
/// </summary>
public interface IExplicitPlatformComponent : IPlatformServiceComponent, IPlatformApplicationComponent
{
}
