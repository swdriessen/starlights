using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Hosting;
using Starlights.Platform.Hosting;

namespace Starlights.Modules.FileManagement;

/// <summary>
/// Configures FileManagement through the platform lifecycle.
/// </summary>
public sealed class FileManagementPlatformComponent : IExplicitPlatformComponent
{
    /// <inheritdoc />
    public int RegistrationOrder => 1010;

    /// <inheritdoc />
    public void ConfigureServices(IHostApplicationBuilder builder)
    {
        builder.AddFileManagementModule();
    }

    /// <inheritdoc />
    public void UseComponent(IHost host)
    {
        if (host is not WebApplication app)
        {
            throw new InvalidOperationException("FileManagement requires a WebApplication host.");
        }

        app.MapFileManagement();
    }
}
