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
using static Starlights.RuleSets.DND5E5.Endpoints.Advancement.NumericFeatDecisions.NumericFeatDecisionProjection;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement.NumericFeatDecisions.EditNumericFeatDecision;

internal static class EditNumericFeatDecisionEndpoint
{
    private const string _operationKind = "dnd-numeric-feat-decision:v1";

    public static void Map(RouteGroupBuilder group)
    {
        group.MapPost("", Edit).WithName("EditDndNumericFeatDecision")
            .Accepts<NumericFeatDecisionRequest>("application/json")
            .Produces<NumericFeatDecisionOperationResponse>()
            .Produces<CharacterConflictProblem>(400, contentType: "application/problem+json")
            .Produces(401).Produces(404)
            .Produces<CharacterConflictProblem>(409, contentType: "application/problem+json");
    }

    private static async Task<IResult> Edit(Guid characterId, HttpContext http,
        ICharacterOwnedSnapshotReader snapshots, ICharacterCapabilityEditCoordinator edits,
        DndAuthoredCapabilityDiscovery discovery, CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        var state = await snapshots.ReadAsync(characterId, cancellationToken);
        if (state is null) { return Results.NotFound(); }
        var provider = discovery.Resolve(state);
        if (provider is not { SupportsNumericFeatDecisions: true })
        {
            return Problem(409, "character.capability-unsupported");
        }
        if (!http.Request.HasJsonContentType()) { return Problem(400, "character.invalid-numeric-feat-decision"); }
        using var buffer = new MemoryStream();
        await http.Request.Body.CopyToAsync(buffer, cancellationToken);
        if (!AuthoredRequestParser.TryParse<NumericFeatDecisionRequest>(buffer.ToArray(), out var request)
            || request is null || request.OperationId == Guid.Empty || request.ExpectedRevision < 0
            || request.ExpectedRevision == long.MaxValue || request.ExpectedContent is null
            || string.IsNullOrWhiteSpace(request.DecisionId) || request.Increases is null
            || request.Increases.Count > 2 || request.Increases.Any(item => item is null
                || string.IsNullOrWhiteSpace(item.AbilityId) || item.Amount is < 1 or > 2))
        {
            return Problem(400, "character.invalid-numeric-feat-decision");
        }
        var increases = request.Increases.OrderBy(item => item.AbilityId, StringComparer.Ordinal).ToArray();
        try
        {
            var command = new NumericFeatDecisionCommand(request.DecisionId, increases);
            var intent = new { request.DecisionId, Increases = increases };
            var result = await edits.EditLogicalOperationAsync(characterId, request, _operationKind, intent,
                command, cancellationToken);
            return result is null ? Results.NotFound() : Results.Ok(new NumericFeatDecisionOperationResponse(
                request.OperationId, result.AcceptedRevision, Project(result.State, provider)));
        }
        catch (CharacterOperationConflictException) { return Problem(409, "character.operation-conflict"); }
        catch (CharacterCapabilityEditConflictException exception) { return Problem(409, exception.Code); }
        catch (ArgumentException) { return Problem(400, "character.invalid-numeric-feat-decision"); }
    }
}
