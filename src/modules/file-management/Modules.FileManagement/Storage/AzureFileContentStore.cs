using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;

namespace Starlights.Modules.FileManagement.Storage;

internal sealed class AzureFileContentStore(BlobContainerClient container) : IFileContentStore
{
    /// <summary>
    /// Uploads file content to the blob container.
    /// </summary>
    /// <param name="id">The file identifier used as the blob name.</param>
    /// <param name="bytes">The content to upload.</param>
    /// <param name="contentType">The content type stored with the blob.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>A task representing the upload operation.</returns>
    public async Task UploadAsync(Guid id, byte[] bytes, string contentType, CancellationToken cancellationToken)
    {
        using var content = new MemoryStream(bytes, writable: false);
        await container.GetBlobClient(id.ToString("N")).UploadAsync(content,
            new BlobUploadOptions { HttpHeaders = new BlobHttpHeaders { ContentType = contentType } }, cancellationToken);
    }

    /// <summary>
    /// Opens a stream for reading file content from the blob container.
    /// </summary>
    /// <param name="id">The file identifier used as the blob name.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>A task containing the content stream.</returns>
    public async Task<Stream> OpenReadAsync(Guid id, CancellationToken cancellationToken)
    {
        return (await container.GetBlobClient(id.ToString("N")).DownloadStreamingAsync(cancellationToken: cancellationToken)).Value.Content;
    }

    /// <summary>
    /// Deletes file content from the blob container if it exists.
    /// </summary>
    /// <param name="id">The file identifier used as the blob name.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>A task representing the delete operation.</returns>
    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        await container.GetBlobClient(id.ToString("N")).DeleteIfExistsAsync(cancellationToken: cancellationToken);
    }
}
