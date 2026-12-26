namespace Starlights.Integration.Drivers.Files;

/// <summary>
/// Mutable private-file fixtures owned by one integration test.
/// </summary>
public sealed class FileDriverContext
{
    /// <summary>
    /// Gets the isolated in-memory content store.
    /// </summary>
    public TestFileContentStore Content { get; } = new();

    /// <summary>
    /// Gets metadata-save failure injection.
    /// </summary>
    public FailingFileSaveInterceptor PersistenceFailure { get; } = new();

    /// <summary>
    /// Gets metadata-delete failure injection.
    /// </summary>
    public FailingFileDeleteInterceptor DeletionFailure { get; } = new();
}
