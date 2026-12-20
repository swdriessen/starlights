using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Starlights.Modules.FileManagement.Data;
using Starlights.Modules.FileManagement.Storage;

namespace Starlights.Integration.Drivers.Files;

/// <summary>
/// Raw clients and failure-injection fixtures for private-file transport tests.
/// </summary>
public sealed class FileDriver(IntegrationHost host, FileDriverContext context) : IDriver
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
}
