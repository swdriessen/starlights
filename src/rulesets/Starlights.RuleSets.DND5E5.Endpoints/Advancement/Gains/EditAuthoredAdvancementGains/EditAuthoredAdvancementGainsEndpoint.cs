using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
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

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement.Gains.EditAuthoredAdvancementGains;

internal static class EditAuthoredAdvancementGainsEndpoint
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapPost("/gains", Edit)
            .WithName("EditDndAuthoredAdvancementGains").Accepts<AuthoredLevelRequest>("application/json")
            .Produces<AuthoredOperationResponse>().Produces<CharacterConflictProblem>(400, contentType: "application/problem+json")
            .Produces(401).Produces(404).Produces<CharacterConflictProblem>(409, contentType: "application/problem+json");
    }

    private static async Task<IResult> Edit(Guid characterId, HttpContext http,
        ICharacterOwnedSnapshotReader snapshots, ICharacterCapabilityEditCoordinator edits,
        DndAuthoredCapabilityDiscovery discovery, ICharacterBuildPolicyResolver policies,
        CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        var state = await snapshots.ReadAsync(characterId, cancellationToken);
        if (state is null) { return Results.NotFound(); }
        var provider = discovery.Resolve(state);
        if (provider is null) { return Unsupported(); }
        var request = await Read<AuthoredLevelRequest>(http, cancellationToken);
        if (!Valid(request) || request!.NewGains.Any(gain => gain.Method == "application-roll" || gain.RawInput is null))
        {
            return Invalid();
        }
        try
        {
            var intent = request.Intent();
            var command = new AuthoredLevelCommand(request.EntryId, request.TargetLevel,
                request.NewGains.Select(gain => new AuthoredGainIntent(
                    gain.AttainedLevel, gain.Method, gain.RawInput!.Value)).ToArray());
            var result = await edits.EditLogicalOperationAsync(characterId, request, OperationKind, intent,
                command, cancellationToken);
            return result is null ? Results.NotFound() : Results.Ok(new AuthoredOperationResponse(
                request.OperationId, "accepted", request.ExpectedRevision, result.AcceptedRevision,
                Project(result.State, provider, policies), []));
        }
        catch (AuthoredEntryUnavailableException) { return Problem(409, "character.entry-unavailable"); }
        catch (CharacterOperationConflictException) { return Problem(409, "character.operation-conflict"); }
        catch (CharacterCapabilityEditConflictException exception) { return Problem(409, exception.Code); }
        catch (ArgumentException) { return Invalid(); }
    }
}
