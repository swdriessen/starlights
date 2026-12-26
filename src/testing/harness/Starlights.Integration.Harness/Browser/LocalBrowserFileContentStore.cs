using Starlights.Modules.FileManagement.Storage;

namespace Starlights.Integration.Browser;

internal sealed class LocalBrowserFileContentStore : IFileContentStore
{
    private readonly string _directory;

    public LocalBrowserFileContentStore(string dataDirectory)
    {
        _directory = Path.Combine(dataDirectory, "private-files");
        Directory.CreateDirectory(_directory);
    }

    public Task UploadAsync(Guid id, byte[] bytes, string contentType, CancellationToken cancellationToken)
    {
        return File.WriteAllBytesAsync(Path.Combine(_directory, id.ToString("N")), bytes, cancellationToken);
    }

    public Task<Stream> OpenReadAsync(Guid id, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult<Stream>(File.OpenRead(Path.Combine(_directory, id.ToString("N"))));
    }

    public Task DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        File.Delete(Path.Combine(_directory, id.ToString("N")));
        return Task.CompletedTask;
    }
}
