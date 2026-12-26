using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using OpenTelemetry.Trace;
using Starlights.Modules.Characters.Domain;
using Starlights.Modules.Characters.Domain.Services;
using Starlights.Platform.Eventing.EventPublisher;
using Starlights.Platform.Hosting;

namespace Starlights.Modules.Characters;

internal class CharactersModule : IPlatformServiceComponent
{
    public int RegistrationOrder => 1020;

    public void ConfigureServices(IHostApplicationBuilder builder)
    {
        builder.Services.AddOpenTelemetry()
            .WithTracing(tracing => tracing.AddSource(CharactersInstrumentation.ActivitySourceName));

        builder.Services.AddScoped<ICharacterCreationService, CharacterCreationService>();
        builder.Services.AddScoped<ICharacterAbilitiesUpdateService, CharacterAbilitiesUpdateService>();

        // event handlers
        builder.Services.AddDomainEventHandlersFrom(typeof(CharactersModule).Assembly);
    }
}
