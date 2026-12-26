namespace Starlights.Integration;

/// <summary>
/// Owns the unique temporary data directory shared by the hosts in one integration test.
/// </summary>
public sealed class IntegrationTestEnvironment : IAsyncDisposable
{
    private bool _disposed;

    /// <summary>
    /// Creates a test environment and its temporary data directory.
    /// </summary>
    /// <param name="temporaryDataRoot">An optional root directory for test data.</param>
    public IntegrationTestEnvironment(string? temporaryDataRoot = null)
    {
        UniqueIntegrationIdentifier = Guid.NewGuid().ToString("N")[..12];
        var root = string.IsNullOrWhiteSpace(temporaryDataRoot)
            ? Path.Combine(Path.GetTempPath(), "Starlights", "Integration")
            : Path.GetFullPath(temporaryDataRoot);
        DataDirectory = Path.Combine(root, UniqueIntegrationIdentifier);
        Directory.CreateDirectory(DataDirectory);
    }

    /// <summary>
    /// Gets the stable identifier shared by hosts built for this test.
    /// </summary>
    public string UniqueIntegrationIdentifier
    {
        get;
    }

    /// <summary>
    /// Gets the temporary data directory shared by hosts built for this test.
    /// </summary>
    public string DataDirectory
    {
        get;
    }

    internal void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
    }

    /// <summary>
    /// Deletes the data directory owned by this environment.
    /// </summary>
    public ValueTask DisposeAsync()
    {
        if (!_disposed)
        {
            if (Directory.Exists(DataDirectory))
            {
                Directory.Delete(DataDirectory, recursive: true);
            }

            _disposed = true;
        }

        return ValueTask.CompletedTask;
    }
}
