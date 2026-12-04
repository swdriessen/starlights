using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Starlights.Modules.Characters.Building;
using Starlights.Modules.Characters.Data;
using Starlights.Modules.Characters.Domain;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.RuleSets.DND5E5.Building;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

/// <summary>Maps authenticated DND F05 build reads and fixed Fighter level edits.</summary>
public static class DndF05BuildEndpoints
{
    /// <summary>Maps the DND-owned operations without changing generic Character schemas.</summary>
    public static void MapDndF05Build(this WebApplication app)
    {
        var group = app.MapGroup("/api/characters/{characterId:guid}/advancement")
            .RequireAuthorization().WithTags("DND advancement");
        group.MapGet("/build", ReadAsync)
            .WithName("GetDndF05Build")
            .WithSummary("Read one current-revision DND F05 build envelope.")
            .Produces<DndF05BuildResponse>().Produces(401).Produces(404)
            .Produces<CharacterConflictProblem>(409, contentType: "application/problem+json");
        group.MapPost("", EditAsync)
            .WithName("EditDndFighterLevel")
            .WithSummary("Edit Fighter level with explicit fixed gains.")
            .Accepts<FighterAdvancementEditRequest>("application/json")
            .Produces<DndF05BuildResponse>()
            .Produces<CharacterConflictProblem>(400, contentType: "application/problem+json")
            .Produces(401).Produces(404)
            .Produces<CharacterConflictProblem>(409, contentType: "application/problem+json");
        group.MapPost("/ability-increases", EditNumericAsync)
            .WithName("EditDndFighterAbilityIncrease")
            .WithSummary("Edit a selected Fighter feat's numeric Ability increase.")
            .Accepts<FighterAbilityIncreaseEditRequest>("application/json")
            .Produces<DndF05BuildResponse>()
            .Produces<CharacterConflictProblem>(400, contentType: "application/problem+json")
            .Produces(401).Produces(404)
            .Produces<CharacterConflictProblem>(409, contentType: "application/problem+json");
        group.MapPost("/wield", EditWieldAsync)
            .WithName("EditDndFighterWield")
            .WithSummary("Atomically select a weapon and permitted hand allocation.")
            .Accepts<FighterWieldEditRequest>("application/json")
            .Produces<DndF05BuildResponse>()
            .Produces<CharacterConflictProblem>(400, contentType: "application/problem+json")
            .Produces(401).Produces(404)
            .Produces<CharacterConflictProblem>(409, contentType: "application/problem+json");
        group.MapPost("/wield/clear-intent", ClearWieldAsync)
            .WithName("ClearDndFighterWieldIntent")
            .WithSummary("Clear one retained hand allocation.")
            .Accepts<FighterClearWieldEditRequest>("application/json")
            .Produces<DndF05BuildResponse>()
            .Produces<CharacterConflictProblem>(400, contentType: "application/problem+json")
            .Produces(401).Produces(404)
            .Produces<CharacterConflictProblem>(409, contentType: "application/problem+json");
        DndHitPointEndpoints.Map(app);
    }

    private static async Task<IResult> ReadAsync(Guid characterId, HttpContext context,
        ICharacterOwnedSnapshotReader snapshots, CharacterContentCatalog catalog,
        ICharacterBuildPolicyResolver policies, IPersistedCompositionContentValidatorResolver validators,
        CancellationToken cancellationToken)
    {
        using var activity = CharactersInstrumentation.StartActivity("Character.Advancement.Read");
        context.Response.Headers.CacheControl = "no-store";
        var state = await snapshots.ReadAsync(characterId, cancellationToken);
        return state is null ? Results.NotFound() : Results.Ok(Project(state, catalog, policies, validators));
    }

