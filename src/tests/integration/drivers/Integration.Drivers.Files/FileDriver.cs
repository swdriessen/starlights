using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Starlights.Integration.Authentication;
using Starlights.Integration.Extensions;
using Starlights.Modules.FileManagement.Data;
using Starlights.Modules.FileManagement.Features;
using Starlights.Modules.FileManagement.Storage;

namespace Starlights.Integration.Drivers.Files;

/// <summary>
/// Raw clients and failure-injection fixtures for private-file transport tests.
/// </summary>
public sealed class FileDriver(IntegrationHost host, FileDriverContext context, BrowserRequestHandler writes) : IDriver
{
    /// <summary>
    /// Gets the test-owned content store.
    /// </summary>
    public TestFileContentStore Content => context.Content;

    /// <summary>
    /// Gets metadata-save failure injection.
    /// </summary>
    public FailingFileSaveInterceptor PersistenceFailure => context.PersistenceFailure;

    /// <summary>
    /// Gets metadata-delete failure injection.
    /// </summary>
    public FailingFileDeleteInterceptor DeletionFailure => context.DeletionFailure;

    /// <summary>
    /// Attaches failure injection without replacing harness-owned storage or host lifetime.
    /// </summary>
    public static void ConfigureServices(IntegrationHostBuilder builder, FileDriverContext context)
    {
        builder.ConfigureServices(services =>
        {
            services.ConfigureDbContext<FileManagementContext>(options =>
                options.AddInterceptors(context.PersistenceFailure, context.DeletionFailure));
            services.RemoveAll<IFileContentStore>();
            services.AddSingleton<IFileContentStore>(context.Content);
            services.AddDataProtection().UseEphemeralDataProtectionProvider();
            services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = "FileTests";
                options.DefaultChallengeScheme = "FileTests";
            }).AddScheme<AuthenticationSchemeOptions, FileTestAuthenticationHandler>("FileTests", _ => { });
        });
    }

    /// <summary>
    /// Creates a caller-owned raw client, optionally authenticated as the requested owner.
    /// </summary>
    public HttpClient Browser(Guid? owner = null)
    {
        var client = host.CreateBrowserClient();
        if (owner.HasValue)
        {
            client.DefaultRequestHeaders.Add("Test-Owner", owner.Value.ToString());
        }

        return client;
    }

    /// <summary>
    /// Uploads a private file and requires complete creation metadata.
    /// </summary>
    public async Task<FileResponse> Upload(HttpClient browser, byte[] bytes, string name = "portrait.png")
    {
        using var response = await UploadRaw(browser, new()
        {
            FileName = name,
            ContentBase64 = Convert.ToBase64String(bytes)
        });
        if (response.StatusCode != HttpStatusCode.Created)
        {
            throw new InvalidOperationException($"File creation returned {response.StatusCode}: "
                + await response.Content.ReadAsStringAsync(host.CancellationToken));
        }
        var file = await response.Content.ReadFromJsonAsync<FileResponse>(host.CancellationToken);
        if (file is null || file.Id == Guid.Empty || string.IsNullOrWhiteSpace(file.ContentUrl))
        {
            throw new InvalidOperationException("File creation returned incomplete metadata.");
        }
        if (response.Headers.Location?.OriginalString != $"/api/files/{file.Id}")
        {
            throw new InvalidOperationException("File creation returned an inconsistent Location header.");
        }
        return file;
    }

    /// <summary>
    /// Sends an upload without validating its response, for transport and failure assertions.
    /// </summary>
    public Task<HttpResponseMessage> UploadRaw(HttpClient browser, UploadFileRequest request)
    {
        return writes.PostJson(browser, "/api/files", request);
    }

    /// <summary>
    /// Reads one page of the current owner's private files.
    /// </summary>
    public async Task<FileListResponse> List(HttpClient browser, int offset = 0)
    {
        return await browser.GetFromJsonAsync<FileListResponse>($"/api/files?offset={offset}", host.CancellationToken)
            ?? throw new InvalidOperationException("The private-file list response is missing.");
    }

    /// <summary>
    /// Sends a delete and returns a caller-owned response for success, retry or failure assertions.
    /// </summary>
    public Task<HttpResponseMessage> Delete(HttpClient browser, Guid fileId)
    {
        return writes.Delete(browser, $"/api/files/{fileId}");
    }
}
