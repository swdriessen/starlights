using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Starlights.RuleSets.DND5E5.Endpoints.Advancement.Weapons.EditAuthoredWeapons;
using Starlights.RuleSets.DND5E5.Endpoints.Advancement.Weapons.GetAuthoredWeapons;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

/// <summary>
/// Registers owner-scoped Weapons routes.
/// </summary>
public static class AuthoredWeaponEndpoints
{
    /// <summary>
    /// Maps the authenticated capability operations.
    /// </summary>
    public static void MapAuthoredWeapons(this WebApplication app)
    {
        if (!((IApplicationBuilder)app).Properties.TryAdd(typeof(AuthoredWeaponEndpoints).FullName + ".Endpoints", true))
        {
            throw new InvalidOperationException("DND authored weapon endpoints are already mapped.");
        }

        var group = app.MapGroup("/api/characters/{characterId:guid}/authored-wield")
            .RequireAuthorization().WithTags("DND authored weapons");
        GetAuthoredWeaponsEndpoint.Map(group);
        EditAuthoredWeaponsEndpoint.Map(group);
    }
}