    private static async Task<IResult> EditAsync(Guid characterId, HttpContext context,
        ICharacterOwnedSnapshotReader snapshots, ICharacterCapabilityEditCoordinator edits,
        CharacterContentCatalog catalog, ICharacterBuildPolicyResolver policies,
        IPersistedCompositionContentValidatorResolver validators, CancellationToken cancellationToken)
    {
        context.Response.Headers.CacheControl = "no-store";
        // Establish ownership before inspecting a malformed body or exposing resource details.
        var owned = await snapshots.ReadAsync(characterId, cancellationToken);
        if (owned is null)
        {
            return Results.NotFound();
        }
        if (owned.Character.Build is { Content.PackVersion: "1.0.0", Composition: CharacterComposition composition }
            && BuildRules.Facts(composition).Advancement is { ClassChoices.Count: > 0 })
        {
            // Validate the same-read historical identity projection before accepting a level edit.
            _ = Project(owned, catalog, policies, validators);
        }

        if (!context.Request.HasJsonContentType())
        {
            return InvalidAdvancement();
        }

        using var buffer = new MemoryStream();
        await context.Request.Body.CopyToAsync(buffer, cancellationToken);
        if (!FighterLevelEditParser.TryParse(buffer.ToArray(), out var request)
            || request is null || !request.TryCreateCommand(out var command) || command is null)
        {
            return InvalidAdvancement();
        }
        if ((request.ExpectedRevision < 0 || request.ExpectedRevision == long.MaxValue)
            && request.OperationId != Guid.Empty
            && await edits.FindOperationAsync(characterId, request.OperationId, cancellationToken) is not null)
        {
            return Problem(409, "character.operation-id-reuse", "The operation identity was already used.");
        }

        try
        {
            var result = await edits.EditAsync(characterId, request, command, cancellationToken);
            return result is null ? Results.NotFound()
                : Results.Ok(Project(result.State, catalog, policies, validators, result.AcceptedRevision));
        }
        catch (FighterLevelEditException exception)
        {
            return exception.Kind == FighterLevelEditException.FailureKind.EntryUnavailable
                ? Problem(409, "character.entry-unavailable", "The requested class entry is unavailable.")
                : InvalidAdvancement();
        }
        catch (ArgumentException exception) when (exception.ParamName == "request")
        {
            return InvalidAdvancement();
        }
    }

    private static async Task<IResult> EditNumericAsync(Guid characterId, HttpContext context,
            ICharacterOwnedSnapshotReader snapshots, ICharacterCapabilityEditCoordinator edits,
            CharacterContentCatalog catalog, ICharacterBuildPolicyResolver policies,
            IPersistedCompositionContentValidatorResolver validators, CancellationToken cancellationToken)
        {
            context.Response.Headers.CacheControl = "no-store";
            if (await snapshots.ReadAsync(characterId, cancellationToken) is null)
            {
                return Results.NotFound();
            }

            if (!context.Request.HasJsonContentType())
            {
                return InvalidAbilityIncrease();
            }

            using var buffer = new MemoryStream();
            await context.Request.Body.CopyToAsync(buffer, cancellationToken);
            if (!FighterNumericEditParser.TryParse(buffer.ToArray(), out var request)
                || request is null || !request.TryCreateCommand(out var command) || command is null)
            {
                return InvalidAbilityIncrease();
            }
            if ((request.ExpectedRevision < 0 || request.ExpectedRevision == long.MaxValue)
                && request.OperationId != Guid.Empty
                && await edits.FindOperationAsync(characterId, request.OperationId, cancellationToken) is not null)
            {
                return Problem(409, "character.operation-id-reuse", "The operation identity was already used.");
            }

            try
            {
                var result = await edits.EditAsync(characterId, request, command, cancellationToken);
                return result is null ? Results.NotFound()
                    : Results.Ok(Project(result.State, catalog, policies, validators, result.AcceptedRevision));
            }
            catch (FighterNumericEditException exception)
            {
                return exception.Kind switch
                {
                    FighterNumericEditException.FailureKind.InvalidInput => InvalidAbilityIncrease(),
                    FighterNumericEditException.FailureKind.DependencyUnavailable =>
                        Problem(409, "character.dependency-unavailable", "The decision's required mechanics are unavailable."),
                    _ => Problem(409, "character.decision-unavailable", "The requested decision is unavailable.")
                };
            }
            catch (ArgumentException exception) when (exception.ParamName == "request")
            {
                return InvalidAbilityIncrease();
            }
        }

    private static IResult InvalidAbilityIncrease()
    {
        return Problem(400, "character.invalid-ability-increase", "The Ability increase input is invalid.");
    }

    private static async Task<IResult> EditWieldAsync(Guid characterId, HttpContext context,
        ICharacterOwnedSnapshotReader snapshots, ICharacterCapabilityEditCoordinator edits,
        CharacterContentCatalog catalog, ICharacterBuildPolicyResolver policies,
        IPersistedCompositionContentValidatorResolver validators, CancellationToken cancellationToken)
    {
        context.Response.Headers.CacheControl = "no-store";
        if (await snapshots.ReadAsync(characterId, cancellationToken) is null)
        {
            return Results.NotFound();
        }

        if (!context.Request.HasJsonContentType())
        {
            return InvalidWield();
        }

        using var buffer = new MemoryStream();
        await context.Request.Body.CopyToAsync(buffer, cancellationToken);
        if (!FighterWieldEditParser.TryParse(buffer.ToArray(), out var request) || request is null)
        {
            return InvalidWield();
        }

        try
        {
            var result = await edits.EditAsync(characterId, request, request.Command(), cancellationToken);
            return result is null ? Results.NotFound()
                : Results.Ok(Project(result.State, catalog, policies, validators, result.AcceptedRevision));
        }
        catch (FighterWieldEditException exception)
        {
            return exception.InvalidInput ? InvalidWield()
                : Problem(409, "character.decision-unavailable", "The requested wield allocation is unavailable.");
        }
        catch (ArgumentException exception) when (exception.ParamName == "request") { return InvalidWield(); }
    }

