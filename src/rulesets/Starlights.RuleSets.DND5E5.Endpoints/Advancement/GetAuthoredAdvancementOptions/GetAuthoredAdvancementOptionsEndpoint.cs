using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Starlights.Modules.Characters.Data;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Characters;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Endpoints.Building;
using static Starlights.RuleSets.DND5E5.Endpoints.Advancement.Operations.AuthoredAdvancementOperations;
using static Starlights.RuleSets.DND5E5.Endpoints.Advancement.Projection.AuthoredAdvancementProjection;
using static Starlights.RuleSets.DND5E5.Endpoints.Advancement.Requests.AuthoredAdvancementRequests;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement.GetAuthoredAdvancementOptions;

internal static class GetAuthoredAdvancementOptionsEndpoint
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapGet("/options", ReadOptions)
            .WithMetadata(new AuthoredAdvancementEndpoints.AuthoredOptionsMetadata())
            .WithName("GetDndAuthoredAdvancementOptions").Produces<AuthoredOptionsResponse>()
            .Produces<CharacterConflictProblem>(400, contentType: "application/problem+json").Produces(401).Produces(404)
            .Produces<CharacterConflictProblem>(409, contentType: "application/problem+json");
    }

    private static async Task<IResult> ReadOptions(Guid characterId, HttpContext http,
        ICharacterOwnedSnapshotReader snapshots, DndAuthoredCapabilityDiscovery discovery,
        [FromQuery] string? entryId, [FromQuery] string? targetLevel,
        [FromQuery] string? expectedRevision,
        CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        var state = await snapshots.ReadAsync(characterId, cancellationToken);
        if (state is null) { return Results.NotFound(); }
        var provider = discovery.Resolve(state);
        if (provider is null) { return Unsupported(); }
        if (http.Request.Query.Count != 3 || http.Request.Query.Any(pair => pair.Value.Count != 1)
            || !Guid.TryParse(entryId, out var entryGuid) || entryGuid == Guid.Empty
            || !int.TryParse(targetLevel, System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out var target)
            || !long.TryParse(expectedRevision, System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out var revision) || revision < 0)
        {
            return Invalid();
        }
        if (state.Revision != revision) { return Problem(409, "character.stale-revision"); }
        try
        {
            return Results.Ok(new AuthoredOptionsResponse(state.Revision, provider.Content,
                provider.ReadLevelOptions(state.Character.Build!.Composition, entryGuid, target)));
        }
        catch (AuthoredEntryUnavailableException) { return Problem(409, "character.entry-unavailable"); }
        catch (ArgumentException) { return Invalid(); }
    }
}
