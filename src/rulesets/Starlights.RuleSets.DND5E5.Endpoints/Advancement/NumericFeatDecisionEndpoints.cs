using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Starlights.Modules.Characters.Data;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Characters;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Endpoints.Building;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

/// <summary>Owner-scoped numeric feat edits through the Character operation coordinator.</summary>
public static class NumericFeatDecisionEndpoints
{
    private const string _operationKind = "dnd-numeric-feat-decision:v1";

    /// <summary>Maps the numeric feat decision operations.</summary>
    public static void MapNumericFeatDecisions(this WebApplication app)
    {
        if (!((IApplicationBuilder)app).Properties.TryAdd(typeof(NumericFeatDecisionEndpoints).FullName + ".Endpoints", true))
        {
            throw new InvalidOperationException("DND numeric feat decision endpoints are already mapped.");
        }

        var group = app.MapGroup("/api/characters/{characterId:guid}/numeric-feat-decisions")
            .RequireAuthorization().WithTags("DND numeric feat decisions");
        group.MapGet("", Read).WithName("GetDndNumericFeatDecisions")
            .Produces<NumericFeatDecisionsResponse>().Produces(401).Produces(404)
            .Produces<CharacterConflictProblem>(409, contentType: "application/problem+json");
        group.MapPost("", Edit).WithName("EditDndNumericFeatDecision")
            .Accepts<NumericFeatDecisionRequest>("application/json")
            .Produces<NumericFeatDecisionOperationResponse>()
            .Produces<CharacterConflictProblem>(400, contentType: "application/problem+json")
            .Produces(401).Produces(404)
            .Produces<CharacterConflictProblem>(409, contentType: "application/problem+json");
    }

    private static async Task<IResult> Read(Guid characterId, HttpContext http,
        ICharacterOwnedSnapshotReader snapshots, DndAuthoredCapabilityDiscovery discovery,
        CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        var state = await snapshots.ReadAsync(characterId, cancellationToken);
        if (state is null) { return Results.NotFound(); }
        var provider = discovery.Resolve(state);
        return provider is not { SupportsNumericFeatDecisions: true }
            ? Problem(409, "character.capability-unsupported")
            : Results.Ok(Project(state, provider));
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

    private static NumericFeatDecisionsResponse Project(CharacterEditState state,
        AuthoredAdvancementCapabilityProvider provider)
    {
        var build = state.Character.Build!;
        return new(state.Revision, build.Content, provider.ReadNumericFeatDecisions(build.Composition));
    }

    private static IResult Problem(int status, string code)
    {
        return Results.Json(new CharacterConflictProblem($"urn:starlights:{code.Replace('.', ':')}",
            "Numeric feat decision request failed", status, "The requested operation could not be completed.", code),
            statusCode: status, contentType: "application/problem+json");
    }
}

/// <summary>A revision-qualified replacement or clear for one numeric decision.</summary>
public sealed record NumericFeatDecisionRequest(
    [property: JsonRequired] Guid OperationId, [property: JsonRequired] long ExpectedRevision,
    [property: JsonRequired] CharacterContentBinding ExpectedContent,
    [property: JsonRequired] string DecisionId,
    [property: JsonRequired] IReadOnlyList<NumericFeatIncrease> Increases) : ICharacterCapabilityEditRequest;

/// <summary>Current numeric decisions for the exact pinned content.</summary>
public sealed record NumericFeatDecisionsResponse(long Revision, CharacterContentBinding Content,
    IReadOnlyList<NumericFeatDecisionView> Decisions);

/// <summary>Original acceptance revision and current authoritative projection.</summary>
public sealed record NumericFeatDecisionOperationResponse(Guid OperationId, long AcceptedRevision,
    NumericFeatDecisionsResponse Build);
