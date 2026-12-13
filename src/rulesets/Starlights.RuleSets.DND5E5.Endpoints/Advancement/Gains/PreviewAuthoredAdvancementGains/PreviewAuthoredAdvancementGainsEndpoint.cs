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

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement.Gains.PreviewAuthoredAdvancementGains;

internal static class PreviewAuthoredAdvancementGainsEndpoint
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapPost("/gains/preview", Preview)
            .WithName("PreviewDndAuthoredAdvancementGains").Accepts<AuthoredLevelRequest>("application/json")
            .Produces<AuthoredOperationResponse>().Produces<CharacterConflictProblem>(400, contentType: "application/problem+json")
            .Produces(401).Produces(404).Produces<CharacterConflictProblem>(409, contentType: "application/problem+json");
    }

    private static async Task<IResult> Preview(Guid characterId, HttpContext http,
        ICharacterOwnedSnapshotReader snapshots, ICharacterCapabilityEditCoordinator edits,
        DndAuthoredCapabilityDiscovery discovery, ICharacterBuildPolicyResolver policies,
        IHitPointDieRoller roller, CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        var state = await snapshots.ReadAsync(characterId, cancellationToken);
        if (state is null) { return Results.NotFound(); }
        var provider = discovery.Resolve(state);
        if (provider is null) { return Unsupported(); }
        var request = await Read<AuthoredLevelRequest>(http, cancellationToken);
        if (!Valid(request) || !request!.NewGains.Any(gain => gain.Method == "application-roll"))
        {
            return Invalid();
        }
        try
        {
            var intent = request.Intent();
            var operation = new CharacterEditOperationRequest(request.OperationId, OperationKind, request.ExpectedContent,
                request.ExpectedRevision, CharacterOperationFingerprint.Create(characterId, OperationKind,
                    request.ExpectedContent, request.ExpectedRevision, intent));
            var result = await edits.PreparePreviewAsync(characterId, operation, (current, _) =>
            {
                var context = CharacterCompositionValidationContext.Persisted(characterId,
                    current.Character.OwnerId, provider.RulesetId, provider.Content,
                    current.Revision, provider.ExpectedRawPackSha256);
                return Task.FromResult(provider.PrepareLevelPreview(current.Character.Build!.Composition,
                    context, intent, roller).Serialize());
            }, cancellationToken);
            return result is null ? Results.NotFound()
                : Results.Ok(ProjectOperation(characterId, result, request.ExpectedContent, request.ExpectedRevision,
                    provider, policies));
        }
        catch (AuthoredEntryUnavailableException) { return Problem(409, "character.entry-unavailable"); }
        catch (CharacterOperationConflictException) { return Problem(409, "character.operation-conflict"); }
        catch (CharacterCapabilityEditConflictException exception) { return Problem(409, exception.Code); }
        catch (ArgumentException) { return Invalid(); }
    }
}
