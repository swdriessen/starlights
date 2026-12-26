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
using static Starlights.RuleSets.DND5E5.Endpoints.Advancement.Weapons.AuthoredWeaponProjection;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement.Weapons.EditAuthoredWeapons;

internal static class EditAuthoredWeaponsEndpoint
{
    private const string _operationKind = AuthoredAdvancementCapabilityProvider.WeaponOperationKind;

    public static void Map(RouteGroupBuilder group)
    {
        group.MapPost("", Edit).WithName("EditDndAuthoredWeapons")
            .Accepts<AuthoredWeaponRequest>("application/json").Produces<AuthoredWeaponOperationResponse>()
            .Produces<CharacterConflictProblem>(400, contentType: "application/problem+json")
            .Produces(401).Produces(404)
            .Produces<CharacterConflictProblem>(409, contentType: "application/problem+json");
    }

    private static async Task<IResult> Edit(Guid characterId, HttpContext http,
        ICharacterOwnedSnapshotReader snapshots, ICharacterCapabilityEditCoordinator edits,
        DndAuthoredCapabilityDiscovery discovery, CancellationToken cancellationToken)
    {
        using var viewCache = BuildViewRequestCache.Begin();
        http.Response.Headers.CacheControl = "no-store";
        var state = await snapshots.ReadAsync(characterId, cancellationToken);
        if (state is null) { return Results.NotFound(); }
        var provider = discovery.Resolve(state);
        if (provider is not { SupportsWeaponAllocations: true })
        {
            return Problem(409, "character.capability-unsupported");
        }
        if (!http.Request.HasJsonContentType()) { return Problem(400, "character.invalid-weapon-allocation"); }
        using var buffer = new MemoryStream();
        await http.Request.Body.CopyToAsync(buffer, cancellationToken);
        if (!AuthoredRequestParser.TryParse<AuthoredWeaponRequest>(buffer.ToArray(), out var request)
            || request is null || request.OperationId == Guid.Empty || request.ExpectedRevision < 0
            || request.ExpectedRevision == long.MaxValue || request.ExpectedContent is null
            || request.Allocations is null || request.Allocations.Count > 2
            || request.Allocations.Any(item => item is null || string.IsNullOrWhiteSpace(item.OwnedItemId)
                || string.IsNullOrWhiteSpace(item.UseId) || item.HandIds is null || item.HandIds.Count is < 1 or > 2
                || item.HandIds.Any(string.IsNullOrWhiteSpace)
                || item.HandIds.Distinct(StringComparer.Ordinal).Count() != item.HandIds.Count)
            || request.Allocations.Select(item => item.OwnedItemId).Distinct(StringComparer.Ordinal).Count()
                != request.Allocations.Count
            || request.Allocations.SelectMany(item => item.HandIds).Distinct(StringComparer.Ordinal).Count()
                != request.Allocations.Sum(item => item.HandIds.Count))
        {
            return Problem(400, "character.invalid-weapon-allocation");
        }
        var entries = request.Allocations.Select(item =>
                new WeaponAllocationFacts.Entry(item.OwnedItemId, item.UseId, item.HandIds))
            .OrderBy(item => item.OwnedItemId, StringComparer.Ordinal).ToArray();
        var allocations = new WeaponAllocationFacts(1, entries);
        try
        {
            var result = await edits.EditLogicalOperationAsync(characterId, request, _operationKind,
                allocations, new WeaponAllocationCommand(allocations), cancellationToken);
            return result is null ? Results.NotFound() : Results.Ok(new AuthoredWeaponOperationResponse(
                request.OperationId, request.ExpectedRevision, result.AcceptedRevision, Project(result.State, provider)));
        }
        catch (CharacterOperationConflictException) { return Problem(409, "character.operation-conflict"); }
        catch (CharacterCapabilityEditConflictException exception) { return Problem(409, exception.Code); }
        catch (CharacterDependencyUnavailableException) { return Problem(409, "character.weapon-unavailable"); }
        catch (ArgumentException) { return Problem(409, "character.weapon-unavailable"); }
    }
}
