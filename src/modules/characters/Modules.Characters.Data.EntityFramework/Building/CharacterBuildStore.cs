using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Starlights.Modules.Characters.Domain;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Characters;

namespace Starlights.Modules.Characters.Data.EntityFramework.Building;

internal sealed class CharacterBuildStore(
    IDbContextFactory<CharactersContext> factory,
    CharacterRulesets rulesets,
    IPersistedCompositionContentValidatorResolver contentValidatorResolver,
    ILogger<CharacterBuildStore> logger) : ICharacterBuildStore
{
    private static readonly JsonSerializerOptions _jsonOptions = new()
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true
    };
    private static readonly JsonSerializerOptions _navigationJsonOptions = new()
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true
    };

    public async Task CreateAsync(Character character, CancellationToken cancellationToken)
    {
        using var activity = CharactersInstrumentation.StartActivity("Character.Persistence.Create");
        var build = character.Build ?? throw new InvalidOperationException("Initialized Character state is required.");
        var ruleset = rulesets.GetRequired(build.RulesetId);
        ruleset.Validate(build.Composition);
        if (ruleset is IRequiredContextualCompositionContentValidation contextualPolicy
            && contextualPolicy.RequiredContextualValidatorFor(build.Content) is not null)
        {
            CharacterReconstitution.ValidatePersistedContent(ruleset, build.Content, build.Composition,
                contentValidatorResolver, contextualFactory: digest => CharacterCompositionValidationContext.Persisted(
                    character.Id.Value, character.OwnerId, build.RulesetId, build.Content, 0, digest));
        }
        await using var context = await factory.CreateDbContextAsync(cancellationToken);
        var evidenceValidator = CharacterOperationEvidenceValidation.Resolve(ruleset, build.Content, contentValidatorResolver);
        if (evidenceValidator is not null)
        {
            if (evidenceValidator.RequiredOperationIds(build.Composition).Count != 0)
            {
                throw new InvalidCharacterStateException("A new Character cannot contain operation evidence.");
            }
            var validationContext = CharacterCompositionValidationContext.Persisted(character.Id.Value, character.OwnerId,
                build.RulesetId, build.Content, 0, evidenceValidator.ValidatedRawPackSha256!);
            await CharacterOperationEvidenceValidation.ValidateAsync(context, evidenceValidator, build.Composition,
                validationContext, CharacterOperationEvidencePhase.Persisted, null, null, cancellationToken);
        }
        context.Add(character);
        context.Add(new CharacterBuildRecord
        {
            CharacterId = character.Id,
            Character = character,
            PackId = build.Content.PackId,
            PackVersion = build.Content.PackVersion,
            CharacterElementId = build.Content.CharacterElementId,
            Composition = JsonSerializer.Serialize(build.Composition, ruleset.CompositionType, _jsonOptions),
            NavigationJson = character.Navigation is null
                ? null : JsonSerializer.Serialize(character.Navigation, _navigationJsonOptions)
        });
        await context.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Committed Character {CharacterId} with Ruleset {RulesetId}", character.Id, build.RulesetId);
    }

    public async Task<Character?> GetAsync(Guid characterId, Guid ownerId, CancellationToken cancellationToken)
    {
        using var activity = CharactersInstrumentation.StartActivity("Character.Persistence.Reconstitute");
        await using var context = await factory.CreateDbContextAsync(cancellationToken);
        var restored = await CharacterReconstitution.ReadStableAsync(context, characterId, ownerId,
            rulesets, contentValidatorResolver, legacyIsMissing: true, cancellationToken);
        if (restored is null)
        {
            return null;
        }
        logger.LogInformation("Reconstituted Character {CharacterId} with Ruleset {RulesetId}",
            characterId, restored.Value.Character.Build!.RulesetId);
        return restored.Value.Character;
    }

    public async Task<IReadOnlyList<CharacterHeader>> ListAsync(Guid ownerId, int offset, CancellationToken cancellationToken)
    {
        await using var context = await factory.CreateDbContextAsync(cancellationToken);
        var roots = await context.Set<Character>().AsNoTracking()
            .Where(character => character.OwnerId == ownerId)
            .OrderBy(character => (Guid)character.Id).Skip(offset).Take(51)
            .Select(character => new CharacterHeader(character.Id.Value, character.Name, character.RulesetId))
            .ToListAsync(cancellationToken);
        var ids = roots.Select(root => new CharacterId(root.CharacterId)).ToArray();
        var bindings = await context.Set<CharacterBuildRecord>().AsNoTracking().Where(record => ids.Contains(record.CharacterId))
            .Select(record => new { record.CharacterId, record.PackId, record.PackVersion, record.CharacterElementId }).ToListAsync(cancellationToken);
        return roots.Select(root => bindings.SingleOrDefault(binding => binding.CharacterId.Value == root.CharacterId) is { } binding
            ? root with { Content = new(binding.PackId, binding.PackVersion, binding.CharacterElementId) } : root).ToArray();
    }

    public async Task<bool> IsInitializedAsync(Guid characterId, CancellationToken cancellationToken)
    {
        await using var context = await factory.CreateDbContextAsync(cancellationToken);
        return await context.Set<Character>().AnyAsync(
            character => character.Id == new CharacterId(characterId) && character.RulesetId != null, cancellationToken);
    }

    public async Task<CharacterContentBinding?> GetContentBindingAsync(
        Guid characterId, Guid ownerId, CancellationToken cancellationToken)
    {
        await using var context = await factory.CreateDbContextAsync(cancellationToken);
        var binding = await context.Set<CharacterBuildRecord>().AsNoTracking()
            .Where(record => record.CharacterId == new CharacterId(characterId)
                && record.Character.OwnerId == ownerId)
            .Select(record => new { record.PackId, record.PackVersion, record.CharacterElementId })
            .SingleOrDefaultAsync(cancellationToken);
        return binding is null ? null : new(binding.PackId, binding.PackVersion, binding.CharacterElementId);
    }
}
