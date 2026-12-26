using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Hosting;
using Starlights.Platform.Hosting;

namespace Starlights.Modules.Characters.Endpoints;

/// <summary>
/// Configures Character workflows through the platform lifecycle.
/// </summary>
public sealed class CharacterPlatformComponent : IExplicitPlatformComponent
{
    /// <inheritdoc />
    public int RegistrationOrder => 1020;

    /// <inheritdoc />
    public void ConfigureServices(IHostApplicationBuilder builder)
    {
        builder.Services.AddCharacterWorkflows();
    }

    /// <inheritdoc />
    public void UseComponent(IHost host)
    {
        if (host is not WebApplication app)
        {
            throw new InvalidOperationException("Character workflows require a WebApplication host.");
        }

        app.MapCharacters();
    }
}
