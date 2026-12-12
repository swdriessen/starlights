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

/// <summary>Owner-scoped authored weapon allocation and attack operations.</summary>
public static class AuthoredWeaponEndpoints
{
    private const string _operationKind = AuthoredAdvancementCapabilityProvider.WeaponOperationKind;

    /// <summary>Maps the bounded authored weapon capability.</summary>
    public static void MapAuthoredWeapons(this WebApplication app)
    {
        if (!((IApplicationBuilder)app).Properties.TryAdd(typeof(AuthoredWeaponEndpoints).FullName + ".Endpoints", true))
        {
            throw new InvalidOperationException("DND authored weapon endpoints are already mapped.");
        }

        var group = app.MapGroup("/api/characters/{characterId:guid}/authored-wield")
            .RequireAuthorization().WithTags("DND authored weapons");
        group.MapGet("", Read).WithName("GetDndAuthoredWeapons")
            .Produces<AuthoredWeaponsResponse>().Produces(401).Produces(404)
            .Produces<CharacterConflictProblem>(409, contentType: "application/problem+json");
        group.MapPost("", Edit).WithName("EditDndAuthoredWeapons")
            .Accepts<AuthoredWeaponRequest>("application/json").Produces<AuthoredWeaponOperationResponse>()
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
        return provider is not { SupportsWeaponAllocations: true }
            ? Problem(409, "character.capability-unsupported") : Results.Ok(Project(state, provider));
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

    private static AuthoredWeaponsResponse Project(CharacterEditState state, AuthoredAdvancementCapabilityProvider provider)
    {
        var build = state.Character.Build!;
        var view = provider.ReadWeapons(build.Composition);
        return new(state.Revision, build.Content,
            view.Offers.Select(item => new AuthoredWeaponOfferResponse(item.OwnedItemId, item.State,
                Reasons(item.Reasons), item.Uses.Select(use => new AuthoredWeaponUseResponse(
                    use.UseId, use.Label, use.HandSets)).ToArray())).ToArray(),
            view.Allocations.Select(item => new AuthoredWeaponAllocationResponse(item.OwnedItemId, item.UseId,
                item.HandIds, item.Valid, Reasons(item.Reasons))).ToArray(),
            view.Attacks.Select(item => new AuthoredWeaponAttackResponse(item.OwnedItemId, item.UseId,
                item.Name, item.State, item.ToHit, item.Damage, Reasons(item.Issues),
                item.Alternatives.Select(alt => new AuthoredWeaponAlternativeResponse(
                    alt.Kind, alt.Source, alt.Condition, alt.Description)).ToArray())).ToArray(),
            Reasons(view.Issues));
    }

    private static CharacterReasonResponse[] Reasons(IReadOnlyList<EligibilityReason> reasons)
    {
        static CharacterReasonSubjectResponse Subject(DiagnosticSubject subject)
        {
            return new(subject.Kind, subject.Id, subject.OriginId);
        }

        return reasons.Select(reason => new CharacterReasonResponse(reason.Code, reason.Message,
            Subject(reason.Subject), reason.Dependencies.Select(Subject).ToArray())).ToArray();
    }

    private static IResult Problem(int status, string code)
    {
        return Results.Json(new CharacterConflictProblem($"urn:starlights:{code.Replace('.', ':')}",
            "Weapon allocation request failed", status, "The requested operation could not be completed.", code),
            statusCode: status, contentType: "application/problem+json");
    }
}

/// <summary>One explicit item, use and hand-set in an allocation request.</summary>
public sealed record AuthoredWeaponAllocationRequest(
    [property: JsonRequired] string OwnedItemId, [property: JsonRequired] string UseId,
    [property: JsonRequired] IReadOnlyList<string> HandIds);

/// <summary>A revision-qualified replacement of the complete allocation set.</summary>
public sealed record AuthoredWeaponRequest(
    [property: JsonRequired] Guid OperationId, [property: JsonRequired] long ExpectedRevision,
    [property: JsonRequired] CharacterContentBinding ExpectedContent,
    [property: JsonRequired] IReadOnlyList<AuthoredWeaponAllocationRequest> Allocations) : ICharacterCapabilityEditRequest;

/// <summary>Owned offers and currently retained, derived weapon state.</summary>
public sealed record AuthoredWeaponsResponse(
    [property: JsonRequired] long Revision, [property: JsonRequired] CharacterContentBinding Content,
    [property: JsonRequired] IReadOnlyList<AuthoredWeaponOfferResponse> Offers,
    [property: JsonRequired] IReadOnlyList<AuthoredWeaponAllocationResponse> Allocations,
    [property: JsonRequired] IReadOnlyList<AuthoredWeaponAttackResponse> Attacks,
    [property: JsonRequired] IReadOnlyList<CharacterReasonResponse> Issues);

/// <summary>One owned weapon offer.</summary>
public sealed record AuthoredWeaponOfferResponse(
    [property: JsonRequired] string OwnedItemId, [property: JsonRequired] string State,
    [property: JsonRequired] IReadOnlyList<CharacterReasonResponse> Reasons,
    [property: JsonRequired] IReadOnlyList<AuthoredWeaponUseResponse> Uses);

/// <summary>One use and its permitted hand sets.</summary>
public sealed record AuthoredWeaponUseResponse(
    [property: JsonRequired] string UseId, [property: JsonRequired] string Label,
    [property: JsonRequired] IReadOnlyList<IReadOnlyList<string>> HandSets);

/// <summary>A retained allocation and its current validity.</summary>
public sealed record AuthoredWeaponAllocationResponse(
    [property: JsonRequired] string OwnedItemId, [property: JsonRequired] string UseId,
    [property: JsonRequired] IReadOnlyList<string> HandIds, [property: JsonRequired] bool Valid,
    [property: JsonRequired] IReadOnlyList<CharacterReasonResponse> Reasons);

/// <summary>A resolved or unresolved authored weapon attack.</summary>
public sealed record AuthoredWeaponAttackResponse(
    [property: JsonRequired] string OwnedItemId, [property: JsonRequired] string UseId,
    [property: JsonRequired] string Name, [property: JsonRequired] string State,
    [property: JsonRequired] int? ToHit, [property: JsonRequired] string? Damage,
    [property: JsonRequired] IReadOnlyList<CharacterReasonResponse> Issues,
    [property: JsonRequired] IReadOnlyList<AuthoredWeaponAlternativeResponse> Alternatives);

/// <summary>A conditional effect that does not alter ordinary attack totals.</summary>
public sealed record AuthoredWeaponAlternativeResponse(
    [property: JsonRequired] string Kind, [property: JsonRequired] string Source,
    [property: JsonRequired] string Condition, [property: JsonRequired] string Description);

/// <summary>Original acceptance revision and current authoritative weapon view.</summary>
public sealed record AuthoredWeaponOperationResponse(
    [property: JsonRequired] Guid OperationId, [property: JsonRequired] long ExpectedRevision,
    [property: JsonRequired] long AcceptedRevision, [property: JsonRequired] AuthoredWeaponsResponse Build);
