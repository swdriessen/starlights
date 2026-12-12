using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.DependencyInjection;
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
        group.MapGet("/build", async Task<Results<Ok<CharacterBuildResponse>, NotFound>> (
            Guid characterId, ICharacterBuildWorkflows workflows, CancellationToken cancellationToken) =>
            await workflows.GetAsync(characterId, cancellationToken) is { } snapshot ? TypedResults.Ok(snapshot) : TypedResults.NotFound())
            .WithName("GetCharacterBuild").WithSummary("Read the owned Character's authoritative revision and build status.")
            .Produces(401).ProducesProblem(400)
            .Produces<CharacterConflictProblem>(409, contentType: "application/problem+json");
        group.MapGet("/build/capabilities", async Task<IResult> (
            Guid characterId, HttpContext context, ICharacterOwnedSnapshotReader snapshots,
            IEnumerable<ICharacterCapabilityDiscovery> discoveries, CancellationToken cancellationToken) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            var state = await snapshots.ReadAsync(characterId, cancellationToken);
            if (state is null)
            {
                return Results.NotFound();
            }
            var build = state.Character.Build
                ?? throw new InvalidOperationException("Capability discovery requires an initialized Character build.");
            var capabilities = discoveries.SelectMany(discovery => discovery.Discover(state)).ToArray();
            if (capabilities.Any(capability => capability is null || string.IsNullOrWhiteSpace(capability.Id)
                    || capability.Version < 1)
                || capabilities.Distinct().Count() != capabilities.Length)
            {
                throw new InvalidOperationException("Character capability discovery is invalid or ambiguous.");
            }
            return Results.Ok(new CharacterCapabilitiesResponse(state.Revision, build.Content,
                Array.AsReadOnly(capabilities)));
        }).WithName("GetCharacterBuildCapabilities")
            .WithSummary("Discover public capabilities for the owned, exact Character build binding.")
            .Produces<CharacterCapabilitiesResponse>().Produces(401).Produces(404)
            .Produces<CharacterConflictProblem>(409, contentType: "application/problem+json");
        group.MapPost("/choices", (Guid characterId, RecordCharacterChoiceRequest request, ICharacterBuildWorkflows workflows, CancellationToken cancellationToken)
            => Edit(characterId, request, workflows, cancellationToken))
            .WithName("RecordCharacterChoice").WithSummary("Record a revision-checked Selection answer.")
            .ProducesProblem(400).Produces(401).Produces<CharacterConflictProblem>(409, contentType: "application/problem+json");
        group.MapPost("/navigation", (Guid characterId, SaveCharacterNavigationRequest request, ICharacterBuildWorkflows workflows, CancellationToken cancellationToken)
            => Edit(characterId, request, workflows, cancellationToken))
            .WithName("SaveCharacterNavigation").WithSummary("Persist the owner's last-used Ruleset build stage.")
            .ProducesProblem(400).Produces(401).Produces<CharacterConflictProblem>(409, contentType: "application/problem+json");
        group.MapPost("/details", (Guid characterId, SaveCharacterDetailsRequest request, ICharacterBuildWorkflows workflows, CancellationToken cancellationToken)
            => Edit(characterId, request, workflows, cancellationToken))
            .WithName("SaveCharacterDetails").WithSummary("Persist optional personal Character details.")
            .ProducesProblem(400).Produces(401).Produces<CharacterConflictProblem>(409, contentType: "application/problem+json");
        group.MapPost("/sources", (Guid characterId, SetCharacterSourcesRequest request, ICharacterBuildWorkflows workflows, CancellationToken cancellationToken)
            => Edit(characterId, request, workflows, cancellationToken))
            .WithName("SetCharacterSources").WithSummary("Persist optional filtering over authorized content Sources.")
            .ProducesProblem(400).Produces(401).Produces<CharacterConflictProblem>(409, contentType: "application/problem+json");
        group.MapPost("/character-options", (Guid characterId, SetCharacterOptionRequest request, ICharacterBuildWorkflows workflows, CancellationToken cancellationToken)
            => Edit(characterId, request, workflows, cancellationToken))
            .WithName("SetCharacterOption").WithSummary("Set or clear an explicitly offered Character Option.")
            .ProducesProblem(400).Produces(401).Produces<CharacterConflictProblem>(409, contentType: "application/problem+json");
        group.MapPost("/ability-scores", (Guid characterId, AssignCharacterAbilitiesRequest request, ICharacterBuildWorkflows workflows, CancellationToken cancellationToken)
            => Edit(characterId, request, workflows, cancellationToken))
            .WithName("AssignCharacterAbilities").WithSummary("Record valid partial or complete inputs for the saved ability method.")
            .ProducesProblem(400).Produces(401).Produces<CharacterConflictProblem>(409, contentType: "application/problem+json");
        group.MapPost("/ability-generation", (Guid characterId, ChangeCharacterAbilityGenerationRequest request, ICharacterBuildWorkflows workflows, CancellationToken cancellationToken)
            => Edit(characterId, request, workflows, cancellationToken))
            .WithName("ChangeCharacterAbilityGeneration").WithSummary("Change the generation method or confirm replacement application rolls.")
            .ProducesProblem(400).Produces(401).Produces<CharacterConflictProblem>(409, contentType: "application/problem+json");
        group.MapPost("/equipment-claims", (Guid characterId, ClaimCharacterEquipmentRequest request, ICharacterBuildWorkflows workflows, CancellationToken cancellationToken)
            => Edit(characterId, request, workflows, cancellationToken))
            .WithName("ClaimCharacterEquipment").WithSummary("Acquire a selected starting package once, independently of the Choice.")
            .ProducesProblem(400).Produces(401).Produces<CharacterConflictProblem>(409, contentType: "application/problem+json");
        group.MapPost("/equipment", (Guid characterId, EquipCharacterRequest request, ICharacterBuildWorkflows workflows, CancellationToken cancellationToken)
            => Edit(characterId, request, workflows, cancellationToken))
            .WithName("EquipCharacter").WithSummary("Allocate owned armor and a weapon.")
            .ProducesProblem(400).Produces(401).Produces<CharacterConflictProblem>(409, contentType: "application/problem+json");
        group.MapPost("/name", (Guid characterId, NameCharacterRequest request, ICharacterBuildWorkflows workflows, CancellationToken cancellationToken)
            => Edit(characterId, request, workflows, cancellationToken))
            .WithName("NameCharacter").WithSummary("Rename the owned Character using a revision-checked operation.")
            .ProducesProblem(400).Produces(401).Produces<CharacterConflictProblem>(409, contentType: "application/problem+json");
    }

    private static async Task<Results<Ok<CharacterBuildResponse>, NotFound>> Edit(Guid characterId,
        ICharacterEditRequest request, ICharacterBuildWorkflows workflows, CancellationToken cancellationToken)
    {
        return await workflows.EditAsync(characterId, request, cancellationToken) is { } snapshot ? TypedResults.Ok(snapshot) : TypedResults.NotFound();
    }
}
