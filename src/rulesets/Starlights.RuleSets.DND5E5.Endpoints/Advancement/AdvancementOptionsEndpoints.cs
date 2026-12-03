using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.OpenApi;
using Starlights.Modules.Characters.Building;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.RuleSets.DND5E5.Building;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

/// <summary>Maps the DND-owned, read-only fixed Fighter advancement options.</summary>
public static class AdvancementOptionsEndpoints
{
    private static readonly CharacterCapabilityKey _f05Key = new(
        "DND5E5", "srd-5.2.1-f05", "1.0.0", "srd521:character:default", "character-advancement", 1);

    /// <summary>Registers the options operation's query contract in OpenAPI.</summary>
    public static void AddDndAdvancementOptions(this IServiceCollection services)
    {
        services.Configure<OpenApiOptions>("v1", options =>
        {
            options.AddOperationTransformer((operation, context, _) =>
            {
                if (context.Description.ActionDescriptor.EndpointMetadata.OfType<OptionsMetadata>().Any())
                {
                    foreach (var parameter in operation.Parameters ?? [])
                    {
                        if (parameter is not OpenApiParameter concrete || parameter.In != ParameterLocation.Query
                            || parameter.Schema is not OpenApiSchema schema)
                        {
                            continue;
                        }

                        concrete.Required = true;
                        schema.Type = parameter.Name is "targetClassLevel" or "expectedRevision"
                            ? JsonSchemaType.Integer : JsonSchemaType.String;
                        schema.Format = parameter.Name switch
                        {
                            "entryId" => "uuid",
                            "targetClassLevel" => "int32",
                            "expectedRevision" => "int64",
                            _ => null
                        };
                        if (parameter.Name == "targetClassLevel")
                        {
                            schema.Minimum = "1";
                            schema.Maximum = "20";
                        }
                        else if (parameter.Name == "expectedRevision")
                        {
                            schema.Minimum = "0";
                        }
                        else if (parameter.Name != "entryId")
                        {
                            schema.MinLength = 1;
                        }
                        schema.AnyOf?.Clear();
                        schema.OneOf?.Clear();
                    }
                }

                return Task.CompletedTask;
            });
        });
    }

    /// <summary>Maps the authenticated options read without changing generic Character routes.</summary>
    public static void MapDndAdvancementOptions(this WebApplication app)
    {
        app.MapGet("/api/characters/{characterId:guid}/advancement/options", ReadAsync)
            .RequireAuthorization().WithTags("DND advancement")
            .WithMetadata(new OptionsMetadata())
            .WithName("GetDndAdvancementOptions")
            .WithSummary("Read fixed Fighter advancement options for one saved revision and content pin.")
            .Produces<AdvancementOptionsResponse>()
            .Produces<CharacterConflictProblem>(400, contentType: "application/problem+json")
            .Produces(401).Produces(404)
            .Produces<CharacterConflictProblem>(409, contentType: "application/problem+json");
    }

