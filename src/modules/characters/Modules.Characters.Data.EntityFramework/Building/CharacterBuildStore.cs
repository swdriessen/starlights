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
        var id = new CharacterId(characterId);
        var state = await CharacterReconstitution.ReadOwnedAsync(context, characterId, ownerId, cancellationToken);
        if (state is null)
        {
            return null;
        }

        var rulesetId = CharacterReconstitution.ReadRulesetId(state);
        CharacterReconstitution.ReadName(state);
        if (rulesetId is null)
        {
            return null;
        }

        if (!state.HasBuildRecord)
        {
            throw new InvalidCharacterStateException("Saved Character initialization state is missing.");
        }

        if (!rulesets.Contains(rulesetId))
        {
            throw new UnsupportedCharacterBuildException("The saved Character's Ruleset policy is unavailable.");
        }

        var ruleset = rulesets.GetRequired(rulesetId);
        if (rulesetId != ruleset.Id)
        {
            throw new InvalidCharacterStateException("Saved Character Ruleset is not canonical.");
        }

        var restored = CharacterReconstitution.Reconstitute(
            state, id, ownerId, ruleset, contentValidatorResolver);
        logger.LogInformation("Reconstituted Character {CharacterId} with Ruleset {RulesetId}", characterId, ruleset.Id);
        return restored;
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
}
