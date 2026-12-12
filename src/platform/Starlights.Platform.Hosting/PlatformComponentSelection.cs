namespace Starlights.Platform.Hosting;

internal sealed class PlatformComponentSelection(IEnumerable<Type> components)
{
    private int _applicationStarted;

    public IReadOnlyList<Type> Components { get; } = Array.AsReadOnly(components.ToArray());

    public void BeginApplication()
    {
        if (Interlocked.Exchange(ref _applicationStarted, 1) != 0)
        {
            throw new InvalidOperationException("Explicit platform components have already been applied to this host.");
        }
    }
}
