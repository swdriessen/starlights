using System.Collections.Concurrent;
using Starlights.Modules.FileManagement.Storage;

namespace Starlights.Integration.Drivers.Files;

/// <summary>
/// Isolated private-file bytes with deletion failure injection.
/// </summary>
public sealed class TestFileContentStore : IFileContentStore
{
    private readonly ConcurrentDictionary<Guid, byte[]> _files = [];
    /// <summary>
    /// Gets the number of retained files.
    /// </summary>
    public int Count => _files.Count;

    /// <summary>
    /// Gets or sets whether the next deletion fails.
    /// </summary>
    public bool FailNextDeletion { get; set; }

    /// <inheritdoc />
    public Task UploadAsync(Guid id, byte[] bytes, string contentType, CancellationToken cancellationToken)
    {
        _files[id] = bytes.ToArray();
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<Stream> OpenReadAsync(Guid id, CancellationToken cancellationToken)
    {
        return Task.FromResult<Stream>(new MemoryStream(_files[id], writable: false));
    }

    /// <inheritdoc />
    public Task DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        if (FailNextDeletion)
        {
            FailNextDeletion = false;
            throw new IOException("Simulated storage outage.");
        }
        _files.TryRemove(id, out _);
        return Task.CompletedTask;
    }
}