    private static async Task<IResult> ReadAsync(
        Guid characterId, HttpContext context, ICharacterOwnedSnapshotReader snapshots,
        CharacterContentCatalog catalog, IPersistedCompositionContentValidatorResolver resolver,
        ILoggerFactory loggerFactory,
        [FromQuery] string? entryId, [FromQuery] string? targetClassLevel,
        [FromQuery] string? expectedRevision, [FromQuery] string? expectedPackId,
        [FromQuery] string? expectedPackVersion, [FromQuery] string? expectedCharacterElementId,
        CancellationToken cancellationToken)
    {
        context.Response.Headers.CacheControl = "no-store";
        var state = await snapshots.ReadAsync(characterId, cancellationToken);
        if (state is null)
        {
            return Results.NotFound();
        }

        string[] fields = ["entryId", "targetClassLevel", "expectedRevision",
            "expectedPackId", "expectedPackVersion", "expectedCharacterElementId"];
        if (fields.Any(field => context.Request.Query[field].Count != 1)
            || !Guid.TryParse(entryId, out var entryGuid) || entryGuid == Guid.Empty
            || !int.TryParse(targetClassLevel, NumberStyles.None, CultureInfo.InvariantCulture, out var target)
            || target is < 1 or > 20
            || !long.TryParse(expectedRevision, NumberStyles.None, CultureInfo.InvariantCulture, out var revision)
            || revision < 0
            || string.IsNullOrWhiteSpace(expectedPackId) || string.IsNullOrWhiteSpace(expectedPackVersion)
            || string.IsNullOrWhiteSpace(expectedCharacterElementId))
        {
            return Problem(400, "character.invalid-advancement-options", "Invalid advancement options input.");
        }

        var build = state.Character.Build;
        if (build is null || !catalog.AvailableOptions.Any(option =>
            option.RulesetId == build.RulesetId && option.Content == build.Content))
        {
            return Problem(409, "character.content-unavailable", "The exact pinned content is unavailable.");
        }

        CharacterAdvancementCapabilityProvider? provider = null;
        if (build.RulesetId == _f05Key.RulesetId
            && build.Content.PackId == _f05Key.PackId
            && build.Content.PackVersion is "1.0.0" or "1.1.0" or "1.2.0" or "1.3.0"
            && build.Content.CharacterElementId == _f05Key.CharacterElementId)
        {
            // Resolve only the saved exact pin, never a requested replacement binding.
            var savedKey = new CharacterCapabilityKey(build.RulesetId, build.Content.PackId,
                build.Content.PackVersion, build.Content.CharacterElementId, _f05Key.CapabilityId, _f05Key.ContractVersion);
            var validator = resolver.ResolveRequired(savedKey, build.Composition.GetType());
            provider = validator as CharacterAdvancementCapabilityProvider
                ?? throw new InvalidOperationException("The exact F05 capability does not expose its DND provider.");
            if (!StringComparer.Ordinal.Equals(catalog.GetContentPackDocument(build.Content).RawPackSha256,
                provider.ExpectedRawPackSha256))
            {
                return Problem(409, "character.content-unavailable", "The exact pinned content is unavailable.");
            }
            provider.ValidateAdvancementBuild(build.Composition);
        }

        if (build.Content.PackId != expectedPackId || build.Content.PackVersion != expectedPackVersion
            || build.Content.CharacterElementId != expectedCharacterElementId)
        {
            return Problem(409, "character.content-changed", "The saved content pin differs from the requested pin.");
        }

        if (state.Revision != revision)
        {
            return Problem(409, "character.stale-revision", "The saved Character revision has changed.");
        }

        if (provider is null)
        {
            return Problem(409, "character.capability-unavailable", "Advancement is unavailable for this binding.");
        }

        var options = provider.ReadFixedGainOptions(build.Composition, entryGuid, target);
        if (options is null)
        {
            return Problem(409, "character.entry-unavailable", "The requested class entry is unavailable.");
        }

        var required = options.RequiredNewGains.Select(gain =>
            new RequiredNewGainResponse(gain.ClassLevel, [new(FixedGainMethod.Fixed, "Fixed", gain.RawInput)])).ToArray();
        loggerFactory.CreateLogger("DndAdvancementOptions").LogInformation(
            "Read advancement options for Character {CharacterId} at revision {Revision}", characterId, state.Revision);
        return Results.Ok(new AdvancementOptionsResponse(state.Revision,
            new(build.Content.PackId, build.Content.PackVersion, build.Content.CharacterElementId),
            _f05Key.CapabilityId, _f05Key.ContractVersion, entryGuid, options.CurrentClassLevel,
            options.TargetClassLevel, options.RestoredClassLevels, required));
    }

    private static IResult Problem(int status, string code, string detail)
    {
        return Results.Json(new CharacterConflictProblem($"urn:starlights:{code.Replace('.', ':')}",
            status == 400 ? "Invalid advancement options." : "Character advancement unavailable.",
            status, detail, code), statusCode: status, contentType: "application/problem+json");
    }

    private sealed class OptionsMetadata;
}
