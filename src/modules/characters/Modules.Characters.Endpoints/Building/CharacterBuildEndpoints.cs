using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Starlights.Modules.Characters.Endpoints.Building.AssignCharacterAbilities;
using Starlights.Modules.Characters.Endpoints.Building.ChangeCharacterAbilityGeneration;
using Starlights.Modules.Characters.Endpoints.Building.ClaimCharacterEquipment;
using Starlights.Modules.Characters.Endpoints.Building.EquipCharacter;
using Starlights.Modules.Characters.Endpoints.Building.GetCharacterBuild;
using Starlights.Modules.Characters.Endpoints.Building.GetCharacterBuildCapabilities;
using Starlights.Modules.Characters.Endpoints.Building.NameCharacter;
using Starlights.Modules.Characters.Endpoints.Building.RecordCharacterChoice;
using Starlights.Modules.Characters.Endpoints.Building.SaveCharacterDetails;
using Starlights.Modules.Characters.Endpoints.Building.SaveCharacterNavigation;
using Starlights.Modules.Characters.Endpoints.Building.SetCharacterOption;
using Starlights.Modules.Characters.Endpoints.Building.SetCharacterSources;
using Starlights.Platform.Hosting;

namespace Starlights.Modules.Characters.Endpoints.Building;

internal static class CharacterBuildEndpoints
{
    public static void MapBuild(WebApplication app)
    {
        app.Use(async (context, next) =>
        {
            if (context.Request.Path.StartsWithSegments("/api/characters/notifications")
                && context.RequestServices.GetRequiredService<ICurrentUser>().UserId is { } owner)
            {
                context.Items[CharacterNotificationsHub.OwnerKey] = owner;
            }

            await next(context);
        });
        app.MapHub<CharacterNotificationsHub>("/api/characters/notifications",
            options => options.CloseOnAuthenticationExpiration = true).RequireAuthorization();
        var group = app.MapGroup("/api/characters/{characterId:guid}").RequireAuthorization().WithTags("Character build");
        GetCharacterBuildEndpoint.Map(group);
        GetCharacterBuildCapabilitiesEndpoint.Map(group);
        RecordCharacterChoiceEndpoint.Map(group);
        SaveCharacterNavigationEndpoint.Map(group);
        SaveCharacterDetailsEndpoint.Map(group);
        SetCharacterSourcesEndpoint.Map(group);
        SetCharacterOptionEndpoint.Map(group);
        AssignCharacterAbilitiesEndpoint.Map(group);
        ChangeCharacterAbilityGenerationEndpoint.Map(group);
        ClaimCharacterEquipmentEndpoint.Map(group);
        EquipCharacterEndpoint.Map(group);
        NameCharacterEndpoint.Map(group);
    }
}