    private static async Task<IResult> ClearWieldAsync(Guid characterId, HttpContext context,
        ICharacterOwnedSnapshotReader snapshots, ICharacterCapabilityEditCoordinator edits,
        CharacterContentCatalog catalog, ICharacterBuildPolicyResolver policies,
        IPersistedCompositionContentValidatorResolver validators, CancellationToken cancellationToken)
    {
        context.Response.Headers.CacheControl = "no-store";
        if (await snapshots.ReadAsync(characterId, cancellationToken) is null)
        {
            return Results.NotFound();
        }

        if (!context.Request.HasJsonContentType())
        {
            return InvalidWield();
        }

        using var buffer = new MemoryStream();
        await context.Request.Body.CopyToAsync(buffer, cancellationToken);
        if (!FighterWieldEditParser.TryParseClear(buffer.ToArray(), out var request) || request is null)
        {
            return InvalidWield();
        }

        try
        {
            var result = await edits.EditAsync(characterId, request, request.Command(), cancellationToken);
            return result is null ? Results.NotFound()
                : Results.Ok(Project(result.State, catalog, policies, validators, result.AcceptedRevision));
        }
        catch (FighterWieldEditException exception)
        {
            return exception.InvalidInput ? InvalidWield()
                : Problem(409, "character.decision-unavailable", "The requested wield allocation is unavailable.");
        }
        catch (ArgumentException exception) when (exception.ParamName == "request") { return InvalidWield(); }
    }

    private static IResult InvalidWield()
    {
        return Problem(400, "character.invalid-advancement", "The wield input is invalid.");
    }

    internal static DndF05BuildResponse Project(CharacterEditState state, CharacterContentCatalog catalog,
        ICharacterBuildPolicyResolver policies, IPersistedCompositionContentValidatorResolver validators,
        long? acceptedRevision = null)
    {
        using var activity = CharactersInstrumentation.StartActivity("Character.Advancement.Project");
        var build = state.Character.Build
            ?? throw new CharacterCapabilityEditConflictException("character.capability-unavailable");
        if (!catalog.AvailableOptions.Any(option =>
            option.RulesetId == build.RulesetId && option.Content == build.Content))
        {
            throw new CharacterCapabilityEditConflictException("character.content-unavailable");
        }

        if (build.RulesetId != "DND5E5" || build.Content.PackId != "srd-5.2.1-f05"
            || build.Content.PackVersion is not ("1.0.0" or "1.1.0" or "1.2.0" or "1.3.0")
            || build.Content.CharacterElementId != "srd521:character:default")
        {
            throw new CharacterCapabilityEditConflictException("character.capability-unavailable");
        }

        var policy = policies.ValidatePinnedState(build.RulesetId, build.Content, build.Composition);
        if (policy is not BuildRules rules)
        {
            throw new CharacterCapabilityEditConflictException("character.capability-unavailable");
        }

        var key = new CharacterCapabilityKey(build.RulesetId, build.Content.PackId, build.Content.PackVersion,
            build.Content.CharacterElementId, "character-advancement", 1);
        var provider = validators.ResolveRequired(key, build.Composition.GetType()) as CharacterAdvancementCapabilityProvider
            ?? throw new InvalidOperationException("The exact F05 capability does not expose its DND provider.");
        if (!StringComparer.Ordinal.Equals(catalog.GetContentPackDocument(build.Content).RawPackSha256,
                provider.ExpectedRawPackSha256))
        {
            throw new CharacterCapabilityEditConflictException("character.content-unavailable");
        }

        provider.ValidateAdvancementBuild(build.Composition);
        return DndF05EnvelopeProjection.Project(state, rules, provider, acceptedRevision);
    }

    private static IResult InvalidAdvancement()
    {
        return Problem(400, "character.invalid-advancement", "The Fighter level input is invalid.");
    }

    private static IResult Problem(int status, string code, string detail)
    {
        return Results.Json(new CharacterConflictProblem($"urn:starlights:{code.Replace('.', ':')}",
                status == 400 ? "Invalid advancement input." : "Character advancement unavailable.",
                status, detail, code), statusCode: status, contentType: "application/problem+json");
    }
}
