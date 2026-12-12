using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Hosting;
using Starlights.Platform.Hosting;

namespace Starlights.Modules.Identity;

/// <summary>
/// Configures Identity through the platform lifecycle.
/// </summary>
public sealed class IdentityPlatformComponent : IExplicitPlatformComponent
{
    /// <inheritdoc />
    public int RegistrationOrder => 1000;

    /// <inheritdoc />
    public void ConfigureServices(IHostApplicationBuilder builder)
    {
        builder.AddIdentityModule();
    }

    /// <inheritdoc />
    public void UseComponent(IHost host)
    {
        if (host is not WebApplication app)
        {
            throw new InvalidOperationException("Identity requires a WebApplication host.");
        }

        app.UseIdentityApiProtection();
        app.MapIdentity();
    }
}
